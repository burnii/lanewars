using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading.Tasks;
using Godot;
using LaneWars.App;
using LaneWars.Cameras;
using LaneWars.Fx;

namespace LaneWars.Modes;

/// <summary>
/// <c>--audio-check[=&lt;file&gt;]</c>: runs the playback contract of docs/AUDIO.md §5 against the
/// real pool with the output muted and writes what happened (default out/audio_check.txt):
/// every file of the manifest loads; the loops really loop after import; voice limits, stealing
/// and priorities; the start spread; ducking under a stinger; the ambience beds following the
/// camera; rate limits; the impact table. Lines start with [ok] or [FAIL]. Then it quits.
/// </summary>
public sealed partial class AudioCheckMode : Node
{
    private readonly StringBuilder _report = new();
    private int _fails;
    private Main _main = null!;
    private AudioPool _audio = null!;

    public override void _Ready() => _ = Run();

    private void Line(string text = "")
    {
        _report.AppendLine(text);
        GD.Print(text);
    }

    private void Check(bool ok, string text)
    {
        if (!ok) _fails++;
        Line($"  {(ok ? "[ok]  " : "[FAIL]")} {text}");
    }

    private static string F(float v, string format = "0.00") => v.ToString(format, CultureInfo.InvariantCulture);

    private async Task Run()
    {
        _main = Main.Instance;
        _audio = _main.Audio;
        _main.Ui.HudVisible = false;
        var rig = _main.Rig;
        var layout = _main.Battlefield.Layout;
        var centre = new Vector3(layout.MidX, 0f, layout.Lane.GetCenter().Y);
        rig.Snap(new CameraShot(centre, 40f));
        await Screenshot.Frames(this, 10);
        var listener = GetViewport().GetAudioListener3D()?.GlobalPosition ?? centre;

        try
        {
            Line("Lane Wars - audio playback check (output muted)");
            Line($"Godot {Engine.GetVersionInfo()["string"]}, driver {AudioServer.GetDriverName()}, mix rate {AudioServer.GetMixRate():0} Hz");
            Line();
            Line("Bus tree");
            _report.Append(AudioPool.DescribeBuses());
            var limiter = false;
            for (var i = 0; i < AudioServer.GetBusEffectCount(0); i++) limiter |= AudioServer.GetBusEffect(0, i) is AudioEffectHardLimiter;
            Check(limiter, $"limiter on Master, ceiling {F(_audio.Settings.LimiterCeilingDb, "0.0")} dB");
            foreach (var bus in new[] { "Combat", "Units", "Abilities", "Heavy", "Buildings", "Economy" })
                Check(AudioServer.GetBusIndex(bus) >= 0 && AudioServer.GetBusSend(AudioServer.GetBusIndex(bus)) == "SFX", $"{bus} sends to SFX");
            foreach (var bus in new[] { "SFX", "UI", "Ambience", "Music" })
                Check(AudioServer.GetBusIndex(bus) >= 0 && AudioServer.GetBusSend(AudioServer.GetBusIndex(bus)) == "Master", $"{bus} sends to Master");

            // ---- files
            Line();
            Line("Files");
            int files = 0, missing = 0;
            var loops = new List<string>();
            foreach (var id in _audio.SoundIds)
            {
                for (var v = 0; v < _audio.VariationCount(id); v++)
                {
                    files++;
                    if (_audio.StreamFor(id, v) == null) missing++;
                }
                if (_audio.IsLoop(id)) loops.Add(id);
            }
            Check(missing == 0, $"{files} files of {_audio.SoundCount} sounds load ({missing} missing)");

            // ---- loops
            Line();
            Line("Loops (import result, then played across the loop point)");
            foreach (var id in loops)
            {
                var stream = _audio.StreamFor(id);
                if (stream is not AudioStreamWav wav)
                {
                    Check(stream != null, $"{id}: {stream?.GetClass() ?? "missing"}");
                    continue;
                }
                var length = (float)wav.GetLength();
                var info = $"{id}: loop mode {wav.LoopMode}, loop {wav.LoopBegin}..{wav.LoopEnd} of {Mathf.RoundToInt(length * wav.MixRate)} samples, {F(length)} s, {(wav.Stereo ? "stereo" : "mono")}";
                // A player of its own: the beds already hold the voices of their categories.
                var probe = new AudioStreamPlayer { Stream = wav, VolumeDb = -30f };
                AddChild(probe);
                probe.Play(length - 0.35f);
                await Screenshot.Seconds(this, 0.9);
                var position = probe.GetPlaybackPosition();
                var wrapped = probe.Playing && position < 2f;
                Check(wav.LoopMode == AudioStreamWav.LoopModeEnum.Forward && wrapped,
                    $"{info}; started 0.35 s before the end, 0.9 s later it is {(probe.Playing ? $"playing at {F(position)} s" : "stopped")}");
                probe.Stop();
                probe.QueueFree();
            }
            await Settle();

            // ---- voice limit and stealing inside a category
            Line();
            Line("Voice limit of a category (combat_hit, limit from the manifest)");
            var hits = new[] { "hit_melee_flesh", "hit_melee_metal", "hit_melee_shield", "hit_melee_stone", "hit_melee_wood",
                "arrow_impact_flesh", "arrow_impact_metal", "arrow_impact_stone", "arrow_impact_wood", "magic_impact", "seedcaster_impact", "bloom_oracle_impact" };
            var far = listener + new Vector3(45f, 0f, 0f);
            var near = listener + new Vector3(2f, 0f, 0f);
            var before = Snapshot();
            for (var i = 0; i < hits.Length; i++) _audio.Play(hits[i], far + new Vector3(i * 1.5f, 0f, 0f), 0f, 1f, 0f);
            var afterFar = Snapshot();
            Line($"  12 different hits at once, each farther away than the one before: {Delta(before, afterFar)}; active: {_audio.DescribeActive()}");
            Check(afterFar.Played - before.Played == 10 && afterFar.Dropped - before.Dropped == 2, "10 play, the 2 farthest are dropped (the category is full and they are quieter than everything playing)");
            await Screenshot.Seconds(this, 0.06);
            before = Snapshot();
            _audio.Play("thornling_thorns", near, 0f, 1f, 0f);
            var afterNear = Snapshot();
            Check(afterNear.Stolen - before.Stolen == 1 && afterNear.Played - before.Played == 1, $"a near hit takes the oldest voice ({Delta(before, afterNear)})");
            before = Snapshot();
            _audio.Play("hit_melee_flesh", listener + new Vector3(69f, 0f, 0f), 0f, 1f, 0f);
            var afterFarther = Snapshot();
            Check(afterFarther.Dropped - before.Dropped == 1, $"a hit farther away than everything playing is dropped ({Delta(before, afterFarther)})");
            before = Snapshot();
            _audio.Play("hit_melee_flesh", listener + new Vector3(300f, 0f, 0f), 0f, 1f, 0f);
            Check(Snapshot().OutOfRange - before.OutOfRange == 1, "a hit beyond the maximum distance is not started");
            await Settle();

            // ---- cooldown
            Line();
            Line("Cooldown of a sound id");
            before = Snapshot();
            _audio.Play("hit_melee_metal", near, 0f, 1f, 0f);
            _audio.Play("hit_melee_metal", near, 0f, 1f, 0f);
            _audio.Play("hit_melee_metal", near, 0f, 1f, 0f);
            var afterCooldown = Snapshot();
            Check(afterCooldown.Played - before.Played == 1 && afterCooldown.Merged - before.Merged == 2, $"three starts of one id in one frame become one ({Delta(before, afterCooldown)})");
            await Settle();

            // ---- start spread
            Line();
            Line($"Start spread (up to {F(_audio.Settings.StartSpreadSec * 1000f, "0")} ms)");
            var spread = new List<int>();
            foreach (var id in hits)
            {
                var h = _audio.Play(id, near);
                if (h > 0) spread.Add(h);
            }
            var startFrames = new Dictionary<int, int>();
            for (var frame = 0; frame < 20; frame++)
            {
                foreach (var h in spread)
                    if (!startFrames.ContainsKey(h) && !_audio.IsPending(h)) startFrames[h] = frame;
                await Screenshot.Frames(this, 1);
            }
            var distinct = new HashSet<int>(startFrames.Values);
            Check(distinct.Count >= 2, $"{spread.Count} hits requested in one frame started over {distinct.Count} different frames " +
                                       $"(frame time {F(1000f / Mathf.Max((float)Engine.GetFramesPerSecond(), 1f), "0.0")} ms; starts are quantised to frames)");
            await Settle();

            // ---- priority when the pool is full
            Line();
            Line($"Priority when all {_audio.Settings.PositionalVoices} positional voices are in use");
            var fill = 0;
            foreach (var id in _audio.SoundIds)
            {
                if (_audio.IsLoop(id) || id.StartsWith("castle_")) continue;
                if (_audio.Play(id, near, 0f, 1f, 0f) > 0) fill++;
            }
            Line($"  filled with {fill} sounds; active: {_audio.DescribeActive()}");
            before = Snapshot();
            var castle = _audio.Play("castle_destroyed_highmark", near, 0f, 1f, 0f);
            var afterCastle = Snapshot();
            Check(castle > 0, $"a castle sound still gets a voice ({Delta(before, afterCastle)}); active: {_audio.DescribeActive()}");
            await Screenshot.Seconds(this, 0.15);
            Check(Mathf.IsEqualApprox(_audio.DuckAmount, 1f), $"castle sound playing: ducked buses are down by {F(_audio.Settings.DuckAmountDb * _audio.DuckAmount, "0.0")} dB");
            _audio.StopOneShots();
            await Screenshot.Seconds(this, 0.2);

            // ---- ducking under a stinger
            Line();
            Line("Ducking under a stinger");
            _main.AudioDirector.SetMusicEnabled(false);
            _main.AudioDirector.SetMusicEnabled(true);
            await Screenshot.Seconds(this, _audio.Settings.DuckReleaseSec + 0.3);
            var music = AudioServer.GetBusIndex("Music");
            var ambience = AudioServer.GetBusIndex("Ambience");
            var musicBase = AudioServer.GetBusVolumeDb(music);
            var ambienceBase = AudioServer.GetBusVolumeDb(ambience);
            var stinger = _audio.Play("round_start");
            await Screenshot.Seconds(this, 0.4);
            var musicDucked = AudioServer.GetBusVolumeDb(music);
            Check(stinger > 0 && Mathf.Abs(musicBase - musicDucked - _audio.Settings.DuckAmountDb) < 0.1f
                  && Mathf.Abs(ambienceBase - AudioServer.GetBusVolumeDb(ambience) - _audio.Settings.DuckAmountDb) < 0.1f,
                $"while round_start plays: Music {F(musicBase, "0.0")} -> {F(musicDucked, "0.0")} dB, Ambience {F(ambienceBase, "0.0")} -> {F(AudioServer.GetBusVolumeDb(ambience), "0.0")} dB");
            _audio.Stop(stinger);
            await Screenshot.Seconds(this, _audio.Settings.DuckReleaseSec + 0.3);
            Check(Mathf.Abs(AudioServer.GetBusVolumeDb(music) - musicBase) < 0.05f, $"after it: Music back at {F(AudioServer.GetBusVolumeDb(music), "0.0")} dB");

            // ---- rate limits
            Line();
            Line("Rate limits (config/audio.json)");
            before = Snapshot();
            for (var i = 0; i < 5; i++)
            {
                _audio.Play("castle_alarm_highmark", near, 0f, 1f, 0f, "castle0");
                await Screenshot.Seconds(this, 0.12);
            }
            var afterAlarm = Snapshot();
            Check(afterAlarm.Played - before.Played == 1, $"castle alarm asked for 5 times in 0.6 s by one castle: {Delta(before, afterAlarm)}");
            before = Snapshot();
            await Screenshot.Seconds(this, 0.5);
            _audio.Play("castle_alarm_verdant", near, 0f, 1f, 0f, "castle1");
            Check(Snapshot().Played - before.Played == 1, "the other castle's alarm is counted separately");
            before = Snapshot();
            for (var i = 0; i < 12; i++)
            {
                _audio.Play("castle_hit_highmark", near, 0f, 1f, 0f, "castle0");
                await Screenshot.Seconds(this, 0.1);
            }
            var afterHits = Snapshot();
            Check(afterHits.Played - before.Played is >= 2 and <= 3, $"castle hit asked for 12 times in 1.2 s: {afterHits.Played - before.Played} played (limit 2 per second)");
            before = Snapshot();
            _audio.Play("gold_tick");
            await Screenshot.Seconds(this, 0.2);
            _audio.Play("gold_tick");
            Check(Snapshot().Played - before.Played == 1, "gold tick twice within 0.2 s plays once");
            _audio.StopOneShots();
            await Screenshot.Seconds(this, _audio.Settings.DuckReleaseSec + 0.3);

            // ---- ambience and music
            Line();
            Line("Ambience beds by camera position, music");
            var director = _main.AudioDirector;
            director.SetMusicEnabled(false);
            director.SetMusicEnabled(true);
            var wait = _audio.Settings.AmbienceFadeSec + _audio.Settings.MusicFadeSec + 0.4;
            var views = new (string Name, CameraShot Shot)[]
            {
                ("base of player 0", new CameraShot(layout.BaseCentreWorld(0), 45f)),
                ("lane centre", new CameraShot(centre, 45f)),
                ("base of player 1", new CameraShot(layout.BaseCentreWorld(1), 45f)),
                ("overview", new CameraShot(centre, rig.MaxDistance)),
            };
            var levels = new List<(float Wind, float P0, float P1)>();
            foreach (var (name, shot) in views)
            {
                rig.Snap(shot);
                await Screenshot.Seconds(this, wait);
                levels.Add((director.WindLevel, director.RaceBedLevel(0), director.RaceBedLevel(1)));
                Line($"  {name,-17} wind {F(director.WindLevel)}   {layout.Races[0]} bed {F(director.RaceBedLevel(0))}   {layout.Races[1]} bed {F(director.RaceBedLevel(1))}");
            }
            var sameRace = layout.Races[0] == layout.Races[1];
            Check(levels.TrueForAll(l => l.Wind > 0.99f), "the wind bed is always on");
            Check(levels[0].P0 > 0.99f && levels[2].P1 > 0.99f, "each base has its bed at full level");
            if (!sameRace) Check(levels[0].P1 < 0.01f && levels[2].P0 < 0.01f, "the other side's bed is silent there");
            Check(levels[1].P0 < 0.01f && levels[1].P1 < 0.01f && levels[3].P0 < 0.01f && levels[3].P1 < 0.01f, "both beds are silent at the lane centre and in the overview");
            Check(director.MusicLevel > 0.99f && director.MusicSound.Length > 0,
                $"music '{director.MusicSound}' plays on bus Music at {F(AudioServer.GetBusVolumeDb(music), "0.0")} dB (bus) on top of its category level");
            Line($"  active now: {_audio.DescribeActive()}");
            Check(_audio.ActiveIn("ambience") == (sameRace ? 2 : 3) && _audio.ActiveIn("music") == 1, "the beds and the music hold their voices");

            // ---- impact table
            Line();
            Line("Impact sound by attacker and target material (from the manifest)");
            foreach (var (attacker, target) in new[] { ("militia", "knight"), ("militia", "militia"), ("militia", "thornling"), ("knight", "longbowman"),
                         ("longbowman", "knight"), ("longbowman", "mossback_treant"), ("thornling", "highmark_castle"), ("monk", "thornling"),
                         ("trebuchet", "bramble_nest"), ("seedcaster", "militia"), ("elder_walker", "barracks") })
                Line($"  {attacker,-13} hits {target,-16} -> {Text(_audio.ImpactSound(attacker, target))}");
            Check(_audio.ImpactSound("militia", "knight") == "hit_melee_metal" && _audio.ImpactSound("longbowman", "mossback_treant") == "arrow_impact_wood"
                  && _audio.ImpactSound("thornling", "highmark_castle") == "hit_melee_stone", "melee and arrow impacts follow the target's material");

            Line();
            Line(_fails == 0 ? "RESULT: all checks passed" : $"RESULT: {_fails} check(s) failed");
        }
        catch (Exception ex)
        {
            Line($"[FAIL] the check stopped: {ex}");
        }

        var path = _main.Args.GetString("audio-check", Screenshot.DefaultOutput("audio_check.txt"));
        ViewerMode.WriteText(path, _report.ToString());
        GD.Print($"[audio-check] report: {path}");
        _main.Quit(_fails == 0 ? 0 : 1);
    }

    private static string Text(string id) => id.Length > 0 ? id : "(none: the event table's fallback plays)";

    private async Task Settle()
    {
        _audio.StopOneShots();
        await Screenshot.Seconds(this, 0.25);
    }

    private (int Played, int Dropped, int Stolen, int Merged, int OutOfRange) Snapshot()
        => (_audio.Played, _audio.Dropped, _audio.Stolen, _audio.Merged, _audio.OutOfRange);

    private static string Delta((int Played, int Dropped, int Stolen, int Merged, int OutOfRange) a, (int Played, int Dropped, int Stolen, int Merged, int OutOfRange) b)
        => $"{b.Played - a.Played} played, {b.Dropped - a.Dropped} dropped, {b.Stolen - a.Stolen} taken over, {b.Merged - a.Merged} merged";
}
