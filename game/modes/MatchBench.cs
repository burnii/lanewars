using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using Godot;
using LaneWars.App;
using LaneWars.Cameras;
using LaneWars.Game;
using LaneWars.Sim;

namespace LaneWars.Modes;

/// <summary>
/// <c>--bench=&lt;game seconds&gt;</c>: runs an AI-against-AI match fast until that round time
/// (default 480), then measures frame times at normal speed from three camera positions and
/// quits. Vertical sync is switched off for the measurement unless --vsync is given.
/// </summary>
public sealed partial class MatchBench : Node
{
    private readonly List<double> _frameMs = new();
    private ulong _last;
    private bool _measuring;
    private double _simMs, _cpu, _gpu, _draws;
    private GameMode _game = null!;

    public override void _Ready()
    {
        Name = "MatchBench";
        _game = GetParent<GameMode>();
        _game.ScriptOwnsExit = true;
        _ = Run();
    }

    private async Task Run()
    {
        var main = Main.Instance;
        var args = main.Args;
        var target = Math.Max(args.GetFloat("bench", 480f), 10f);
        var seconds = args.GetFloat("duration", 8f);
        if (!args.Has("vsync")) DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        await Screenshot.Frames(this, 10);

        var runner = _game.Runner;
        runner.Speed = args.GetFloat("speed", 16f);
        var started = Time.GetTicksMsec();
        // The latest moment of the longest round that reaches the target; a short match is measured at its busiest.
        while (_game.Current == GameMode.Stage.Match)
        {
            await Screenshot.Frames(this, 1);
            var m = runner.Match;
            if (m.Phase == MatchPhase.Playing && m.RoundTick * MatchRunner.TickSeconds >= target) break;
            if (Time.GetTicksMsec() - started > 600_000) break;
        }
        if (_game.Current != GameMode.Stage.Match)
        {
            GD.PushWarning($"[bench] the match ended before a round reached {target:0} s; nothing measured. Try a smaller --bench value.");
            main.Quit(1);
            return;
        }

        var match = runner.Match;
        runner.Speed = 1f;
        var size = GetWindow().Size;
        var rig = main.Rig;
        var fight = main.Battlefield.Layout.CentreWorld;
        var most = -1;
        foreach (var unit in match.Units)
        {
            var near = 0;
            foreach (var other in match.Units)
                if (Math.Abs(other.X - unit.X) < 8000) near++;
            if (near > most) { most = near; fight = MatchView.W(unit.X, unit.Y); }
        }
        GD.Print($"[bench] {size.X}x{size.Y}, quality {(main.Quality.Current == Quality.High ? "high" : "low")}, round {match.Round} at {match.RoundTick * MatchRunner.TickSeconds:0} s, " +
                 $"{match.Units.Count} units, {match.Buildings.Count} buildings, gpu {RenderingServer.GetVideoAdapterName()}");
        RenderingServer.ViewportSetMeasureRenderTime(GetViewport().GetViewportRid(), true);

        await Measure("overview", rig.ShotOverview, seconds);
        await Measure("default view", new CameraShot(fight, rig.DefaultDistance), seconds);
        await Measure("close on the fight", new CameraShot(fight, 24f), seconds);
        if (args.Has("out")) await Screenshot.Save(this, args.GetString("out").TrimEnd('/', '\\') + "/bench.png");
        main.Quit();
    }

    private async Task Measure(string name, CameraShot shot, float seconds)
    {
        var main = Main.Instance;
        main.Rig.Snap(shot);
        await Screenshot.Seconds(this, 1.5);
        _frameMs.Clear();
        _simMs = _cpu = _gpu = _draws = 0;
        _last = Time.GetTicksUsec();
        _measuring = true;
        await Screenshot.Seconds(this, seconds);
        _measuring = false;

        var sorted = new List<double>(_frameMs);
        sorted.Sort();
        var n = Math.Max(sorted.Count, 1);
        double sum = 0;
        foreach (var ms in sorted) sum += ms;
        var avg = sum / n;
        var worst = Math.Max(1, n / 100);
        double worstSum = 0;
        for (var i = Math.Max(sorted.Count - worst, 0); i < sorted.Count; i++) worstSum += sorted[i];
        var match = _game.Runner.Match;
        GD.Print(string.Format(CultureInfo.InvariantCulture,
            "[bench] {0,-18} avg {1,6:0.00} ms ({2,6:0.0} fps)  1% low {3,6:0.0} fps  max {4,6:0.00} ms  sim {5,5:0.00} ms  cpu {6,5:0.00} ms  gpu {7,5:0.00} ms  draws {8,5:0}  units {9}  numbers {10}  effects {11}",
            name, avg, 1000.0 / Math.Max(avg, 1e-6), 1000.0 / Math.Max(worstSum / worst, 1e-6), sorted.Count > 0 ? sorted[^1] : 0,
            _simMs / n, _cpu / n, _gpu / n, _draws / n, match.Units.Count, _game.View?.Numbers.Count ?? 0, main.Effects.ActiveCount));
    }

    public override void _Process(double delta)
    {
        if (!_measuring) return;
        var now = Time.GetTicksUsec();
        _frameMs.Add((now - _last) / 1000.0);
        _last = now;
        _simMs += _game.Runner.SimMsLastFrame;
        var rid = GetViewport().GetViewportRid();
        _cpu += RenderingServer.ViewportGetMeasuredRenderTimeCpu(rid) + RenderingServer.GetFrameSetupTimeCpu();
        _gpu += RenderingServer.ViewportGetMeasuredRenderTimeGpu(rid);
        _draws += Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame);
    }
}
