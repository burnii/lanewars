using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;

namespace LaneWars.App;

/// <summary>
/// Parses the switches that follow "--" on the Godot command line.
/// Form: <c>--name</c> or <c>--name=value</c>. Unknown switches are reported once and ignored.
/// The list of known switches is in <see cref="Known"/> and documented in docs/CLIENT.md.
/// </summary>
public sealed class CommandLine
{
    /// <summary>Every switch the client understands, with a one-line description (printed by --help).</summary>
    public static readonly (string Name, string Help)[] Known =
    {
        ("help", "print this list and quit"),
        ("autoplay", "AI against AI in the real client; quits after the match unless --stay"),
        ("ai", "=<level>,<level> AI level of player 0 and 1 from data/ai.json (default medium,medium; a human match uses the second)"),
        ("seed", "=N match seed (default: 1 in automated runs, the clock otherwise)"),
        ("speed", "=N game speed at start (1 = normal)"),
        ("playtest-bot", "a scripted player that clicks through the start screen and plays a match through the mouse and key input path"),
        ("bench", "=<game seconds> autoplay fast to that round time, then measure frame times at normal speed and quit"),
        ("preview-powers", " demolish and Last Resort work on the client only (no effect on the match) until the simulation has them"),
        ("menu-tabs", "=N give the build menu category tabs when a race has more than N buildings (default from config: 10)"),
        ("verify", "=0|1 at every round end, replay the match without a view and compare state hashes (default 1 in automated runs)"),
        ("rounds", "=N quit an automated run after N rounds instead of after the match"),
        ("data", "=<dir> read the game data from another folder (tests with changed data; default res://data)"),
        ("start", "skip the start screen (races from --races, enemy from --ai)"),
        ("sandbox", "the stage-1 demo battlefield without a match (static armies, free camera)"),
        ("shots", "=<dir> save the screenshot tour and quit: of an autoplay match, or with --sandbox the static scene tour"),
        ("viewer", "=<glb path or asset id> save an asset contact sheet and quit; =all checks every model (acceptance run)"),
        ("stress", "=N spawn N animated units, print frame times and quit"),
        ("renderer", "=instanced|nodes unit rendering implementation (default instanced)"),
        ("unit", "=<unit id> unit model used by --stress (default: first hero model found, else stand-in)"),
        ("duration", "=<seconds> measuring time of --stress (default 8)"),
        ("out", "=<dir> output folder for --viewer / --stress results"),
        ("offscreen", " keep the window outside every screen and deaf to the real mouse (tools/capture.sh adds it)"),
        ("size", "=WxH window size, borderless (for exact measuring resolutions)"),
        ("quality", "=high|low quality preset"),
        ("fullscreen", "start in fullscreen"),
        ("empty", "no demo content on the battlefield"),
        ("grid", "show the build-zone grid from the start (look development)"),
        ("labels", "=0|1 placeholder labels (default 1)"),
        ("races", "=<race>,<race> race of player 0 and player 1 (default from config/client.json)"),
        ("viewer-out", "=<dir> output folder of --viewer=all"),
        ("outline", "=0|1|<pixels> screen-space outline pass; above 1 sets the line thickness (default off)"),
        ("rim", "=<0..1> rim light strength on units (look development; default 0)"),
        ("mute", "no sound"),
        ("music", "=0|1 music bed (default 1; its level is the Music bus in config/audio.json)"),
        ("audio-check", "=<file> run the playback checks (loops, limits, ducking, ambience) muted, write the report and quit"),
        ("run-seconds", "=N quit the sandbox after N seconds (smoke test)"),
        ("tonemap", "=filmic|agx|aces|linear override the tonemapper (look development)"),
        ("stay", "do not quit after --shots / --viewer / --stress"),
        ("vsync", "=0|1 override vertical sync"),
    };

    private readonly Dictionary<string, string> _values = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyDictionary<string, string> Values => _values;

    public static CommandLine FromEngine() => new(OS.GetCmdlineUserArgs());

    public CommandLine(IEnumerable<string> args)
    {
        var known = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, _) in Known) known.Add(name);

        foreach (var raw in args)
        {
            if (!raw.StartsWith("--", StringComparison.Ordinal))
            {
                GD.PushWarning($"[cmdline] ignored argument '{raw}' (switches start with --)");
                continue;
            }
            var body = raw.Substring(2);
            var eq = body.IndexOf('=');
            var name = eq < 0 ? body : body.Substring(0, eq);
            var value = eq < 0 ? "" : body.Substring(eq + 1).Trim('"');
            if (!known.Contains(name))
            {
                GD.PushWarning($"[cmdline] unknown switch '--{name}' (see --help)");
                continue;
            }
            _values[name] = value;
        }
    }

    public bool Has(string name) => _values.ContainsKey(name);

    public string GetString(string name, string fallback = "")
        => _values.TryGetValue(name, out var v) && v.Length > 0 ? v : fallback;

    public int GetInt(string name, int fallback)
        => _values.TryGetValue(name, out var v) && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var i) ? i : fallback;

    public float GetFloat(string name, float fallback)
        => _values.TryGetValue(name, out var v) && float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var f) ? f : fallback;

    /// <summary>"--flag", "--flag=1", "--flag=true" are true; "--flag=0" / "false" are false; absent gives the fallback.</summary>
    public bool GetBool(string name, bool fallback)
    {
        if (!_values.TryGetValue(name, out var v)) return fallback;
        if (v.Length == 0) return true;
        return v is "1" or "true" or "yes" or "on";
    }

    /// <summary>Parses "1920x1080". Returns false if absent or malformed.</summary>
    public bool TryGetSize(string name, out Vector2I size)
    {
        size = default;
        if (!_values.TryGetValue(name, out var v)) return false;
        var parts = v.ToLowerInvariant().Split('x');
        if (parts.Length == 2 && int.TryParse(parts[0], out var w) && int.TryParse(parts[1], out var h) && w > 0 && h > 0)
        {
            size = new Vector2I(w, h);
            return true;
        }
        GD.PushWarning($"[cmdline] --{name} expects WxH, got '{v}'");
        return false;
    }

    public static void PrintHelp()
    {
        GD.Print("Lane Wars client switches (after \"--\"):");
        foreach (var (name, help) in Known) GD.Print($"  --{name,-11} {help}");
    }
}
