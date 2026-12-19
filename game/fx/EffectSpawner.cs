using System;
using System.Collections.Generic;
using Godot;

namespace LaneWars.Fx;

/// <summary>
/// Pooled world-space effects. <see cref="Spawn"/> places an effect, plays it once and takes it
/// back into the pool when it has finished, so combat with hundreds of hits per second does not
/// create or free nodes.
///
/// An effect is found by id in this order:
///  1. a factory registered in code with <see cref="Register"/>;
///  2. the scene res://vfx/&lt;id&gt;.tscn;
///  3. a small fallback puff, with one warning, so a missing effect is visible but harmless.
///
/// Rules for effect scenes (and factories): root is a Node3D at the effect origin; particle
/// nodes are one-shot; nothing frees itself. The play time is the root's metadata "lifetime"
/// (seconds) if present, otherwise the longest particle lifetime plus a margin. A root with a
/// method "on_spawn(scale, color)" gets called (optional hook for scripted effects).
/// </summary>
public sealed partial class EffectSpawner : Node3D
{
    /// <summary>Upper bound of simultaneously playing effects of one id; further spawns are dropped.</summary>
    public int MaxActivePerEffect = 48;
    /// <summary>Upper bound of all playing effects.</summary>
    public int MaxActiveTotal = 320;

    private sealed class Kind
    {
        public string Id = "";
        public Func<Node3D>? Factory;
        public PackedScene? Scene;
        public float Lifetime = 1f;
        public readonly Stack<Node3D> Free = new();
        public int Active;
    }

    private struct Playing
    {
        public Kind Kind;
        public Node3D Node;
        public double EndTime;
    }

    private readonly Dictionary<string, Kind> _kinds = new();
    private readonly List<Playing> _playing = new();
    private double _now;

    public int ActiveCount => _playing.Count;

    public override void _Ready()
    {
        Name = "Effects";
        BuiltinEffects.RegisterAll(this);
    }

    /// <summary>Registers an effect made in code. <paramref name="lifetime"/> ≤ 0 = work it out from the particles.</summary>
    public void Register(string id, Func<Node3D> factory, float lifetime = 0f)
    {
        _kinds[id] = new Kind { Id = id, Factory = factory, Lifetime = lifetime };
    }

    public bool Has(string id) => _kinds.ContainsKey(id) || ResourceLoader.Exists($"res://vfx/{id}.tscn");

    private Kind KindFor(string id)
    {
        if (_kinds.TryGetValue(id, out var kind)) return kind;
        kind = new Kind { Id = id };
        var path = $"res://vfx/{id}.tscn";
        if (ResourceLoader.Exists(path)) kind.Scene = GD.Load<PackedScene>(path);
        else
        {
            GD.PushWarning($"[vfx] effect '{id}' not found (no factory, no {path}); using the fallback puff");
            kind.Factory = BuiltinEffects.FallbackPuff;
        }
        _kinds[id] = kind;
        return kind;
    }

    /// <summary>Plays an effect at a world position. Returns false if it was dropped by the limits.</summary>
    public bool Spawn(string id, Vector3 position, float yaw = 0f, float scale = 1f, Color? color = null)
    {
        if (string.IsNullOrEmpty(id)) return false;
        var kind = KindFor(id);
        if (kind.Active >= MaxActivePerEffect || _playing.Count >= MaxActiveTotal) return false;

        Node3D node;
        if (kind.Free.Count > 0) node = kind.Free.Pop();
        else
        {
            node = kind.Scene != null ? kind.Scene.Instantiate<Node3D>() : kind.Factory!();
            AddChild(node);
            if (kind.Lifetime <= 0f) kind.Lifetime = MeasureLifetime(node);
        }

        node.Transform = new Transform3D(new Basis(Vector3.Up, yaw).Scaled(Vector3.One * scale), position);
        node.Visible = true;
        Restart(node);
        if (node.HasMethod("on_spawn")) node.Call("on_spawn", scale, color ?? Colors.White);

        kind.Active++;
        _playing.Add(new Playing { Kind = kind, Node = node, EndTime = _now + kind.Lifetime });
        return true;
    }

    private static float MeasureLifetime(Node3D root)
    {
        if (root.HasMeta("lifetime")) return root.GetMeta("lifetime").AsSingle();
        var longest = 0.3f;
        Visit(root, n =>
        {
            if (n is GpuParticles3D gp) longest = Mathf.Max(longest, (float)(gp.Lifetime / Mathf.Max(gp.SpeedScale, 0.01)) + 0.15f);
            else if (n is CpuParticles3D cp) longest = Mathf.Max(longest, (float)(cp.Lifetime / Mathf.Max(cp.SpeedScale, 0.01)) + 0.15f);
            else if (n is AnimationPlayer ap && !string.IsNullOrEmpty(ap.Autoplay) && ap.HasAnimation(ap.Autoplay))
                longest = Mathf.Max(longest, (float)ap.GetAnimation(ap.Autoplay).Length);
        });
        return longest;
    }

    private static void Restart(Node root)
    {
        Visit(root, n =>
        {
            if (n is GpuParticles3D gp) gp.Restart();
            else if (n is CpuParticles3D cp) cp.Restart();
            else if (n is IEffectPart part) part.Restart();
            else if (n is AnimationPlayer ap && !string.IsNullOrEmpty(ap.Autoplay))
            {
                ap.Stop();
                ap.Play(ap.Autoplay);
            }
        });
    }

    private static void Visit(Node node, Action<Node> action)
    {
        action(node);
        foreach (var child in node.GetChildren()) Visit(child, action);
    }

    public override void _Process(double delta)
    {
        _now += delta;
        for (var i = _playing.Count - 1; i >= 0; i--)
        {
            var p = _playing[i];
            if (p.EndTime > _now) continue;
            p.Node.Visible = false;
            p.Kind.Free.Push(p.Node);
            p.Kind.Active--;
            _playing[i] = _playing[^1];
            _playing.RemoveAt(_playing.Count - 1);
        }
    }

    /// <summary>Stops everything and empties the pools.</summary>
    public void Clear()
    {
        foreach (var p in _playing) p.Node.QueueFree();
        _playing.Clear();
        foreach (var kind in _kinds.Values)
        {
            while (kind.Free.Count > 0) kind.Free.Pop().QueueFree();
            kind.Active = 0;
        }
    }
}
