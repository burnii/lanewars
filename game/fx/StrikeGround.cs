using Godot;

namespace LaneWars.Fx;

/// <summary>A part of an effect that has to start again when the pooled effect is used again.</summary>
public interface IEffectPart
{
    void Restart();
}

/// <summary>
/// The flat ground part of a strike effect (shaders/vfx_strike.gdshader): runs the shader's
/// "age" from 0 to 1 over its life, each time the effect is spawned.
/// </summary>
public sealed partial class StrikeGround : MeshInstance3D, IEffectPart
{
    private readonly ShaderMaterial _material;
    private readonly float _seconds;
    private float _age;

    public StrikeGround() : this(10f, 1.4f, Colors.White, Colors.Orange, Colors.Red) { }

    public StrikeGround(float radius, float seconds, Color hot, Color mid, Color cool)
    {
        Name = "Ground";
        _seconds = Mathf.Max(seconds, 0.1f);
        const float circle = 0.95f;
        _material = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/vfx_strike.gdshader") };
        _material.SetShaderParameter("hot", hot);
        _material.SetShaderParameter("mid", mid);
        _material.SetShaderParameter("cool", cool);
        _material.SetShaderParameter("circle", circle);
        var side = radius * 2f / circle;
        Mesh = new PlaneMesh { Size = new Vector2(side, side), Material = _material };
        Position = new Vector3(0f, 0.14f, 0f);
        CastShadow = ShadowCastingSetting.Off;
    }

    public void Restart()
    {
        _age = 0f;
        _material.SetShaderParameter("age", 0f);
    }

    public override void _Process(double delta)
    {
        if (_age >= 1f || !IsVisibleInTree()) return;
        _age = Mathf.Min(1f, _age + (float)delta / _seconds);
        _material.SetShaderParameter("age", _age);
    }
}
