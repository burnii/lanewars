using System.Collections.Generic;
using System.Text.Json;
using Godot;
using LaneWars.App;

namespace LaneWars.World;

/// <summary>
/// How one race's half of the battlefield looks and which models show its building states.
/// Loaded from res://config/themes.json; a half follows the race playing on it, so nothing here
/// is tied to "left" or "right". A race without an entry gets the first theme in the file.
/// </summary>
public sealed class RaceTheme
{
    public const string Path = "res://config/themes.json";

    public string Race = "";

    // Ground shader colours.
    public Color GrassLight = new("86a84a");
    public Color GrassDark = new("5b8a3c");
    public Color DirtLight = new("d0ae7c");
    public Color DirtDark = new("a8845a");
    public Color Yard = new("c4ae8a");
    public Color Accent = new("f5e9a8");

    // Building states.
    public string ConstructionPattern = "";
    public string RuinPattern = "";
    public List<(string Id, float Weight)> Debris = new();
    /// <summary>Buildings of this race have a "&lt;id&gt;_sapling" model shown until they mature.</summary>
    public bool Matures;
    /// <summary>Env model of the cart that walks along a working supply link; empty = none.</summary>
    public string SupplyCart = "";

    // Audio beds.
    public string Ambience = "";
    public string Music = "";

    /// <summary>The "dressing" object of the theme (see the notes at the top of themes.json).</summary>
    public JsonElement Dressing;

    /// <summary>Model id of the construction site for a footprint edge of <paramref name="cells"/> cells.</summary>
    public string ConstructionModel(int cells) => ConstructionPattern.Replace("{n}", cells.ToString());

    public string RuinModel(int cells) => RuinPattern.Replace("{n}", cells.ToString());

    // ------------------------------------------------------------------ loading

    private static Dictionary<string, RaceTheme>? _themes;
    private static RaceTheme? _first;

    /// <summary>The neutral "midline" section of the file.</summary>
    public static JsonElement Midline { get; private set; }

    public static RaceTheme For(string race)
    {
        Load();
        if (_themes!.TryGetValue(race, out var theme)) return theme;
        return _first ??= new RaceTheme { Race = race };
    }

    /// <summary>Names of all races that have a theme.</summary>
    public static IReadOnlyCollection<string> Races
    {
        get
        {
            Load();
            return _themes!.Keys;
        }
    }

    public static void Clear()
    {
        _themes = null;
        _first = null;
        Midline = default;
    }

    private static void Load()
    {
        if (_themes != null) return;
        _themes = new Dictionary<string, RaceTheme>();
        using var doc = ClientConfig.ReadJson(Path);
        if (doc == null) return;
        var root = doc.RootElement;
        if (root.TryGetProperty("midline", out var midline)) Midline = midline.Clone();
        if (!root.TryGetProperty("races", out var races) || races.ValueKind != JsonValueKind.Object) return;
        foreach (var entry in races.EnumerateObject())
        {
            var e = entry.Value;
            var t = new RaceTheme { Race = entry.Name };
            if (e.TryGetProperty("ground", out var g))
            {
                t.GrassLight = ClientConfig.Hex(g, "grass_light", t.GrassLight);
                t.GrassDark = ClientConfig.Hex(g, "grass_dark", t.GrassDark);
                t.DirtLight = ClientConfig.Hex(g, "dirt_light", t.DirtLight);
                t.DirtDark = ClientConfig.Hex(g, "dirt_dark", t.DirtDark);
                t.Yard = ClientConfig.Hex(g, "yard", t.Yard);
                t.Accent = ClientConfig.Hex(g, "accent", t.Accent);
            }
            if (e.TryGetProperty("building_states", out var b))
            {
                t.ConstructionPattern = ClientConfig.Str(b, "construction");
                t.RuinPattern = ClientConfig.Str(b, "ruin");
                t.Debris = ClientConfig.Weights(b, "debris");
                t.Matures = ClientConfig.Flag(b, "matures");
                t.SupplyCart = ClientConfig.Str(b, "supply_cart");
            }
            if (e.TryGetProperty("audio", out var a))
            {
                t.Ambience = ClientConfig.Str(a, "ambience");
                t.Music = ClientConfig.Str(a, "music");
            }
            if (e.TryGetProperty("dressing", out var d)) t.Dressing = d.Clone();
            _themes[entry.Name] = t;
            _first ??= t;
        }
    }
}
