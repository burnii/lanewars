using System;
using Godot;

namespace LaneWars.Game;

/// <summary>
/// All health and progress bars of the match in one draw call (see shaders/world_bar.gdshader).
/// Filled anew every frame: <see cref="Begin"/>, any number of <see cref="Add"/>, <see cref="End"/>.
/// </summary>
public sealed partial class WorldBars : MultiMeshInstance3D
{
    private const int Stride = 20; // transform 12 + colour 4 + custom 4
    private float[] _buffer = new float[256 * Stride];
    private int _count;
    private int _capacity = 256;
    private MultiMesh _multi = null!;

    public int Count => _count;

    public override void _Ready()
    {
        Name = "WorldBars";
        var material = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/world_bar.gdshader"), RenderPriority = 20 };
        _multi = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            UseCustomData = true,
            Mesh = new QuadMesh { Size = Vector2.One, Material = material },
            InstanceCount = _capacity,
            VisibleInstanceCount = 0,
        };
        Multimesh = _multi;
        CastShadow = ShadowCastingSetting.Off;
        // Bars are anywhere on the field; never cull the batch.
        CustomAabb = new Aabb(new Vector3(-400, -10, -300), new Vector3(1000, 80, 600));
    }

    public void Begin() => _count = 0;

    /// <param name="position">Centre of the bar in world space.</param>
    /// <param name="fraction">Filled part, 0..1.</param>
    /// <param name="drain">Part right of the fill that was just lost, 0..1.</param>
    public void Add(Vector3 position, float width, float height, float fraction, Color fill, float drain = 0f)
    {
        if (_count == _capacity)
        {
            _capacity *= 2;
            Array.Resize(ref _buffer, _capacity * Stride);
            _multi.InstanceCount = _capacity;
        }
        var o = _count++ * Stride;
        var b = _buffer;
        b[o + 0] = width; b[o + 1] = 0f; b[o + 2] = 0f; b[o + 3] = position.X;
        b[o + 4] = 0f; b[o + 5] = height; b[o + 6] = 0f; b[o + 7] = position.Y;
        b[o + 8] = 0f; b[o + 9] = 0f; b[o + 10] = 1f; b[o + 11] = position.Z;
        b[o + 12] = fill.R; b[o + 13] = fill.G; b[o + 14] = fill.B; b[o + 15] = 1f;
        b[o + 16] = Mathf.Clamp(fraction, 0f, 1f); b[o + 17] = Mathf.Clamp(drain, 0f, 1f); b[o + 18] = 0f; b[o + 19] = 0f;
    }

    public void End()
    {
        _multi.VisibleInstanceCount = _count;
        if (_count > 0) RenderingServer.MultimeshSetBuffer(_multi.GetRid(), _buffer);
    }
}
