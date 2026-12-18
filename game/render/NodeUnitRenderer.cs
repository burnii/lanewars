using System.Collections.Generic;
using Godot;

namespace LaneWars.Render;

/// <summary>
/// The straightforward implementation: every unit is its own node tree (the model scene with a
/// Skeleton3D and an AnimationPlayer). Simple and exact, but each unit costs CPU animation,
/// skeleton updates and several draw calls. Kept as the reference the instanced renderer is
/// measured against, and for cases with few units (asset viewer, menus).
/// </summary>
public sealed partial class NodeUnitRenderer : Node3D, IUnitRenderer
{
    private sealed class Entry
    {
        public Node3D Node = null!;
        public AnimationPlayer? Player;
        public string UnitId = "";
        public string Animation = "";
        public List<MeshInstance3D> Meshes = new();
    }

    private readonly Dictionary<int, Entry> _entries = new();
    private readonly Dictionary<string, (Dictionary<string, float> Lengths, float Height)> _info = new();
    private int _next;

    public string RendererName => "nodes";
    public int Count => _entries.Count;

    public override void _Ready()
    {
        Name = "NodeUnits";
    }

    private static Node3D Make(string unitId)
        => (unitId != StandInUnit.Id ? ModelLibrary.Instantiate(ModelKind.Unit, unitId) : null) ?? StandInUnit.Instantiate();

    public int Spawn(string unitId, Team team, Vector3 position, float yaw)
    {
        var node = Make(unitId);
        node.Position = position;
        node.Rotation = new Vector3(0, yaw, 0);
        AddChild(node);
        TeamColors.Apply(node, team);
        var entry = new Entry
        {
            Node = node,
            Player = ModelLibrary.FindAnimationPlayer(node),
            UnitId = unitId,
            Meshes = TeamColors.FindMeshes(node),
        };
        var handle = _next++;
        _entries[handle] = entry;
        Play(handle, UnitAnim.Idle);
        if (entry.Player != null && entry.Player.IsPlaying())
            entry.Player.Seek((handle * 0.618034f) % 1f * 2f % entry.Player.CurrentAnimationLength, true);
        return handle;
    }

    public void SetTransform(int handle, Vector3 position, float yaw)
    {
        if (!_entries.TryGetValue(handle, out var e)) return;
        e.Node.Position = position;
        e.Node.Rotation = new Vector3(0, yaw, 0);
    }

    public void Play(int handle, string animation, float speed = 1f, bool restart = false)
    {
        if (!_entries.TryGetValue(handle, out var e) || e.Player == null) return;
        if (!e.Player.HasAnimation(animation))
        {
            if (!e.Player.HasAnimation(UnitAnim.Idle)) return;
            animation = UnitAnim.Idle;
        }
        if (e.Animation == animation && !restart)
        {
            e.Player.SpeedScale = speed;
            return;
        }
        e.Animation = animation;
        e.Player.SpeedScale = speed;
        if (restart) e.Player.Stop();
        e.Player.Play(animation, customBlend: 0.14);
    }

    public void SetTeam(int handle, Team team)
    {
        if (_entries.TryGetValue(handle, out var e)) TeamColors.Apply(e.Node, team);
    }

    public void Flash(int handle, float strength = 1f)
    {
        // Not implemented for node units: it would need a per-instance material. The instanced
        // renderer, which the game uses, implements it.
    }

    public void SetOpacity(int handle, float opacity)
    {
        if (!_entries.TryGetValue(handle, out var e)) return;
        foreach (var mesh in e.Meshes) mesh.Transparency = 1f - Mathf.Clamp(opacity, 0f, 1f);
    }

    public void Remove(int handle)
    {
        if (!_entries.Remove(handle, out var e)) return;
        e.Node.QueueFree();
    }

    public void Clear()
    {
        foreach (var e in _entries.Values) e.Node.QueueFree();
        _entries.Clear();
    }

    private (Dictionary<string, float> Lengths, float Height) Info(string unitId)
    {
        if (_info.TryGetValue(unitId, out var info)) return info;
        var probe = Make(unitId);
        var lengths = new Dictionary<string, float>();
        var player = ModelLibrary.FindAnimationPlayer(probe);
        if (player != null)
            foreach (var name in player.GetAnimationList())
                lengths[ModelLibrary.BaseName(name)] = (float)player.GetAnimation(name).Length;
        probe.Free();
        var height = UnitArchetypes.Get(unitId, this).Height;
        info = (lengths, height);
        _info[unitId] = info;
        return info;
    }

    public float AnimationLength(string unitId, string animation)
        => Info(unitId).Lengths.TryGetValue(animation, out var length) ? length : 0f;

    public float UnitHeight(string unitId) => Info(unitId).Height;
}
