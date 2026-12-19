using System;
using System.Collections.Generic;
using System.Text.Json;
using Godot;
using LaneWars.App;

namespace LaneWars.Fx;

/// <summary>Least time between two starts of a sound (game-logic rate limit, docs/AUDIO.md §5.12).</summary>
public readonly record struct SoundRateLimit(double MinIntervalSec, bool PerSource);

/// <summary>
/// How the client plays sound, loaded from res://config/audio.json: the bus tree, pool sizes,
/// category priorities, ducking, rate limits, timing notes, ambience and construction behaviour.
/// What the sounds are is the audio designer's manifest (see <see cref="AudioPool"/>).
/// Every value has a fallback, so a broken file costs polish, not the start-up.
/// </summary>
public sealed class AudioSettings
{
    public const string Path = "res://config/audio.json";

    /// <summary>Bus name and the bus it sends to, parents first.</summary>
    public readonly List<(string Name, string SendTo)> Buses = new();
    public readonly Dictionary<string, float> BusVolumeDb = new();
    public float LimiterCeilingDb = -1f;

    public int PositionalVoices = 32;
    public int StereoVoices = 12;
    public float StartSpreadSec = 0.045f;
    public float VolumeJitterDb = 1.5f;

    /// <summary>Category names, most important first.</summary>
    public readonly List<string> Priority = new();

    public readonly HashSet<string> DuckTriggers = new();
    public readonly List<string> DuckBuses = new();
    public float DuckAmountDb = 3.5f;
    public float DuckAttackSec = 0.08f;
    public float DuckReleaseSec = 0.7f;

    private readonly List<(string Pattern, SoundRateLimit Limit)> _rateLimits = new();
    private readonly HashSet<string> _startAtHit = new();
    private readonly Dictionary<string, float> _leadSec = new();

    public float AmbienceFadeFrom = 0.3f;
    public float AmbienceFadeTo = 0.8f;
    public float AmbienceFadeSec = 1.2f;
    public Vector2 AmbienceOverviewDistance = new(95f, 130f);

    public bool MusicEnabled = true;
    public float MusicFadeSec = 2f;

    /// <summary>True: scatter one-shots while a building is under construction; false: play its loop.</summary>
    public bool ConstructionOneShots = true;
    public Vector2 ConstructionIntervalSec = new(0.3f, 0.9f);
    public readonly List<float> ConstructionWeights = new();

    /// <summary>The rate limit of a sound id, if the file names one ("id" or "family_*").</summary>
    public SoundRateLimit? RateLimitFor(string soundId)
    {
        foreach (var (pattern, limit) in _rateLimits)
        {
            if (pattern.EndsWith('*') ? soundId.StartsWith(pattern.Substring(0, pattern.Length - 1), StringComparison.Ordinal) : pattern == soundId)
                return limit;
        }
        return null;
    }

    /// <summary>True if the sound carries its own impact and must start on the hit frame of the attack.</summary>
    public bool StartsAtHit(string soundId) => _startAtHit.Contains(soundId);

    /// <summary>Seconds of lead-in a sound has before its accent (0 if none).</summary>
    public float LeadSeconds(string soundId) => _leadSec.TryGetValue(soundId, out var s) ? s : 0f;

    public static AudioSettings Load()
    {
        var s = new AudioSettings();
        using var doc = ClientConfig.ReadJson(Path);
        if (doc != null) s.Read(doc.RootElement);
        if (s.Buses.Count == 0)
        {
            // The tree of docs/AUDIO.md §5.11.
            s.Buses.Add(("SFX", "Master"));
            foreach (var name in new[] { "Combat", "Units", "Abilities", "Heavy", "Buildings", "Economy" }) s.Buses.Add((name, "SFX"));
            foreach (var name in new[] { "UI", "Ambience", "Music" }) s.Buses.Add((name, "Master"));
        }
        if (s.DuckBuses.Count == 0 && doc == null)
        {
            s.DuckTriggers.Add("stinger");
            s.DuckTriggers.Add("castle");
            s.DuckBuses.Add("Music");
            s.DuckBuses.Add("Ambience");
        }
        return s;
    }

    private void Read(JsonElement root)
    {
        if (root.TryGetProperty("buses", out var buses) && buses.ValueKind == JsonValueKind.Object)
            foreach (var b in buses.EnumerateObject())
                if (b.Value.ValueKind == JsonValueKind.String) Buses.Add((b.Name, b.Value.GetString() ?? "Master"));
        if (root.TryGetProperty("bus_volume_db", out var volumes) && volumes.ValueKind == JsonValueKind.Object)
            foreach (var v in volumes.EnumerateObject())
                if (v.Value.ValueKind == JsonValueKind.Number) BusVolumeDb[v.Name] = v.Value.GetSingle();
        if (root.TryGetProperty("limiter", out var limiter)) LimiterCeilingDb = ClientConfig.Num(limiter, "ceiling_db", LimiterCeilingDb);
        if (root.TryGetProperty("voices", out var voices))
        {
            PositionalVoices = Mathf.Clamp((int)ClientConfig.Num(voices, "positional", PositionalVoices), 4, 128);
            StereoVoices = Mathf.Clamp((int)ClientConfig.Num(voices, "stereo", StereoVoices), 4, 64);
        }
        StartSpreadSec = Mathf.Max(ClientConfig.Num(root, "start_spread_ms", StartSpreadSec * 1000f), 0f) / 1000f;
        VolumeJitterDb = ClientConfig.Num(root, "volume_jitter_db", VolumeJitterDb);
        if (root.TryGetProperty("priority", out var priority) && priority.ValueKind == JsonValueKind.Array)
            foreach (var p in priority.EnumerateArray())
                if (p.ValueKind == JsonValueKind.String) Priority.Add(p.GetString() ?? "");

        if (root.TryGetProperty("duck", out var duck) && duck.ValueKind == JsonValueKind.Object)
        {
            if (duck.TryGetProperty("triggers", out var triggers) && triggers.ValueKind == JsonValueKind.Array)
                foreach (var t in triggers.EnumerateArray()) DuckTriggers.Add(t.GetString() ?? "");
            if (duck.TryGetProperty("buses", out var duckBuses) && duckBuses.ValueKind == JsonValueKind.Array)
                foreach (var b in duckBuses.EnumerateArray()) DuckBuses.Add(b.GetString() ?? "");
            DuckAmountDb = ClientConfig.Num(duck, "amount_db", DuckAmountDb);
            DuckAttackSec = Mathf.Max(ClientConfig.Num(duck, "attack_ms", DuckAttackSec * 1000f), 1f) / 1000f;
            DuckReleaseSec = Mathf.Max(ClientConfig.Num(duck, "release_ms", DuckReleaseSec * 1000f), 1f) / 1000f;
        }

        if (root.TryGetProperty("rate_limits", out var limits) && limits.ValueKind == JsonValueKind.Object)
            foreach (var l in limits.EnumerateObject())
                _rateLimits.Add((l.Name, new SoundRateLimit(ClientConfig.Num(l.Value, "min_interval_ms", 0f) / 1000.0, ClientConfig.Flag(l.Value, "per_source"))));

        if (root.TryGetProperty("timing", out var timing) && timing.ValueKind == JsonValueKind.Object)
        {
            foreach (var t in timing.EnumerateObject())
            {
                if (ClientConfig.Str(t.Value, "start") == "hit") _startAtHit.Add(t.Name);
                var lead = ClientConfig.Num(t.Value, "lead_ms", 0f);
                if (lead > 0f) _leadSec[t.Name] = lead / 1000f;
            }
        }

        if (root.TryGetProperty("ambience", out var ambience))
        {
            AmbienceFadeFrom = ClientConfig.Num(ambience, "fade_from", AmbienceFadeFrom);
            AmbienceFadeTo = ClientConfig.Num(ambience, "fade_to", AmbienceFadeTo);
            AmbienceFadeSec = Mathf.Max(ClientConfig.Num(ambience, "fade_seconds", AmbienceFadeSec), 0.05f);
            AmbienceOverviewDistance = ClientConfig.Range(ambience, "overview_distance", AmbienceOverviewDistance);
        }
        if (root.TryGetProperty("music", out var music))
        {
            MusicEnabled = ClientConfig.Flag(music, "enabled", MusicEnabled);
            MusicFadeSec = Mathf.Max(ClientConfig.Num(music, "fade_seconds", MusicFadeSec), 0.05f);
        }
        if (root.TryGetProperty("construction", out var construction))
        {
            ConstructionOneShots = ClientConfig.Str(construction, "mode", "oneshots") != "loop";
            ConstructionIntervalSec = ClientConfig.Range(construction, "interval_ms", ConstructionIntervalSec * 1000f) / 1000f;
            if (construction.ValueKind == JsonValueKind.Object && construction.TryGetProperty("weights", out var weights) && weights.ValueKind == JsonValueKind.Array)
                foreach (var w in weights.EnumerateArray())
                    if (w.ValueKind == JsonValueKind.Number) ConstructionWeights.Add(w.GetSingle());
        }
    }
}
