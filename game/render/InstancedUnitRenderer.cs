using System;
using System.Collections.Generic;
using Godot;

namespace LaneWars.Render;

/// <summary>
/// Draws all units of one type with a single MultiMesh; skinning and animation happen in the
/// vertex shader from a baked bone texture (see <see cref="UnitBaker"/>). Per frame the CPU only
/// advances each unit's animation clock and writes 20 floats per unit into one buffer per unit
/// type. Cost is nearly flat in the number of units: one draw call per unit type and pass.
/// </summary>
public sealed partial class InstancedUnitRenderer : Node3D, IUnitRenderer
{
    private const int Stride = 20;         // 12 transform + 4 colour + 4 custom
    private const float BlendTime = 0.14f; // seconds of cross-fade between animations
    private const float FlashTime = 0.18f;

    private sealed class Batch
    {
        public UnitArchetype Arch = null!;
        public MultiMesh Multi = null!;
        public MultiMeshInstance3D Node = null!;
        public float[] Buffer = Array.Empty<float>();
        public int[] SlotToHandle = Array.Empty<int>();
        public int Count;
        public int Capacity;
        public float Height;
        public int Index;
    }

    private struct Unit
    {
        public bool Alive;
        public int Batch;
        public int Slot;
        public Vector3 Position;
        public float Yaw;
        public Color TeamLinear;
        public int Clip;
        public float Time;
        public float Speed;
        public float PrevRow;    // frozen pose of the animation we are blending away from
        public float Blend;      // 1 → 0
        public float Flash;      // 1 → 0
        public float Opacity;
    }

    private readonly List<Batch> _batches = new();
    private readonly Dictionary<string, int> _batchByUnit = new();
    private Unit[] _units = new Unit[256];
    private readonly Stack<int> _free = new();
    private int _highWater;

    /// <summary>World box all units stay inside; MultiMeshes are culled as a whole against it.</summary>
    public Aabb WorldBounds = new(new Vector3(-200, -2, -120), new Vector3(520, 30, 240));

    /// <summary>Scales every animation clock: the game speed, 0 while paused.</summary>
    public float TimeScale = 1f;

    public string RendererName => "instanced";
    public int Count { get; private set; }

    private float _rimStrength;

    /// <summary>Rim light on all units (0 = off). See docs/CLIENT.md, "Outline or rim".</summary>
    public float RimStrength
    {
        get => _rimStrength;
        set
        {
            _rimStrength = value;
            foreach (var b in _batches) b.Arch.Material.SetShaderParameter("rim_strength", value);
        }
    }

    public override void _Ready()
    {
        Name = "InstancedUnits";
    }

    private Batch BatchFor(string unitId)
    {
        if (_batchByUnit.TryGetValue(unitId, out var index)) return _batches[index];
        var arch = UnitArchetypes.Get(unitId, this);
        arch.Material.SetShaderParameter("rim_strength", _rimStrength);
        var batch = new Batch
        {
            Arch = arch,
            Multi = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                UseColors = true,
                UseCustomData = true,
                Mesh = arch.Mesh,
                CustomAabb = WorldBounds,
            },
            Height = arch.Height,
        };
        Grow(batch, 128);
        batch.Node = new MultiMeshInstance3D
        {
            Name = $"Units_{unitId}",
            Multimesh = batch.Multi,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On,
        };
        AddChild(batch.Node);
        batch.Index = _batches.Count;
        _batches.Add(batch);
        _batchByUnit[unitId] = batch.Index;
        return batch;
    }

    private static void Grow(Batch batch, int capacity)
    {
        batch.Capacity = capacity;
        Array.Resize(ref batch.Buffer, capacity * Stride);
        Array.Resize(ref batch.SlotToHandle, capacity);
        batch.Multi.InstanceCount = capacity;
        batch.Multi.VisibleInstanceCount = batch.Count;
    }

    // ------------------------------------------------------------------ IUnitRenderer

    public int Spawn(string unitId, Team team, Vector3 position, float yaw)
    {
        var batch = BatchFor(unitId);
        if (batch.Count == batch.Capacity) Grow(batch, batch.Capacity * 2);

        int handle;
        if (_free.Count > 0) handle = _free.Pop();
        else
        {
            handle = _highWater++;
            if (handle >= _units.Length) Array.Resize(ref _units, _units.Length * 2);
        }

        var slot = batch.Count++;
        batch.SlotToHandle[slot] = handle;
        _units[handle] = new Unit
        {
            Alive = true,
            Batch = batch.Index,
            Slot = slot,
            Position = position,
            Yaw = yaw,
            TeamLinear = TeamColors.Of(team).SrgbToLinear(),
            Clip = batch.Arch.ClipIndex(UnitAnim.Idle),
            // Offset idle clocks so a crowd does not breathe in sync.
            Time = (handle * 0.618034f) % 1f * 2f,
            Speed = 1f,
            Opacity = 1f,
        };
        Count++;
        return handle;
    }

    private bool Valid(int handle) => handle >= 0 && handle < _highWater && _units[handle].Alive;

    public void SetTransform(int handle, Vector3 position, float yaw)
    {
        if (!Valid(handle)) return;
        _units[handle].Position = position;
        _units[handle].Yaw = yaw;
    }

    public void Play(int handle, string animation, float speed = 1f, bool restart = false)
    {
        if (!Valid(handle)) return;
        ref var u = ref _units[handle];
        var arch = _batches[u.Batch].Arch;
        var clip = arch.ClipIndex(animation);
        u.Speed = speed;
        if (clip == u.Clip && !restart) return;
        u.PrevRow = Row(arch.Clips[u.Clip], u.Time);
        u.Blend = 1f;
        u.Clip = clip;
        u.Time = 0f;
    }

    public void SetTeam(int handle, Team team)
    {
        if (Valid(handle)) _units[handle].TeamLinear = TeamColors.Of(team).SrgbToLinear();
    }

    public void Flash(int handle, float strength = 1f)
    {
        if (Valid(handle)) _units[handle].Flash = Mathf.Clamp(strength, 0f, 1f);
    }

    public void SetOpacity(int handle, float opacity)
    {
        if (Valid(handle)) _units[handle].Opacity = Mathf.Clamp(opacity, 0f, 1f);
    }

    /// <summary>Jumps the current animation to a time in seconds (asset viewer; not part of the interface).</summary>
    public void SetAnimationTime(int handle, float seconds)
    {
        if (!Valid(handle)) return;
        _units[handle].Time = seconds;
        _units[handle].Blend = 0f;
    }

    public void Remove(int handle)
    {
        if (!Valid(handle)) return;
        ref var u = ref _units[handle];
        var batch = _batches[u.Batch];
        // Fill the hole with the last unit of the batch.
        var last = batch.Count - 1;
        if (u.Slot != last)
        {
            var moved = batch.SlotToHandle[last];
            batch.SlotToHandle[u.Slot] = moved;
            _units[moved].Slot = u.Slot;
        }
        batch.Count--;
        u.Alive = false;
        _free.Push(handle);
        Count--;
    }

    public void Clear()
    {
        foreach (var b in _batches)
        {
            b.Count = 0;
            b.Multi.VisibleInstanceCount = 0;
        }
        Array.Clear(_units, 0, _highWater);
        _free.Clear();
        _highWater = 0;
        Count = 0;
    }

    public float AnimationLength(string unitId, string animation)
    {
        var arch = BatchFor(unitId).Arch;
        return arch.HasClip(animation) ? arch.Clips[arch.ClipIndex(animation)].Length : 0f;
    }

    public float UnitHeight(string unitId) => BatchFor(unitId).Height;

    // ------------------------------------------------------------------ per frame

    private static float Row(UnitClip clip, float time)
    {
        var frame = time * clip.Fps;
        if (clip.Loop) frame -= Mathf.Floor(frame / clip.Frames) * clip.Frames;
        else frame = Mathf.Min(frame, clip.Frames);
        return clip.StartRow + frame;
    }

    public override void _Process(double delta)
    {
        var dt = (float)delta;
        var blendStep = dt / BlendTime;
        var flashStep = dt / FlashTime;

        foreach (var batch in _batches)
        {
            if (batch.Count == 0)
            {
                if (batch.Multi.VisibleInstanceCount != 0) batch.Multi.VisibleInstanceCount = 0;
                continue;
            }
            var clips = batch.Arch.Clips;
            var buffer = batch.Buffer;
            for (var slot = 0; slot < batch.Count; slot++)
            {
                ref var u = ref _units[batch.SlotToHandle[slot]];
                u.Time += dt * u.Speed * TimeScale;
                if (u.Blend > 0f) u.Blend = Mathf.Max(0f, u.Blend - blendStep);
                if (u.Flash > 0f) u.Flash = Mathf.Max(0f, u.Flash - flashStep);

                var sin = Mathf.Sin(u.Yaw);
                var cos = Mathf.Cos(u.Yaw);
                var o = slot * Stride;
                // Rows of the 3x4 transform: rotation about Y by yaw, then translation.
                buffer[o + 0] = cos; buffer[o + 1] = 0f; buffer[o + 2] = sin; buffer[o + 3] = u.Position.X;
                buffer[o + 4] = 0f; buffer[o + 5] = 1f; buffer[o + 6] = 0f; buffer[o + 7] = u.Position.Y;
                buffer[o + 8] = -sin; buffer[o + 9] = 0f; buffer[o + 10] = cos; buffer[o + 11] = u.Position.Z;
                buffer[o + 12] = u.TeamLinear.R; buffer[o + 13] = u.TeamLinear.G; buffer[o + 14] = u.TeamLinear.B; buffer[o + 15] = u.Opacity;
                buffer[o + 16] = Row(clips[u.Clip], u.Time);
                buffer[o + 17] = u.PrevRow;
                // Smooth the cross-fade a little.
                buffer[o + 18] = u.Blend * u.Blend * (3f - 2f * u.Blend);
                buffer[o + 19] = u.Flash;
            }
            batch.Multi.VisibleInstanceCount = batch.Count;
            RenderingServer.MultimeshSetBuffer(batch.Multi.GetRid(), batch.Buffer);
        }
    }
}
