using System;
using System.Collections.Generic;
using System.Text.Json;
using Godot;

namespace LaneWars.App;

/// <summary>
/// Presentation values of the client that are data, not code: team colours, emission strength
/// of "Glow" materials, the default races. Loaded once from res://config/client.json; every
/// value has a built-in fallback so a broken file degrades the look instead of the start-up.
/// </summary>
public static class ClientConfig
{
    public const string Path = "res://config/client.json";

    private static bool _loaded;
    private static readonly Dictionary<string, Color> TeamColors = new();
    private static readonly Dictionary<string, float> GlowByFolder = new();
    private static readonly Dictionary<string, float> GlowById = new();
    private static string[] _defaultRaces = { "highmark", "verdant" };
    private static JsonElement _root;

    /// <summary>Colour of a side: "blue", "red" or "neutral".</summary>
    public static Color TeamColor(string side)
    {
        Load();
        return TeamColors.TryGetValue(side, out var c) ? c : new Color("b9b4a6");
    }

    /// <summary>Emission energy for a "Glow" material of a model in the given folder (units, buildings, env, projectiles).</summary>
    public static float GlowEnergy(string folder, string id)
    {
        Load();
        if (GlowById.TryGetValue(id, out var byId)) return byId;
        return GlowByFolder.TryGetValue(folder, out var e) ? e : 2f;
    }

    public static string[] DefaultRaces
    {
        get
        {
            Load();
            return _defaultRaces;
        }
    }

    /// <summary>A named object of client.json for a reader of its own (e.g. "numbers", "match"); an undefined element if absent.</summary>
    public static JsonElement Section(string name)
    {
        Load();
        return _root.ValueKind == JsonValueKind.Object && _root.TryGetProperty(name, out var e) ? e : default;
    }

    /// <summary>Parses a JSON file of the project with comments and trailing commas allowed; null (and one error) if it cannot be read.</summary>
    public static JsonDocument? ReadJson(string path)
    {
        if (!FileAccess.FileExists(path))
        {
            GD.PushError($"[config] {path} not found");
            return null;
        }
        try
        {
            return JsonDocument.Parse(FileAccess.GetFileAsString(path),
                new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        }
        catch (JsonException ex)
        {
            GD.PushError($"[config] {path}: {ex.Message}");
            return null;
        }
    }

    private static void Load()
    {
        if (_loaded) return;
        _loaded = true;
        TeamColors["blue"] = new Color("3f6fd8");
        TeamColors["red"] = new Color("d8473f");
        TeamColors["neutral"] = new Color("b9b4a6");
        using var doc = ReadJson(Path);
        if (doc == null) return;
        var root = doc.RootElement;
        _root = root.Clone();
        if (root.TryGetProperty("teams", out var teams) && teams.ValueKind == JsonValueKind.Object)
            foreach (var t in teams.EnumerateObject())
                if (t.Value.ValueKind == JsonValueKind.String) TeamColors[t.Name] = new Color(t.Value.GetString() ?? "ffffff");
        ReadNumbers(root, "glow_energy", GlowByFolder);
        ReadNumbers(root, "glow_energy_by_id", GlowById);
        if (root.TryGetProperty("default_races", out var races) && races.ValueKind == JsonValueKind.Array && races.GetArrayLength() >= 2)
            _defaultRaces = new[] { races[0].GetString() ?? "highmark", races[1].GetString() ?? "verdant" };
    }

    private static void ReadNumbers(JsonElement root, string name, Dictionary<string, float> into)
    {
        if (!root.TryGetProperty(name, out var obj) || obj.ValueKind != JsonValueKind.Object) return;
        foreach (var p in obj.EnumerateObject())
            if (p.Value.ValueKind == JsonValueKind.Number) into[p.Name] = p.Value.GetSingle();
    }

    // ------------------------------------------------------------------ small JSON helpers shared by the config readers

    public static float Num(JsonElement e, string name, float fallback)
        => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetSingle() : fallback;

    public static string Str(JsonElement e, string name, string fallback = "")
        => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? fallback : fallback;

    public static bool Flag(JsonElement e, string name, bool fallback = false)
        => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && (v.ValueKind == JsonValueKind.True || v.ValueKind == JsonValueKind.False)
            ? v.GetBoolean() : fallback;

    /// <summary>A [min, max] pair; a single number gives min = max.</summary>
    public static Vector2 Range(JsonElement e, string name, Vector2 fallback)
    {
        if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(name, out var v)) return fallback;
        if (v.ValueKind == JsonValueKind.Number) return new Vector2(v.GetSingle(), v.GetSingle());
        if (v.ValueKind == JsonValueKind.Array && v.GetArrayLength() >= 2) return new Vector2(v[0].GetSingle(), v[1].GetSingle());
        return fallback;
    }

    /// <summary>{"id": weight, ...} → list of (id, weight).</summary>
    public static List<(string Id, float Weight)> Weights(JsonElement e, string name)
    {
        var list = new List<(string, float)>();
        if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(name, out var v)) return list;
        if (v.ValueKind == JsonValueKind.Object)
            foreach (var p in v.EnumerateObject())
                if (p.Value.ValueKind == JsonValueKind.Number && p.Value.GetSingle() > 0f) list.Add((p.Name, p.Value.GetSingle()));
        return list;
    }

    public static Color Hex(JsonElement e, string name, Color fallback)
    {
        var s = Str(e, name);
        return s.Length > 0 ? new Color(s) : fallback;
    }
}
