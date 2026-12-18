using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading.Tasks;
using Godot;
using LaneWars.App;
using LaneWars.Render;

namespace LaneWars.Modes;

/// <summary>
/// <c>--stress=N[,N...]</c>: rendering scale test. For each unit renderer (<c>--renderer=instanced|nodes|both</c>)
/// and each count it fills the lane with N animated, moving units of both teams, all on screen
/// at the widest zoom, and measures frame times with vertical sync off.
///
/// Printed per run and written to &lt;out&gt;/stress.json:
///   avg_ms / avg_fps   mean frame time and the frame rate it gives
///   low1_fps           frame rate of the slowest 1 % of frames (mean of their frame times)
///   p99_ms, max_ms     99th percentile and worst frame time
///   cpu_ms, gpu_ms     the renderer's own measurement of the main viewport
///   draw_calls, prims  per frame, from the engine's counters
/// N = 0 measures the empty battlefield.
///
/// Other switches: --unit=&lt;id&gt; (default: first model in assets/models/units, else the stand-in),
/// --duration=&lt;s&gt; (default 8), --size=WxH (use 2560x1440 for the target), --out=&lt;dir&gt;.
/// </summary>
public sealed partial class StressMode : Node
{
    private sealed class Mover
    {
        public int Handle;
        public int Player;
        public Vector3 Pos;
        public float Speed;
        public bool Walking;
        public float AttackTimer;
        public float AttackLength;
    }

    private readonly List<Mover> _movers = new();
    private IUnitRenderer? _units;
    private Node3D? _rendererNode;
    private readonly List<double> _frameMs = new(8192);
    private bool _measuring;
    private ulong _lastTick;
    private double _cpuSum, _gpuSum, _drawCalls, _prims;
    private int _samples;
    private float _minX, _maxX;

    public override void _Ready() => _ = Run();

    private async Task Run()
    {
        var main = Main.Instance;
        var args = main.Args;
        var counts = new List<int>();
        foreach (var part in args.GetString("stress", "600").Split(','))
            if (int.TryParse(part, out var n) && n >= 0) counts.Add(n);
        if (counts.Count == 0) counts.Add(600);

        var rendererArg = args.GetString("renderer", "both").ToLowerInvariant();
        var renderers = rendererArg == "both" ? new[] { "instanced", "nodes" } : new[] { rendererArg };
        var duration = args.GetFloat("duration", 8f);
        var models = ModelLibrary.List(ModelKind.Unit);
        var unitId = args.GetString("unit", models.Count > 0 ? models[0] : StandInUnit.Id);
        var outDir = args.GetString("out", Screenshot.DefaultOutput("stress")).TrimEnd('/', '\\');

        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        Engine.MaxFps = 0;
        AudioServer.SetBusMute(0, true);
        main.Presenter.Enabled = false;
        var viewport = GetViewport();
        RenderingServer.ViewportSetMeasureRenderTime(viewport.GetViewportRid(), true);

        main.Rig.Snap(main.Rig.ShotOverview);
        await Screenshot.Frames(this, 20);

        var size = viewport.GetVisibleRect().Size;
        var windowSize = GetWindow().Size;
        GD.Print($"[stress] window {windowSize.X}x{windowSize.Y}, quality {main.Quality.Current.Name}, unit '{unitId}', {duration:0.#} s per run");

        var results = new List<Dictionary<string, object>>();
        var first = true;
        foreach (var renderer in renderers)
        {
            foreach (var count in counts)
            {
                if (count == 0 && !first && results.Exists(r => (int)r["units"] == 0)) continue;
                Populate(renderer, unitId, count);
                // Warm-up: shader compilation, pools, first-use allocations.
                await Screenshot.Seconds(this, 1.5);
                await Screenshot.Frames(this, 5);

                _frameMs.Clear();
                _cpuSum = _gpuSum = _drawCalls = _prims = 0;
                _samples = 0;
                _lastTick = Time.GetTicksUsec();
                _measuring = true;
                await Screenshot.Seconds(this, duration);
                _measuring = false;

                var result = Summarise(count == 0 ? "none" : renderer, unitId, count, windowSize);
                results.Add(result);
                // One picture per run shows what was measured.
                var shot = await Screenshot.Grab(this);
                Screenshot.SaveImage(shot, $"{outDir}/stress_{(count == 0 ? "empty" : renderer)}_{count}.png");
                first = false;

                Depopulate();
                await Screenshot.Frames(this, 6);
            }
        }

        WriteJson($"{outDir}/stress.json", results, windowSize, main.Quality.Current.Name, unitId);
        GD.Print($"[stress] done: {ProjectSettings.GlobalizePath(outDir)}");
        if (!args.Has("stay")) main.Quit();
    }

    private void Populate(string renderer, string unitId, int count)
    {
        var main = Main.Instance;
        var layout = main.Battlefield.Layout;
        if (count == 0) return;

        _rendererNode = renderer == "nodes" ? new NodeUnitRenderer() : new InstancedUnitRenderer();
        main.World.AddChild(_rendererNode);
        _units = (IUnitRenderer)_rendererNode;

        // Two armies fill the lane between the castles; the front lines meet in the middle.
        var lane = layout.Lane;
        _minX = lane.Position.X + 9f;
        _maxX = lane.End.X - 9f;
        var mid = layout.MidX;
        var rng = new Random(99);
        var attackLength = Mathf.Max(_units.AnimationLength(unitId, UnitAnim.Attack), 0.5f);
        for (var i = 0; i < count; i++)
        {
            var player = i % 2;
            var dir = player == 0 ? 1f : -1f;
            var depth = (float)rng.NextDouble();
            var x = mid - dir * (0.8f + depth * (mid - _minX - 0.8f));
            var z = Mathf.Lerp(lane.Position.Y + 0.8f, lane.End.Y - 0.8f, (float)rng.NextDouble());
            var mover = new Mover
            {
                Player = player,
                Pos = new Vector3(x, 0, z),
                Speed = 1.8f + (float)rng.NextDouble() * 0.9f,
                // Front third fights, the rest marches.
                Walking = depth > 0.3f,
                AttackLength = attackLength,
                AttackTimer = (float)rng.NextDouble() * attackLength,
            };
            mover.Handle = _units.Spawn(unitId, TeamColors.OfPlayer(player), mover.Pos, Facing.March(player));
            _units.Play(mover.Handle, mover.Walking ? UnitAnim.Walk : UnitAnim.Attack, 0.9f + (float)rng.NextDouble() * 0.3f);
            _movers.Add(mover);
        }
    }

    private void Depopulate()
    {
        _movers.Clear();
        _units = null;
        _rendererNode?.QueueFree();
        _rendererNode = null;
    }

    public override void _Process(double delta)
    {
        if (_units != null)
        {
            var dt = (float)delta;
            var mid = Main.Instance.Battlefield.Layout.MidX;
            foreach (var m in _movers)
            {
                var dir = m.Player == 0 ? 1f : -1f;
                if (m.Walking)
                {
                    // March towards the middle, then start again at the back: constant density.
                    m.Pos.X += dir * m.Speed * dt;
                    if ((mid - dir * 6f - m.Pos.X) * dir < 0f) m.Pos.X = m.Player == 0 ? _minX : _maxX;
                    _units.SetTransform(m.Handle, m.Pos, Facing.March(m.Player));
                }
                else
                {
                    m.AttackTimer += dt;
                    if (m.AttackTimer >= m.AttackLength + 0.2f)
                    {
                        m.AttackTimer = 0f;
                        _units.Play(m.Handle, UnitAnim.Attack, 1f, restart: true);
                        _units.Flash(m.Handle, 0.6f);
                    }
                    _units.SetTransform(m.Handle, m.Pos, Facing.March(m.Player));
                }
            }
        }

        if (!_measuring) return;
        var now = Time.GetTicksUsec();
        _frameMs.Add((now - _lastTick) / 1000.0);
        _lastTick = now;
        var rid = GetViewport().GetViewportRid();
        _cpuSum += RenderingServer.ViewportGetMeasuredRenderTimeCpu(rid) + RenderingServer.GetFrameSetupTimeCpu();
        _gpuSum += RenderingServer.ViewportGetMeasuredRenderTimeGpu(rid);
        _drawCalls += Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame);
        _prims += Performance.GetMonitor(Performance.Monitor.RenderTotalPrimitivesInFrame);
        _samples++;
    }

    private Dictionary<string, object> Summarise(string renderer, string unitId, int count, Vector2I windowSize)
    {
        var sorted = new List<double>(_frameMs);
        sorted.Sort();
        var n = Math.Max(sorted.Count, 1);
        double sum = 0;
        foreach (var ms in sorted) sum += ms;
        var avg = sum / n;
        var worstCount = Math.Max(1, n / 100);
        double worstSum = 0;
        for (var i = sorted.Count - worstCount; i < sorted.Count && i >= 0; i++) worstSum += sorted[i];
        var low1Ms = worstSum / worstCount;
        var p99 = sorted.Count > 0 ? sorted[Math.Min(sorted.Count - 1, (int)(sorted.Count * 0.99))] : 0;
        var max = sorted.Count > 0 ? sorted[^1] : 0;
        var s = Math.Max(_samples, 1);

        var result = new Dictionary<string, object>
        {
            ["renderer"] = renderer,
            ["unit"] = unitId,
            ["units"] = count,
            ["frames"] = sorted.Count,
            ["avg_ms"] = Math.Round(avg, 3),
            ["avg_fps"] = Math.Round(1000.0 / Math.Max(avg, 1e-6), 1),
            ["low1_fps"] = Math.Round(1000.0 / Math.Max(low1Ms, 1e-6), 1),
            ["p99_ms"] = Math.Round(p99, 3),
            ["max_ms"] = Math.Round(max, 3),
            ["cpu_ms"] = Math.Round(_cpuSum / s, 3),
            ["gpu_ms"] = Math.Round(_gpuSum / s, 3),
            ["draw_calls"] = Math.Round(_drawCalls / s),
            ["prims"] = Math.Round(_prims / s),
        };
        GD.Print(string.Format(CultureInfo.InvariantCulture,
            "[stress] {0,-9} units={1,5}  avg {2,7:0.00} ms ({3,6:0.0} fps)  1% low {4,6:0.0} fps  p99 {5,6:0.00} ms  max {6,6:0.00} ms  " +
            "cpu {7,5:0.00} ms  gpu {8,5:0.00} ms  draws {9,5:0}  prims {10:0}",
            renderer, count, avg, 1000.0 / Math.Max(avg, 1e-6), 1000.0 / Math.Max(low1Ms, 1e-6), p99, max,
            _cpuSum / s, _gpuSum / s, _drawCalls / s, _prims / s));
        return result;
    }

    private static void WriteJson(string path, List<Dictionary<string, object>> results, Vector2I size, string quality, string unitId)
    {
        var sb = new StringBuilder();
        sb.Append("{\n");
        sb.Append($"  \"window\": \"{size.X}x{size.Y}\",\n  \"quality\": \"{quality}\",\n  \"unit\": \"{unitId}\",\n");
        sb.Append($"  \"gpu\": \"{RenderingServer.GetVideoAdapterName()}\",\n  \"runs\": [\n");
        for (var i = 0; i < results.Count; i++)
        {
            sb.Append("    {");
            var firstKey = true;
            foreach (var (key, value) in results[i])
            {
                if (!firstKey) sb.Append(", ");
                firstKey = false;
                sb.Append('"').Append(key).Append("\": ");
                if (value is string str) sb.Append('"').Append(str).Append('"');
                else sb.Append(Convert.ToString(value, CultureInfo.InvariantCulture));
            }
            sb.Append(i < results.Count - 1 ? "},\n" : "}\n");
        }
        sb.Append("  ]\n}\n");
        var abs = path.StartsWith("user://") || path.StartsWith("res://") ? ProjectSettings.GlobalizePath(path) : path;
        DirAccess.MakeDirRecursiveAbsolute(abs.Replace('\\', '/').Substring(0, abs.Replace('\\', '/').LastIndexOf('/')));
        using var file = FileAccess.Open(abs, FileAccess.ModeFlags.Write);
        if (file == null)
        {
            GD.PushError($"[stress] cannot write {abs}");
            return;
        }
        file.StoreString(sb.ToString());
    }
}
