using System.Collections.Generic;
using System.Text.Json;
using Godot;

namespace LaneWars.Fx;

/// <summary>What to show and play for one kind of event.</summary>
public sealed class EventPresentation
{
    /// <summary>Effect id (game/vfx/&lt;id&gt;.tscn or a code-registered effect). Empty = none.</summary>
    public string Vfx = "";
    /// <summary>
    /// Sounds to play: ids from assets/audio/manifest.json or references the presenter resolves
    /// through the manifest ("@unit:role", "@building:role", "@ability", "@impact").
    /// </summary>
    public string[] Sfx = System.Array.Empty<string>();
    /// <summary>Played when a reference in <see cref="Sfx"/> cannot be resolved.</summary>
    public string SfxFallback = "";
    public float VfxScale = 1f;
    public float SfxVolumeDb;
    /// <summary>Height above the event position at which the effect appears (metres).</summary>
    public float Height;
}

/// <summary>
/// The data table that maps simulation events to effects and sounds (ARCHITECTURE.md §7), loaded
/// from game/fx/event_table.json. Adding or changing an effect or sound is an edit of that file.
///
/// Keys are an event name, optionally narrowed by qualifiers separated with ':'
/// (for example "damage_dealt", "damage_dealt:pierce", "damage_dealt:pierce:heavy").
/// <see cref="Resolve"/> tries the most specific key first and falls back step by step.
/// Which qualifiers an event has is listed in the JSON file's "_qualifiers" section.
/// </summary>
public sealed class EventTable
{
    private readonly Dictionary<string, EventPresentation> _entries = new();
    private readonly HashSet<string> _warned = new();

    public int Count => _entries.Count;
    public IEnumerable<string> Keys => _entries.Keys;

    public static EventTable Load(string path)
    {
        var table = new EventTable();
        if (!FileAccess.FileExists(path))
        {
            GD.PushWarning($"[events] {path} not found; no effects or sounds will play");
            return table;
        }
        try
        {
            using var doc = JsonDocument.Parse(FileAccess.GetFileAsString(path),
                new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            if (!doc.RootElement.TryGetProperty("events", out var events)) return table;
            foreach (var entry in events.EnumerateObject())
            {
                var p = new EventPresentation();
                var e = entry.Value;
                if (e.TryGetProperty("vfx", out var vfx)) p.Vfx = vfx.GetString() ?? "";
                if (e.TryGetProperty("sfx", out var sfx))
                {
                    // One sound or a list of sounds.
                    var ids = new List<string>();
                    if (sfx.ValueKind == JsonValueKind.String) ids.Add(sfx.GetString() ?? "");
                    else if (sfx.ValueKind == JsonValueKind.Array)
                        foreach (var id in sfx.EnumerateArray())
                            if (id.ValueKind == JsonValueKind.String) ids.Add(id.GetString() ?? "");
                    ids.RemoveAll(id => id.Length == 0);
                    p.Sfx = ids.ToArray();
                }
                if (e.TryGetProperty("sfx_fallback", out var fallback)) p.SfxFallback = fallback.GetString() ?? "";
                if (e.TryGetProperty("vfx_scale", out var scale)) p.VfxScale = scale.GetSingle();
                if (e.TryGetProperty("sfx_volume_db", out var vol)) p.SfxVolumeDb = vol.GetSingle();
                if (e.TryGetProperty("height", out var height)) p.Height = height.GetSingle();
                table._entries[entry.Name] = p;
            }
        }
        catch (JsonException ex)
        {
            GD.PushError($"[events] {path}: {ex.Message}");
        }
        return table;
    }

    /// <summary>Finds the presentation for an event; null if the table has no entry for it.</summary>
    public EventPresentation? Resolve(string eventName, string qualifier1 = "", string qualifier2 = "")
    {
        if (qualifier1.Length > 0 && qualifier2.Length > 0 && _entries.TryGetValue($"{eventName}:{qualifier1}:{qualifier2}", out var p)) return p;
        if (qualifier1.Length > 0 && _entries.TryGetValue($"{eventName}:{qualifier1}", out p)) return p;
        if (_entries.TryGetValue(eventName, out p)) return p;
        if (_warned.Add(eventName)) GD.Print($"[events] no entry for '{eventName}' in the event table");
        return null;
    }
}
