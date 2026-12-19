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
        ("autoplay", "AI vs AI in the real client (needs the simulation; reserved)"),
        ("seed", "=N match seed (reserved for the simulation)"),
        ("speed", "=N simulation speed multiplier (reserved for the simulation)"),
        ("shots", "=<dir> save the fixed screenshot tour and quit"),
        ("viewer", "=<glb path or asset id> save an asset contact sheet and quit; =all checks every model (acceptance run)"),
        ("stress", "=N spawn N animated units, print frame times and quit"),
        ("renderer", "=instanced|nodes unit rendering implementation (default instanced)"),
        ("unit", "=<unit id> unit model used by --stress (default: first hero model found, else stand-in)"),
        ("duration", "=<seconds> measuring time of --stress (default 8)"),
        ("out", "=<dir> output folder for --viewer / --stress results"),
        ("size", "=WxH window size, borderless (for exact measuring resolutions)"),
        ("quality", "=high|low quality preset"),
        ("fullscreen", "start in fullscreen"),
        ("empty", "no demo content on the battlefield"),
        ("grid", "show the build-zone grid (placement mode look)"),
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
