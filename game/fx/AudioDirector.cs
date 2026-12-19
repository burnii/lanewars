using System.Collections.Generic;
using Godot;
using LaneWars.Cameras;
using LaneWars.World;

namespace LaneWars.Fx;

/// <summary>
/// The beds under the battle (docs/AUDIO.md §5.10): the wind always plays; each race's ambience
/// fades in as the camera moves towards that race's base and out again towards the midline and
/// when zoomed out to the overview; the music bed of the local player's race runs on its own
/// bus at a low level. Which bed belongs to a race is in config/themes.json ("audio"), the fade
/// distances in config/audio.json ("ambience", "music").
///
/// All beds start together and keep running at a level of silence rather than being stopped and
/// restarted, so a cross-fade never begins at the start of a file.
/// </summary>
public sealed partial class AudioDirector : Node
{
    private const float SilentDb = -60f;

    private sealed class Bed
    {
        public string Sound = "";
        public int Handle;
        public float Level;      // 0..1, what is heard now
        public float Target;
    }

    private AudioPool _pool = null!;
    private StrategyCamera _rig = null!;
    private BattlefieldLayout _layout = null!;
    private readonly List<Bed> _beds = new();
    private readonly Bed?[] _raceBeds = new Bed?[2];
    private Bed? _wind;
    private readonly List<Bed> _music = new();
    private string _musicRace = "";
    private bool _musicOn = true;

    /// <summary>Level 0..1 of the ambience bed of a side right now (for the audio check).</summary>
    public float RaceBedLevel(int player) => _raceBeds[player]?.Level ?? 0f;
    public float WindLevel => _wind?.Level ?? 0f;
    public float MusicLevel => _music.Count > 0 ? _music[^1].Level : 0f;
    public string MusicSound => _music.Count > 0 ? _music[^1].Sound : "";

    public void Setup(AudioPool pool, StrategyCamera rig, BattlefieldLayout layout, bool music)
    {
        Name = "AudioDirector";
        ProcessMode = ProcessModeEnum.Always;
        _pool = pool;
        _rig = rig;
        _layout = layout;
        _musicOn = music && pool.Settings.MusicEnabled;

        BuildBeds();
        SetMusicRace(layout.Races[0]);
    }

    private void BuildBeds()
    {
        var wind = _pool.EventSound("ambience_neutral");
        if (wind.Length > 0) _wind = AddBed(wind, 1f);
        for (var player = 0; player < 2; player++)
        {
            var id = RaceTheme.For(_layout.Races[player]).Ambience;
            if (id.Length == 0 || !_pool.Has(id)) continue;
            // Two sides of one race share a bed.
            _raceBeds[player] = player == 1 && _raceBeds[0]?.Sound == id ? _raceBeds[0] : AddBed(id, 0f);
        }
    }

    /// <summary>The battlefield was rebuilt for other races: new ambience beds, music of the given side's race.</summary>
    public void SetLayout(BattlefieldLayout layout, int musicPlayer = 0)
    {
        foreach (var bed in _beds) _pool.Stop(bed.Handle);
        _beds.Clear();
        _wind = null;
        _raceBeds[0] = _raceBeds[1] = null;
        _layout = layout;
        BuildBeds();
        SetMusicRace(layout.Races[musicPlayer]);
    }

    /// <summary>
    /// Switches the music bed to a race's theme (the local player's race). The music category
    /// has one voice, so the old bed fades out first and the new one follows.
    /// </summary>
    public void SetMusicRace(string race)
    {
        if (race == _musicRace) return;
        _musicRace = race;
        foreach (var bed in _music) bed.Target = 0f;
        if (_music.Count == 0) StartMusic();
    }

    public bool MusicEnabled => _musicOn;

    public void SetMusicEnabled(bool on)
    {
        var want = on && _pool.Settings.MusicEnabled;
        if (want == _musicOn) return;
        _musicOn = want;
        if (!want)
        {
            foreach (var bed in _music) bed.Target = 0f;
        }
        else if (_music.Count == 0) StartMusic();
    }

    private void StartMusic()
    {
        if (!_musicOn) return;
        var id = RaceTheme.For(_musicRace).Music;
        if (id.Length == 0 || !_pool.Has(id)) return;
        var next = new Bed { Sound = id, Target = 1f };
        next.Handle = _pool.Play(id, null, SilentDb, 1f, 0f);
        if (next.Handle > 0) _music.Add(next);
    }

    private Bed AddBed(string sound, float level)
    {
        var bed = new Bed { Sound = sound, Level = level, Target = level };
        bed.Handle = _pool.Play(sound, null, Db(level), 1f, 0f);
        _beds.Add(bed);
        return bed;
    }

    public override void _Process(double delta)
    {
        if (_pool == null) return;
        var s = _pool.Settings;
        var dt = (float)delta;

        // How far the camera is from the midline towards each base, 0..1, and how much of the
        // field it sees: in the overview no base is "near".
        var zoomedIn = 1f - Mathf.SmoothStep(s.AmbienceOverviewDistance.X, s.AmbienceOverviewDistance.Y, _rig.Distance);
        var mid = _layout.MidX;
        var targets = new float[2];
        for (var player = 0; player < 2; player++)
        {
            var baseX = _layout.BaseCentreWorld(player).X;
            var towards = Mathf.Clamp((_rig.Focus.X - mid) / (baseX - mid), 0f, 1f);
            targets[player] = Mathf.SmoothStep(s.AmbienceFadeFrom, s.AmbienceFadeTo, towards) * zoomedIn;
        }
        foreach (var bed in _raceBeds)
            if (bed != null) bed.Target = 0f;
        for (var player = 0; player < 2; player++)
            if (_raceBeds[player] is { } bed) bed.Target = Mathf.Max(bed.Target, targets[player]);

        foreach (var bed in _beds) Fade(bed, dt / s.AmbienceFadeSec);
        for (var i = _music.Count - 1; i >= 0; i--)
        {
            var bed = _music[i];
            Fade(bed, dt / s.MusicFadeSec);
            if (bed.Target > 0f || bed.Level > 0f) continue;
            _pool.Stop(bed.Handle);
            _music.RemoveAt(i);
            if (_music.Count == 0) StartMusic();
        }
    }

    private void Fade(Bed bed, float step)
    {
        // A bed must never stay silent because something else stopped its voice.
        if (!_pool.IsActive(bed.Handle)) bed.Handle = _pool.Play(bed.Sound, null, Db(bed.Level), 1f, 0f);
        if (Mathf.IsEqualApprox(bed.Level, bed.Target)) return;
        bed.Level = Mathf.MoveToward(bed.Level, bed.Target, step);
        _pool.SetVolume(bed.Handle, Db(bed.Level));
    }

    /// <summary>An equal-power style curve: half the fade is about -6 dB, the end is silence.</summary>
    private static float Db(float level) => level <= 0.001f ? SilentDb : Mathf.Max(Mathf.LinearToDb(level * level), SilentDb);
}
