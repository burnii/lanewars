using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using Godot;
using LaneWars.App;

namespace LaneWars.Ui;

/// <summary>
/// Every text the player reads goes through here, so the game can be translated by adding a
/// file. Strings live in res://config/text.json under "strings"; a key with "{0}", "{1}" takes
/// arguments. Names of units, buildings, upgrades, races and AI levels come from the game data
/// and are passed in as arguments. A missing key shows as the key itself and is logged once.
/// </summary>
public static class Loc
{
    public const string Path = "res://config/text.json";

    private static Dictionary<string, string>? _strings;
    private static readonly HashSet<string> Missing = new();

    private static Dictionary<string, string> Strings
    {
        get
        {
            if (_strings != null) return _strings;
            _strings = new Dictionary<string, string>();
            using var doc = ClientConfig.ReadJson(Path);
            if (doc != null && doc.RootElement.TryGetProperty("strings", out var strings) && strings.ValueKind == JsonValueKind.Object)
                foreach (var p in strings.EnumerateObject())
                    if (p.Value.ValueKind == JsonValueKind.String) _strings[p.Name] = p.Value.GetString() ?? "";
            return _strings;
        }
    }

    public static bool Has(string key) => Strings.ContainsKey(key);

    public static string T(string key)
    {
        if (Strings.TryGetValue(key, out var s)) return s;
        if (Missing.Add(key)) GD.Print($"[text] no string for '{key}' in {Path}");
        return key;
    }

    public static string T(string key, params object[] args)
    {
        var format = T(key);
        try
        {
            return string.Format(CultureInfo.InvariantCulture, format, args);
        }
        catch (System.FormatException)
        {
            return format;
        }
    }

    /// <summary>A string chosen by an id from the data ("armor.heavy"); falls back to the id with a capital letter.</summary>
    public static string Named(string prefix, string id)
    {
        var key = $"{prefix}.{id}";
        if (Strings.TryGetValue(key, out var s)) return s;
        return id.Length == 0 ? "" : char.ToUpperInvariant(id[0]) + id.Substring(1).Replace('_', ' ');
    }

    /// <summary>Seconds as "45 s" or "1:30".</summary>
    public static string Time(double seconds)
    {
        var s = (int)System.Math.Round(seconds);
        return s < 60 ? T("time.seconds", s) : $"{s / 60}:{s % 60:00}";
    }

    public static void Clear()
    {
        _strings = null;
        Missing.Clear();
    }
}
