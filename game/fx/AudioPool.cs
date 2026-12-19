using System;
using System.Collections.Generic;
using System.Text.Json;
using Godot;

namespace LaneWars.Fx;

/// <summary>
/// Pooled sound playback: the playback contract of docs/AUDIO.md §5.
///
/// Sounds and their categories come from assets/audio/manifest.json (the audio designer's file):
/// a sound has a category and one or more variation files; a category has a bus, a voice limit,
/// a cooldown, volume, random pitch range and distance settings. How to play them (bus tree,
/// priorities, ducking, rate limits) is config/audio.json (<see cref="AudioSettings"/>). Adding or
/// retuning a sound is therefore never a code change.
///
/// What <see cref="Play"/> does with a request:
///  1. rate limit of the sound id (per emitter if the settings say so) and the cooldown of the id;
///  2. nothing is played beyond the category's maximum distance;
///  3. category voice limit: a request quieter at the listener than everything playing in the
///     category is dropped, otherwise it takes the category's oldest voice;
///  4. pool full: it takes the voice of the least important category below its own, or is dropped;
///  5. a variation is picked (never the same twice in a row), pitch and volume get their random
///     offset, and one-shots at a position start after a random delay of up to the start spread,
///     so that the sounds of one simulation tick do not start on the same audio frame.
///
/// The pool also owns the bus tree with the limiter on Master, and lowers the ducked buses while
/// a sound of a trigger category (stingers, castle) plays. Positional sounds use 3D players; the
/// listener sits above the camera's focus point (see StrategyCamera).
/// </summary>
public sealed partial class AudioPool : Node
{
    public const string ManifestPath = "res://assets/audio/manifest.json";
    public const string AudioRoot = "res://assets/audio/";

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
        /// <summary>Smaller = more important; categories outside the priority list are never taken.</summary>
        public int Priority = -1;
        public bool Ducks;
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
        public double LastPlay = -1000;
        public SoundRateLimit? Limit;
        public Dictionary<string, double>? LastBySource;
    }

    private sealed class Voice
    {
        public AudioStreamPlayer3D? P3;
        public AudioStreamPlayer? P2;
        public Category? Category;
        public bool Looping;
        public bool Pending;
        public int Handle;
        public double StartAt;
        /// <summary>Estimated level at the listener when it was requested, in dB.</summary>
        public float Audibility;

        public bool Playing => P3 != null ? P3.Playing : P2!.Playing;
        public void Start() { if (P3 != null) P3.Play(); else P2!.Play(); }
        public void Stop() { if (P3 != null) P3.Stop(); else P2!.Stop(); }
    }

    private readonly Dictionary<string, Category> _categories = new();
    private readonly Dictionary<string, Sound> _sounds = new();
    private readonly List<Voice> _voices3D = new();
    private readonly List<Voice> _voices2D = new();
    private readonly HashSet<string> _warned = new();
    private readonly Random _rng = new();
    private readonly Dictionary<string, Dictionary<string, string>> _unitSounds = new();
    private readonly Dictionary<string, Dictionary<string, string>> _unitAbilities = new();
    private readonly Dictionary<string, Dictionary<string, string>> _buildingSounds = new();
    private readonly Dictionary<string, string[]> _buildingOneShots = new();
    private readonly Dictionary<string, Dictionary<string, string>> _impactByMaterial = new();
    private readonly Dictionary<string, string> _events = new();
    private readonly List<(int Bus, float BaseDb)> _duckBuses = new();
    private double _now;
    private int _nextHandle = 1;
    private float _duck;

    public AudioSettings Settings { get; private set; } = new();
    /// <summary>Nothing is played (runs without a sound device: --headless). Lookups and warnings still work.</summary>
    public bool Off { get; set; }

    // Counters for tuning (requests since start).
    public int Played { get; private set; }
    /// <summary>Dropped because a voice limit was reached and the request was not important or loud enough.</summary>
    public int Dropped { get; private set; }
    /// <summary>Voices taken away from an older or less important sound.</summary>
    public int Stolen { get; private set; }
    /// <summary>Merged into an earlier start of the same id (cooldown) or held back by a rate limit.</summary>
    public int Merged { get; private set; }
    /// <summary>Not started because they were beyond the category's maximum distance.</summary>
    public int OutOfRange { get; private set; }
    public int SoundCount => _sounds.Count;
    /// <summary>How far the ducked buses are lowered right now, 0..1.</summary>
    public float DuckAmount => _duck;

    public override void _Ready()
    {
        Name = "Audio";
        ProcessMode = ProcessModeEnum.Always;
        Settings = AudioSettings.Load();
        BuildBuses();
        LoadManifest();
        for (var i = 0; i < Settings.PositionalVoices; i++)
        {
            var p = new AudioStreamPlayer3D
            {
                Name = $"Voice3D_{i}",
                AttenuationModel = AudioStreamPlayer3D.AttenuationModelEnum.InverseDistance,
                PanningStrength = 0.6f,
                AttenuationFilterCutoffHz = 5000f,
            };
            AddChild(p);
            _voices3D.Add(new Voice { P3 = p });
        }
        for (var i = 0; i < Settings.StereoVoices; i++)
        {
            var p = new AudioStreamPlayer { Name = $"Voice2D_{i}" };
            AddChild(p);
            _voices2D.Add(new Voice { P2 = p });
        }
    }

    // ------------------------------------------------------------------ buses

    private void BuildBuses()
    {
        foreach (var (name, sendTo) in Settings.Buses) EnsureBus(name, sendTo);
        foreach (var (name, db) in Settings.BusVolumeDb)
        {
            var index = AudioServer.GetBusIndex(name);
            if (index >= 0) AudioServer.SetBusVolumeDb(index, db);
        }
        // One limiter at the very end, so that a pile-up of sounds never clips.
        var hasLimiter = false;
        for (var i = 0; i < AudioServer.GetBusEffectCount(0); i++) hasLimiter |= AudioServer.GetBusEffect(0, i) is AudioEffectHardLimiter;
        if (!hasLimiter) AudioServer.AddBusEffect(0, new AudioEffectHardLimiter { CeilingDb = Settings.LimiterCeilingDb });
        foreach (var name in Settings.DuckBuses)
        {
            var index = AudioServer.GetBusIndex(name);
            if (index >= 0) _duckBuses.Add((index, AudioServer.GetBusVolumeDb(index)));
        }
    }

    private static void EnsureBus(string name, string sendTo)
    {
        if (name.Length == 0 || name == "Master") return;
        var index = AudioServer.GetBusIndex(name);
        if (index < 0)
        {
            AudioServer.AddBus();
            index = AudioServer.BusCount - 1;
            AudioServer.SetBusName(index, name);
        }
        // A bus can only send to one that comes before it; anything else goes to Master.
        var target = AudioServer.GetBusIndex(sendTo);
        AudioServer.SetBusSend(index, target >= 0 && target < index ? sendTo : "Master");
    }

    /// <summary>A line per bus: name, send, volume, effects (for logs and the audio check).</summary>
    public static string DescribeBuses()
    {
        var sb = new System.Text.StringBuilder();
        for (var i = 0; i < AudioServer.BusCount; i++)
        {
            var effects = new List<string>();
            for (var e = 0; e < AudioServer.GetBusEffectCount(i); e++) effects.Add(AudioServer.GetBusEffect(i, e).GetClass());
            sb.AppendLine($"  {AudioServer.GetBusName(i),-10} -> {(i == 0 ? "(output)" : AudioServer.GetBusSend(i).ToString()),-8} " +
                          $"{AudioServer.GetBusVolumeDb(i),6:0.0} dB  {string.Join(", ", effects)}");
        }
        return sb.ToString();
    }

    // ------------------------------------------------------------------ manifest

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
                    cat.Priority = Settings.Priority.IndexOf(c.Name);
                    cat.Ducks = Settings.DuckTriggers.Contains(c.Name);
                    _categories[c.Name] = cat;
                    if (AudioServer.GetBusIndex(cat.Bus) < 0) EnsureBus(cat.Bus, "Master");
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
                        Limit = Settings.RateLimitFor(s.Name),
                    };
                    if (v.TryGetProperty("pitch_semitones", out var ps) && ps.ValueKind == JsonValueKind.Number) sound.PitchSemitones = ps.GetSingle();
                    _sounds[s.Name] = sound;
                }
            }
            ReadMappings(root, "units", _unitSounds, _unitAbilities, null);
            ReadMappings(root, "buildings", _buildingSounds, null, _buildingOneShots);
            if (root.TryGetProperty("impact_by_material", out var impacts) && impacts.ValueKind == JsonValueKind.Object)
            {
                foreach (var kind in impacts.EnumerateObject())
                {
                    if (kind.Value.ValueKind != JsonValueKind.Object) continue;
                    var map = new Dictionary<string, string>();
                    foreach (var m in kind.Value.EnumerateObject())
                        if (m.Value.ValueKind == JsonValueKind.String) map[m.Name] = m.Value.GetString() ?? "";
                    _impactByMaterial[kind.Name] = map;
                }
            }
            if (root.TryGetProperty("events", out var events) && events.ValueKind == JsonValueKind.Object)
                foreach (var e in events.EnumerateObject())
                    if (e.Value.ValueKind == JsonValueKind.String) _events[e.Name] = e.Value.GetString() ?? "";
            GD.Print($"[audio] manifest: {_sounds.Count} sounds in {_categories.Count} categories, {_unitSounds.Count} unit and {_buildingSounds.Count} building mappings");
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException)
        {
            GD.PushError($"[audio] cannot read {ManifestPath}: {ex.Message}");
        }
    }

    /// <summary>Reads a "units" / "buildings" section: string fields are roles, "abilities" a nested map, string lists one-shot sets.</summary>
    private static void ReadMappings(JsonElement root, string section, Dictionary<string, Dictionary<string, string>> roles,
        Dictionary<string, Dictionary<string, string>>? abilities, Dictionary<string, string[]>? lists)
    {
        if (!root.TryGetProperty(section, out var items) || items.ValueKind != JsonValueKind.Object) return;
        foreach (var item in items.EnumerateObject())
        {
            if (item.Value.ValueKind != JsonValueKind.Object) continue;
            var map = new Dictionary<string, string>();
            foreach (var field in item.Value.EnumerateObject())
            {
                if (field.Value.ValueKind == JsonValueKind.String) map[field.Name] = field.Value.GetString() ?? "";
                else if (field.Value.ValueKind == JsonValueKind.Object && field.Name == "abilities" && abilities != null)
                {
                    var a = new Dictionary<string, string>();
                    foreach (var ability in field.Value.EnumerateObject())
                        if (ability.Value.ValueKind == JsonValueKind.String) a[ability.Name] = ability.Value.GetString() ?? "";
                    abilities[item.Name] = a;
                }
                else if (field.Value.ValueKind == JsonValueKind.Array && lists != null)
                {
                    var list = new List<string>();
                    foreach (var entry in field.Value.EnumerateArray())
                        if (entry.ValueKind == JsonValueKind.String) list.Add(entry.GetString() ?? "");
                    lists[$"{item.Name}:{field.Name}"] = list.ToArray();
                }
            }
            roles[item.Name] = map;
        }
    }

    // ------------------------------------------------------------------ lookups

    public bool Has(string soundId) => _sounds.ContainsKey(soundId);

    public bool IsLoop(string soundId) => _sounds.TryGetValue(soundId, out var s) && s.Loop;

    public IEnumerable<string> SoundIds => _sounds.Keys;

    /// <summary>
    /// The sound the manifest's "units" section names for a unit and a role ("attack", "death",
    /// "spawn"); empty if the unit or the role is not listed or the sound does not exist.
    /// </summary>
    public string UnitSound(string unitId, string role) => Lookup(_unitSounds, unitId, role);

    /// <summary>The sound of a unit's ability as the manifest names it (e.g. knight, "charge_hit").</summary>
    public string AbilitySound(string unitId, string ability) => Lookup(_unitAbilities, unitId, ability);

    /// <summary>The sound for a building and a role ("place", "complete", "mature", "destroyed", "construct_loop", "hit", "alarm").</summary>
    public string BuildingSound(string buildingId, string role) => Lookup(_buildingSounds, buildingId, role);

    /// <summary>The one-shot set of a building ("construct_oneshots"); empty if it has none.</summary>
    public string[] BuildingSounds(string buildingId, string list)
        => _buildingOneShots.TryGetValue($"{buildingId}:{list}", out var ids) ? ids : Array.Empty<string>();

    /// <summary>Any building of a race that the manifest lists (for models the manifest does not know, e.g. a new building).</summary>
    public string BuildingOfRace(string race)
    {
        foreach (var (id, map) in _buildingSounds)
            if (map.TryGetValue("race", out var r) && r == race && map.ContainsKey("place")) return id;
        return "";
    }

    /// <summary>The id behind a name of the manifest's "events" section (e.g. "gold_tick", "ambience_neutral").</summary>
    public string EventSound(string name) => _events.TryGetValue(name, out var id) && _sounds.ContainsKey(id) ? id : "";

    /// <summary>
    /// The impact sound of a hit: the attacker's kind of impact ("melee", "arrow", or a sound of
    /// its own) on the target's material (shield, metal, flesh, wood, stone). Empty if unknown.
    /// </summary>
    public string ImpactSound(string attackerUnitId, string targetId)
    {
        if (!_unitSounds.TryGetValue(attackerUnitId, out var attacker) || !attacker.TryGetValue("impact", out var impact) || impact.Length == 0) return "";
        if (!_impactByMaterial.TryGetValue(impact, out var byMaterial)) return _sounds.ContainsKey(impact) ? impact : "";
        var material = "flesh";
        if (_unitSounds.TryGetValue(targetId, out var unit) && unit.TryGetValue("material", out var um)) material = um;
        else if (_buildingSounds.TryGetValue(targetId, out var building) && building.TryGetValue("material", out var bm)) material = bm;
        if (byMaterial.TryGetValue(material, out var id) && _sounds.ContainsKey(id)) return id;
        return byMaterial.TryGetValue("flesh", out var fallback) && _sounds.ContainsKey(fallback) ? fallback : "";
    }

    private string Lookup(Dictionary<string, Dictionary<string, string>> table, string key, string role)
        => table.TryGetValue(key, out var roles) && roles.TryGetValue(role, out var id) && _sounds.ContainsKey(id) ? id : "";

    // ------------------------------------------------------------------ streams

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
            // The WAVs carry a loop chunk that the importer turns into forward looping. Should a
            // file arrive without it, loop the whole file rather than let a bed stop after one pass.
            if (stream is AudioStreamWav wav && wav.LoopMode == AudioStreamWav.LoopModeEnum.Disabled)
            {
                wav.LoopMode = AudioStreamWav.LoopModeEnum.Forward;
                wav.LoopBegin = 0;
                wav.LoopEnd = Mathf.RoundToInt((float)wav.GetLength() * wav.MixRate);
                if (_warned.Add("loop:" + path)) GD.Print($"[audio] {path}: no loop points after import; looping the whole file");
            }
            else if (stream is AudioStreamOggVorbis ogg) ogg.Loop = true;
        }
        sound.Streams[variation] = stream;
        return stream;
    }

    /// <summary>The first variation of a sound as a stream (audio check, previews); null if missing.</summary>
    public AudioStream? StreamFor(string soundId, int variation = 0)
        => _sounds.TryGetValue(soundId, out var s) && variation < s.Files.Length ? StreamOf(s, variation) : null;

    public int VariationCount(string soundId) => _sounds.TryGetValue(soundId, out var s) ? s.Files.Length : 0;

    // ------------------------------------------------------------------ playing

    /// <summary>
    /// Plays a sound. <paramref name="position"/> is used by positional categories (null plays it
    /// at the listener). <paramref name="delaySeconds"/> below zero lets the pool spread the start
    /// (see the class comment); zero or more starts exactly then. <paramref name="source"/> names
    /// the emitter for rate limits counted per emitter. Returns a handle (&gt; 0) or 0 if nothing
    /// was played.
    /// </summary>
    public int Play(string soundId, Vector3? position = null, float volumeDb = 0f, float pitchScale = 1f, float delaySeconds = -1f, string source = "")
    {
        if (string.IsNullOrEmpty(soundId)) return 0;
        if (!_sounds.TryGetValue(soundId, out var sound))
        {
            if (_warned.Add(soundId)) GD.Print($"[audio] sound '{soundId}' is not in the manifest");
            return 0;
        }
        if (Off) return 0;
        var cat = sound.Category;
        if (sound.Files.Length == 0) return 0;

        // 1. Rate limit (game logic as data) and cooldown of the id (two starts of one id a few
        //    milliseconds apart only comb-filter).
        var sourceKey = "";
        if (sound.Limit is { } limit)
        {
            sourceKey = limit.PerSource ? source : "";
            if (sound.LastBySource != null && sound.LastBySource.TryGetValue(sourceKey, out var last) && _now - last < limit.MinIntervalSec)
            {
                Merged++;
                return 0;
            }
        }
        if (_now - sound.LastPlay < cat.CooldownSec)
        {
            Merged++;
            return 0;
        }

        // 2. Level at the listener; nothing beyond the maximum distance.
        var positional = cat.Positional && position.HasValue;
        var audibility = cat.VolumeDb + volumeDb;
        if (positional)
        {
            var distance = position!.Value.DistanceTo(ListenerPosition());
            if (cat.MaxDistance > 0f && distance > cat.MaxDistance)
            {
                OutOfRange++;
                return 0;
            }
            audibility -= 20f * Mathf.Log(Mathf.Max(distance / Mathf.Max(cat.RefDistance, 1f), 1f)) / Mathf.Log(10f);
        }

        var variation = sound.Files.Length == 1 ? 0 : _rng.Next(sound.Files.Length);
        if (variation == sound.LastVariation) variation = (variation + 1) % sound.Files.Length;
        var stream = StreamOf(sound, variation);
        if (stream == null) return 0;

        // 3. Voice limit of the category.
        var voices = positional ? _voices3D : _voices2D;
        if (cat.Active >= cat.MaxVoices)
        {
            Voice? oldest = null;
            var quietest = float.MaxValue;
            foreach (var list in new[] { _voices3D, _voices2D })
            {
                foreach (var v in list)
                {
                    if (v.Category != cat) continue;
                    quietest = Mathf.Min(quietest, v.Audibility);
                    if (oldest == null || v.StartAt < oldest.StartAt) oldest = v;
                }
            }
            if (oldest == null || audibility < quietest)
            {
                Dropped++;
                return 0;
            }
            Release(oldest);
            Stolen++;
        }

        // 4. A free player, or the one of a less important sound.
        var voice = FreeVoice(voices);
        if (voice == null)
        {
            voice = LeastImportant(voices, cat, audibility);
            if (voice == null)
            {
                Dropped++;
                return 0;
            }
            Release(voice);
            Stolen++;
        }

        // 5. Variation, pitch, volume, start time.
        sound.LastVariation = variation;
        var semis = float.IsNaN(sound.PitchSemitones) ? cat.PitchSemitones : sound.PitchSemitones;
        var pitch = pitchScale * Mathf.Pow(2f, ((float)_rng.NextDouble() * 2f - 1f) * semis / 12f);
        var volume = cat.VolumeDb + volumeDb + (sound.Loop ? 0f : ((float)_rng.NextDouble() * 2f - 1f) * Settings.VolumeJitterDb);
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
        }
        else
        {
            var p = voice.P2!;
            p.Stream = stream;
            p.Bus = cat.Bus;
            p.VolumeDb = volume;
            p.PitchScale = pitch;
        }
        var delay = delaySeconds >= 0f ? delaySeconds : positional && !sound.Loop ? (float)_rng.NextDouble() * Settings.StartSpreadSec : 0f;
        voice.Category = cat;
        voice.Looping = sound.Loop;
        voice.Handle = _nextHandle++;
        voice.StartAt = _now + delay;
        voice.Audibility = audibility;
        voice.Pending = delay > 0f;
        if (!voice.Pending) voice.Start();
        cat.Active++;
        sound.LastPlay = _now;
        if (sound.Limit != null) (sound.LastBySource ??= new Dictionary<string, double>())[sourceKey] = _now;
        Played++;
        return voice.Handle;
    }

    private Vector3 ListenerPosition()
    {
        var viewport = GetViewport();
        if (viewport?.GetAudioListener3D() is { } listener) return listener.GlobalPosition;
        return viewport?.GetCamera3D()?.GlobalPosition ?? Vector3.Zero;
    }

    private static Voice? FreeVoice(List<Voice> voices)
    {
        foreach (var v in voices)
            if (v.Category == null) return v;
        return null;
    }

    /// <summary>
    /// The voice a new sound of <paramref name="cat"/> may take when the pool is full: the
    /// oldest one of the least important category below it; among its equals only a quieter one.
    /// </summary>
    private static Voice? LeastImportant(List<Voice> voices, Category cat, float audibility)
    {
        // A category outside the priority list is important by definition: it may take any listed voice.
        Voice? pick = null;
        foreach (var v in voices)
        {
            var other = v.Category;
            if (other == null || other.Priority < 0 || v.Looping) continue;
            var lower = cat.Priority < 0 || other.Priority > cat.Priority;
            var equalButQuieter = other.Priority == cat.Priority && v.Audibility < audibility;
            if (!lower && !equalButQuieter) continue;
            if (pick == null || other.Priority > pick.Category!.Priority
                || (other.Priority == pick.Category!.Priority && v.StartAt < pick.StartAt)) pick = v;
        }
        return pick;
    }

    /// <summary>Stops a sound started with <see cref="Play"/> (mainly for loops).</summary>
    public void Stop(int handle)
    {
        if (Find(handle) is { } v) Release(v);
    }

    /// <summary>True while the sound behind a handle is still playing (or waiting for its start).</summary>
    public bool IsActive(int handle) => Find(handle) != null;

    /// <summary>True while a sound waits for its spread start time.</summary>
    public bool IsPending(int handle) => Find(handle) is { Pending: true };

    /// <summary>Sets the level of a playing sound relative to its category volume (loops: ambience, music).</summary>
    public void SetVolume(int handle, float volumeDb)
    {
        if (Find(handle) is not { } v) return;
        var db = v.Category!.VolumeDb + volumeDb;
        if (v.P3 != null) v.P3.VolumeDb = db;
        else v.P2!.VolumeDb = db;
    }

    /// <summary>Playback position of a sound in seconds; -1 if the handle is not active.</summary>
    public float PlaybackPosition(int handle)
    {
        if (Find(handle) is not { } v) return -1f;
        return v.P3 != null ? v.P3.GetPlaybackPosition() : v.P2!.GetPlaybackPosition();
    }

    /// <summary>Jumps inside a playing sound (audio check: to the end of a loop).</summary>
    public void Seek(int handle, float seconds)
    {
        if (Find(handle) is not { } v) return;
        if (v.P3 != null) v.P3.Seek(seconds);
        else v.P2!.Seek(seconds);
    }

    private Voice? Find(int handle)
    {
        if (handle <= 0) return null;
        foreach (var v in _voices3D)
            if (v.Category != null && v.Handle == handle) return v;
        foreach (var v in _voices2D)
            if (v.Category != null && v.Handle == handle) return v;
        return null;
    }

    private static void Release(Voice v)
    {
        v.Stop();
        if (v.Category != null) v.Category.Active = Math.Max(0, v.Category.Active - 1);
        v.Category = null;
        v.Pending = false;
        v.Handle = 0;
    }

    public void StopAll()
    {
        foreach (var v in _voices3D) if (v.Category != null) Release(v);
        foreach (var v in _voices2D) if (v.Category != null) Release(v);
    }

    /// <summary>Stops everything except loops (beds and music keep running).</summary>
    public void StopOneShots()
    {
        foreach (var v in _voices3D) if (v.Category != null && !v.Looping) Release(v);
        foreach (var v in _voices2D) if (v.Category != null && !v.Looping) Release(v);
    }

    /// <summary>Voices of a category in use right now.</summary>
    public int ActiveIn(string category) => _categories.TryGetValue(category, out var c) ? c.Active : 0;

    /// <summary>Voices in use right now, per category (for the audio check and tuning).</summary>
    public string DescribeActive()
    {
        var parts = new List<string>();
        foreach (var c in _categories.Values)
            if (c.Active > 0) parts.Add($"{c.Name} {c.Active}/{c.MaxVoices}");
        return parts.Count > 0 ? string.Join(", ", parts) : "none";
    }

    public override void _Process(double delta)
    {
        _now += delta;
        var ducking = false;
        // Start what was spread into this frame; hand finished voices back. (Polling the players
        // is cheaper than a signal connection per voice.)
        foreach (var list in new[] { _voices3D, _voices2D })
        {
            foreach (var v in list)
            {
                if (v.Category == null) continue;
                if (v.Pending)
                {
                    if (_now < v.StartAt) continue;
                    v.Pending = false;
                    v.Start();
                }
                else if (!v.Playing && _now - v.StartAt > 0.05)
                {
                    Release(v);
                    continue;
                }
                ducking |= v.Category.Ducks;
            }
        }

        // Stingers and castle sounds push music and ambience down a little while they play.
        var target = ducking ? 1f : 0f;
        if (!Mathf.IsEqualApprox(_duck, target))
        {
            var step = (float)delta / (ducking ? Settings.DuckAttackSec : Settings.DuckReleaseSec);
            _duck = Mathf.MoveToward(_duck, target, step);
            foreach (var (bus, baseDb) in _duckBuses) AudioServer.SetBusVolumeDb(bus, baseDb - Settings.DuckAmountDb * _duck);
        }
    }
}
