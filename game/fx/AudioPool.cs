using System;
using System.Collections.Generic;
using System.Text.Json;
using Godot;

namespace LaneWars.Fx;

/// <summary>
/// Pooled sound playback with per-category voice limits (ARCHITECTURE.md §7).
///
/// Sounds and their categories come from assets/audio/manifest.json, which the audio scripts in
/// art/audio write: a sound has a category and one or more variation files; a category has a
/// bus, a voice limit, a cooldown, volume, random pitch range and distance settings. This class
/// only plays what the manifest describes, so adding a sound is not a code change.
///
/// <see cref="Play"/> picks a variation (never the same twice in a row), applies the pitch
/// range, and drops the request if the category is at its voice limit or the sound id is still in cooldown —
/// that is what keeps 200 simultaneous sword hits from turning into noise. Positional sounds
/// use 3D players; the listener sits at the camera's focus point (see StrategyCamera).
/// </summary>
public sealed partial class AudioPool : Node
{
    public const string ManifestPath = "res://assets/audio/manifest.json";
    public const string AudioRoot = "res://assets/audio/";

    private const int Voices3D = 32;
    private const int Voices2D = 12;

    private sealed class Category
    {
        public string Name = "";
        public string Bus = "Master";
        public bool Positional = true;
        public float VolumeDb;
        public float PitchSemitones;
        public int MaxVoices = 8;
        public double CooldownSec;
        public float RefDistance = 14f;
        public float MaxDistance = 70f;
        public int Active;
    }

    private sealed class Sound
    {
        public string Id = "";
        public Category Category = null!;
        public string[] Files = Array.Empty<string>();
        public AudioStream?[] Streams = Array.Empty<AudioStream?>();
        public bool Loop;
        public float PitchSemitones = float.NaN;
        public int LastVariation = -1;
        public double LastPlay = -100;
    }

    private sealed class Voice
    {
        public AudioStreamPlayer3D? P3;
        public AudioStreamPlayer? P2;
        public Category? Category;
        public bool Looping;
        public int Handle;
        public double Started;

        public bool Playing => P3 != null ? P3.Playing : P2!.Playing;
        public void Stop() { if (P3 != null) P3.Stop(); else P2!.Stop(); }
    }

    private readonly Dictionary<string, Category> _categories = new();
    private readonly Dictionary<string, Sound> _sounds = new();
    private readonly List<Voice> _voices3D = new();
    private readonly List<Voice> _voices2D = new();
    private readonly HashSet<string> _warned = new();
    private readonly Random _rng = new();
    private double _now;
    private int _nextHandle = 1;

    /// <summary>Counters for tuning: requests since start that played / were dropped by a limit.</summary>
    /// <summary>Random volume variation per play, in dB to either side (docs/AUDIO.md §5).</summary>
    public float VolumeJitterDb = 1.5f;

    private readonly Dictionary<string, Dictionary<string, string>> _unitSounds = new();

    public int Played { get; private set; }
    public int Dropped { get; private set; }
    public int SoundCount => _sounds.Count;

    public override void _Ready()
    {
        Name = "Audio";
        LoadManifest();
        for (var i = 0; i < Voices3D; i++)
        {
            var p = new AudioStreamPlayer3D { Name = $"Voice3D_{i}", AttenuationModel = AudioStreamPlayer3D.AttenuationModelEnum.InverseDistance,
                PanningStrength = 0.6f, AttenuationFilterCutoffHz = 5000f };
            AddChild(p);
            _voices3D.Add(new Voice { P3 = p });
        }
        for (var i = 0; i < Voices2D; i++)
        {
            var p = new AudioStreamPlayer { Name = $"Voice2D_{i}" };
            AddChild(p);
            _voices2D.Add(new Voice { P2 = p });
        }
    }

    private void LoadManifest()
    {
        if (!FileAccess.FileExists(ManifestPath))
        {
            GD.Print("[audio] no manifest yet; sounds are silent");
            return;
        }
        try
        {
            using var doc = JsonDocument.Parse(FileAccess.GetFileAsString(ManifestPath));
            var root = doc.RootElement;
            if (root.TryGetProperty("categories", out var cats))
            {
                foreach (var c in cats.EnumerateObject())
                {
                    var v = c.Value;
                    var cat = new Category { Name = c.Name };
                    if (v.TryGetProperty("bus", out var bus)) cat.Bus = bus.GetString() ?? "Master";
                    if (v.TryGetProperty("positional", out var pos)) cat.Positional = pos.GetBoolean();
                    if (v.TryGetProperty("volume_db", out var vol)) cat.VolumeDb = vol.GetSingle();
                    if (v.TryGetProperty("pitch_semitones", out var pitch)) cat.PitchSemitones = pitch.GetSingle();
                    if (v.TryGetProperty("max_voices", out var mv)) cat.MaxVoices = mv.GetInt32();
                    if (v.TryGetProperty("cooldown_ms", out var cd)) cat.CooldownSec = cd.GetDouble() / 1000.0;
                    if (v.TryGetProperty("ref_distance_m", out var rd)) cat.RefDistance = rd.GetSingle();
                    if (v.TryGetProperty("max_distance_m", out var md)) cat.MaxDistance = md.GetSingle();
                    _categories[c.Name] = cat;
                    EnsureBus(cat.Bus);
                }
            }
            if (root.TryGetProperty("sounds", out var sounds))
            {
                foreach (var s in sounds.EnumerateObject())
                {
                    var v = s.Value;
                    var catName = v.TryGetProperty("category", out var cn) ? cn.GetString() ?? "" : "";
                    if (!_categories.TryGetValue(catName, out var cat))
                    {
                        cat = new Category { Name = catName.Length > 0 ? catName : "default" };
                        _categories[cat.Name] = cat;
                    }
                    var files = new List<string>();
                    if (v.TryGetProperty("files", out var fs))
                        foreach (var f in fs.EnumerateArray()) files.Add(f.GetString() ?? "");
                    var sound = new Sound
                    {
                        Id = s.Name,
                        Category = cat,
                        Files = files.ToArray(),
                        Streams = new AudioStream?[files.Count],
                        Loop = v.TryGetProperty("loop", out var loop) && loop.ValueKind == JsonValueKind.True,
                    };
                    if (v.TryGetProperty("pitch_semitones", out var ps) && ps.ValueKind == JsonValueKind.Number) sound.PitchSemitones = ps.GetSingle();
                    _sounds[s.Name] = sound;
                }
            }
            if (root.TryGetProperty("units", out var units) && units.ValueKind == JsonValueKind.Object)
            {
                foreach (var u in units.EnumerateObject())
                {
                    if (u.Value.ValueKind != JsonValueKind.Object) continue;
                    var roles = new Dictionary<string, string>();
                    foreach (var field in u.Value.EnumerateObject())
                        if (field.Value.ValueKind == JsonValueKind.String) roles[field.Name] = field.Value.GetString() ?? "";
                    _unitSounds[u.Name] = roles;
                }
            }
            GD.Print($"[audio] manifest: {_sounds.Count} sounds in {_categories.Count} categories, {_unitSounds.Count} unit mappings");
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException)
        {
            GD.PushError($"[audio] cannot read {ManifestPath}: {ex.Message}");
        }
    }

    private static void EnsureBus(string name)
    {
        if (AudioServer.GetBusIndex(name) >= 0) return;
        AudioServer.AddBus();
        var index = AudioServer.BusCount - 1;
        AudioServer.SetBusName(index, name);
        AudioServer.SetBusSend(index, "Master");
    }

    public bool Has(string soundId) => _sounds.ContainsKey(soundId);

    /// <summary>
    /// The sound the manifest's "units" section names for a unit and a role ("attack", "death",
    /// "spawn"); empty if the unit or the role is not listed or the sound does not exist.
    /// </summary>
    public string UnitSound(string unitId, string role)
        => _unitSounds.TryGetValue(unitId, out var roles) && roles.TryGetValue(role, out var id) && _sounds.ContainsKey(id) ? id : "";

    private AudioStream? StreamOf(Sound sound, int variation)
    {
        if (sound.Streams[variation] != null) return sound.Streams[variation];
        var path = AudioRoot + sound.Files[variation];
        AudioStream? stream = null;
        if (ResourceLoader.Exists(path)) stream = GD.Load<AudioStream>(path);
        else if (FileAccess.FileExists(path))
        {
            // On disk but not imported yet (fresh from the audio script).
            if (path.EndsWith(".wav")) stream = AudioStreamWav.LoadFromFile(ProjectSettings.GlobalizePath(path));
            else if (path.EndsWith(".ogg")) stream = AudioStreamOggVorbis.LoadFromFile(ProjectSettings.GlobalizePath(path));
        }
        if (stream == null && _warned.Add(path)) GD.PushWarning($"[audio] missing file {path}");
        if (sound.Loop)
        {
            if (stream is AudioStreamWav wav && wav.LoopMode == AudioStreamWav.LoopModeEnum.Disabled)
            {
                wav.LoopMode = AudioStreamWav.LoopModeEnum.Forward;
                wav.LoopEnd = Mathf.RoundToInt((float)wav.GetLength() * wav.MixRate);
            }
            else if (stream is AudioStreamOggVorbis ogg) ogg.Loop = true;
        }
        sound.Streams[variation] = stream;
        return stream;
    }

    /// <summary>
    /// Plays a sound. <paramref name="position"/> is used by positional categories (null plays it
    /// at the listener). Returns a handle (&gt; 0) or 0 if nothing was played.
    /// </summary>
    public int Play(string soundId, Vector3? position = null, float volumeDb = 0f, float pitchScale = 1f)
    {
        if (string.IsNullOrEmpty(soundId)) return 0;
        if (!_sounds.TryGetValue(soundId, out var sound))
        {
            if (_warned.Add(soundId)) GD.Print($"[audio] sound '{soundId}' is not in the manifest");
            return 0;
        }
        var cat = sound.Category;
        if (sound.Files.Length == 0) return 0;
        // The cooldown is per sound id (two starts of one id close together only comb-filter);
        // the voice limit is per category.
        if (cat.Active >= cat.MaxVoices || _now - sound.LastPlay < cat.CooldownSec)
        {
            Dropped++;
            return 0;
        }

        var variation = sound.Files.Length == 1 ? 0 : _rng.Next(sound.Files.Length);
        if (variation == sound.LastVariation) variation = (variation + 1) % sound.Files.Length;
        sound.LastVariation = variation;
        var stream = StreamOf(sound, variation);
        if (stream == null) return 0;

        var positional = cat.Positional && position.HasValue;
        var voice = FreeVoice(positional ? _voices3D : _voices2D);
        if (voice == null)
        {
            Dropped++;
            return 0;
        }

        var semis = float.IsNaN(sound.PitchSemitones) ? cat.PitchSemitones : sound.PitchSemitones;
        var pitch = pitchScale * Mathf.Pow(2f, ((float)_rng.NextDouble() * 2f - 1f) * semis / 12f);
        var volume = cat.VolumeDb + volumeDb + (sound.Loop ? 0f : ((float)_rng.NextDouble() * 2f - 1f) * VolumeJitterDb);

        if (voice.P3 != null)
        {
            var p = voice.P3;
            p.Stream = stream;
            p.Bus = cat.Bus;
            p.VolumeDb = volume;
            p.PitchScale = pitch;
            p.UnitSize = Mathf.Max(cat.RefDistance, 1f);
            p.MaxDistance = cat.MaxDistance;
            p.GlobalPosition = position!.Value;
            p.Play();
        }
        else
        {
            var p = voice.P2!;
            p.Stream = stream;
            p.Bus = cat.Bus;
            p.VolumeDb = volume;
            p.PitchScale = pitch;
            p.Play();
        }
        voice.Category = cat;
        voice.Looping = sound.Loop;
        voice.Handle = _nextHandle++;
        voice.Started = _now;
        cat.Active++;
        sound.LastPlay = _now;
        Played++;
        return voice.Handle;
    }

    private static Voice? FreeVoice(List<Voice> voices)
    {
        foreach (var v in voices)
            if (v.Category == null) return v;
        return null;
    }

    /// <summary>Stops a sound started with <see cref="Play"/> (mainly for loops).</summary>
    public void Stop(int handle)
    {
        if (handle <= 0) return;
        foreach (var list in new[] { _voices3D, _voices2D })
            foreach (var v in list)
                if (v.Category != null && v.Handle == handle) Release(v);
    }

    private static void Release(Voice v)
    {
        v.Stop();
        if (v.Category != null) v.Category.Active = Math.Max(0, v.Category.Active - 1);
        v.Category = null;
        v.Handle = 0;
    }

    public void StopAll()
    {
        foreach (var v in _voices3D) if (v.Category != null) Release(v);
        foreach (var v in _voices2D) if (v.Category != null) Release(v);
    }

    public override void _Process(double delta)
    {
        _now += delta;
        // Hand finished voices back. (Polling 44 players is cheaper than 44 signal connections.)
        foreach (var v in _voices3D)
            if (v.Category != null && !v.Playing && _now - v.Started > 0.02) Release(v);
        foreach (var v in _voices2D)
            if (v.Category != null && !v.Playing && _now - v.Started > 0.02) Release(v);
    }
}
