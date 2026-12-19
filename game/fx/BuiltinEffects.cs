using Godot;

namespace LaneWars.Fx;

/// <summary>
/// Example effects made in code, so the effect pipeline works before the VFX pass:
/// "hit_spark" (additive sparks) and the fallback puff. They also show the pattern a VFX
/// specialist follows to add a code-made effect: a static factory that returns a Node3D with
/// one-shot particles, registered in <see cref="RegisterAll"/>. Scene-made effects need no
/// registration: drop game/vfx/&lt;id&gt;.tscn (see vfx/dust_puff.tscn).
/// </summary>
public static class BuiltinEffects
{
    public static void RegisterAll(EffectSpawner spawner)
    {
        spawner.Register("hit_spark", HitSpark);
        // Stand-ins for the two Last Resort strikes until the effect scenes vfx/signal_fire.tscn and vfx/grove_wrath.tscn exist.
        spawner.Register("signal_fire", () => Strike("signal_fire", new Color(1f, 0.93f, 0.7f), new Color(1f, 0.5f, 0.12f), new Color(0.75f, 0.12f, 0.05f), -1f));
        spawner.Register("grove_wrath", () => Strike("grove_wrath", new Color(0.9f, 1f, 0.7f), new Color(0.45f, 0.85f, 0.25f), new Color(0.35f, 0.22f, 0.08f), 1f));
    }

    private static ShaderMaterial ParticleMaterial(string shaderPath, float energy = 1f, float shape = 0f)
    {
        var mat = new ShaderMaterial { Shader = GD.Load<Shader>(shaderPath) };
        mat.SetShaderParameter("energy", energy);
        mat.SetShaderParameter("shape", shape);
        return mat;
    }

    private static CurveTexture Curve(params (float X, float Y)[] points)
    {
        var curve = new Curve();
        foreach (var (x, y) in points) curve.AddPoint(new Vector2(x, y));
        return new CurveTexture { Curve = curve, Width = 32 };
    }

    private static GradientTexture1D Ramp(params (float Offset, Color Color)[] stops)
    {
        var gradient = new Gradient();
        var offsets = new float[stops.Length];
        var colors = new Color[stops.Length];
        for (var i = 0; i < stops.Length; i++) { offsets[i] = stops[i].Offset; colors[i] = stops[i].Color; }
        gradient.Offsets = offsets;
        gradient.Colors = colors;
        return new GradientTexture1D { Gradient = gradient, Width = 32 };
    }

    public static Node3D HitSpark()
    {
        var root = new Node3D { Name = "hit_spark" };
        var process = new ParticleProcessMaterial
        {
            Direction = new Vector3(0, 1, 0),
            Spread = 70f,
            InitialVelocityMin = 2.5f,
            InitialVelocityMax = 6.0f,
            Gravity = new Vector3(0, -16f, 0),
            ScaleMin = 0.6f,
            ScaleMax = 1.3f,
            ScaleCurve = Curve((0f, 1f), (1f, 0f)),
            ColorRamp = Ramp((0f, new Color(1f, 0.97f, 0.8f, 1f)), (0.5f, new Color(1f, 0.72f, 0.3f, 1f)), (1f, new Color(1f, 0.4f, 0.1f, 0f))),
        };
        var sparks = new GpuParticles3D
        {
            Name = "Sparks",
            Amount = 10,
            Lifetime = 0.32,
            OneShot = true,
            Explosiveness = 1.0f,
            Emitting = false,
            ProcessMaterial = process,
            DrawPass1 = new QuadMesh { Size = new Vector2(0.16f, 0.16f), Material = ParticleMaterial("res://shaders/vfx_add.gdshader", 3.0f, 1f) },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            VisibilityAabb = new Aabb(new Vector3(-3, -1, -3), new Vector3(6, 5, 6)),
        };
        root.AddChild(sparks);

        var flashProcess = new ParticleProcessMaterial
        {
            Gravity = Vector3.Zero,
            ScaleMin = 1f,
            ScaleMax = 1f,
            ScaleCurve = Curve((0f, 0.4f), (0.3f, 1f), (1f, 0.6f)),
            ColorRamp = Ramp((0f, new Color(1f, 0.95f, 0.8f, 0.9f)), (1f, new Color(1f, 0.8f, 0.5f, 0f))),
        };
        var flash = new GpuParticles3D
        {
            Name = "Flash",
            Amount = 1,
            Lifetime = 0.14,
            OneShot = true,
            Explosiveness = 1.0f,
            Emitting = false,
            ProcessMaterial = flashProcess,
            DrawPass1 = new QuadMesh { Size = new Vector2(0.9f, 0.9f), Material = ParticleMaterial("res://shaders/vfx_add.gdshader", 2.0f, 0f) },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            VisibilityAabb = new Aabb(new Vector3(-2, -2, -2), new Vector3(4, 4, 4)),
        };
        root.AddChild(flash);
        return root;
    }

    /// <summary>
    /// A strike over a circle of 10 m radius: a ring of sparks at the rim, embers, and columns
    /// over the whole disc that fall from above (<paramref name="rise"/> below 0) or shoot up
    /// from the ground (above 0).
    /// </summary>
    public static Node3D Strike(string name, Color hot, Color mid, Color cool, float rise)
    {
        const float radius = 10f;
        var root = new Node3D { Name = name };
        root.SetMeta("lifetime", 1.4f);
        var box = new Aabb(new Vector3(-16, -2, -16), new Vector3(32, 30, 32));

        GpuParticles3D Emitter(string id, int amount, double life, ParticleProcessMaterial process, float quad, float energy, float shape)
        {
            var p = new GpuParticles3D
            {
                Name = id, Amount = amount, Lifetime = life, OneShot = true, Explosiveness = 0.9f, Emitting = false, ProcessMaterial = process,
                DrawPass1 = new QuadMesh { Size = new Vector2(quad, quad), Material = ParticleMaterial("res://shaders/vfx_add.gdshader", energy, shape) },
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityAabb = box,
            };
            root.AddChild(p);
            return p;
        }

        Emitter("Rim", 120, 0.8, new ParticleProcessMaterial
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Ring, EmissionRingAxis = Vector3.Up, EmissionRingRadius = radius,
            EmissionRingInnerRadius = radius - 0.4f, EmissionRingHeight = 0.2f,
            Direction = Vector3.Up, Spread = 35f, InitialVelocityMin = 5f, InitialVelocityMax = 13f, Gravity = new Vector3(0, -20f, 0),
            ScaleMin = 0.7f, ScaleMax = 1.5f, ScaleCurve = Curve((0f, 1f), (1f, 0f)),
            ColorRamp = Ramp((0f, new Color(hot, 1f)), (0.5f, new Color(mid, 1f)), (1f, new Color(cool, 0f))),
        }, 0.34f, 1.5f, 1f);

        var falling = rise < 0f;
        var columns = Emitter("Columns", 70, 0.75, new ParticleProcessMaterial
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Ring, EmissionRingAxis = Vector3.Up, EmissionRingRadius = radius * 0.93f,
            EmissionRingInnerRadius = 0f, EmissionRingHeight = 0.2f,
            Direction = falling ? Vector3.Down : Vector3.Up, Spread = 6f, InitialVelocityMin = falling ? 20f : 9f, InitialVelocityMax = falling ? 26f : 16f,
            Gravity = new Vector3(0, falling ? -6f : -22f, 0),
            ScaleMin = 0.8f, ScaleMax = 1.6f, ScaleCurve = Curve((0f, 0.6f), (0.5f, 1f), (1f, 0.2f)),
            ColorRamp = Ramp((0f, new Color(hot, 1f)), (0.45f, new Color(mid, 1f)), (1f, new Color(cool, 0f))),
        }, 1.5f, 0.9f, 0f);
        columns.Explosiveness = 0.55f;
        if (falling) columns.Position = new Vector3(0f, 15f, 0f);

        Emitter("Embers", 90, 1.3, new ParticleProcessMaterial
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Ring, EmissionRingAxis = Vector3.Up, EmissionRingRadius = radius * 0.9f,
            EmissionRingInnerRadius = 0f, EmissionRingHeight = 0.3f,
            Direction = Vector3.Up, Spread = 60f, InitialVelocityMin = 2f, InitialVelocityMax = 8f, Gravity = new Vector3(0, -7f, 0),
            ScaleMin = 0.5f, ScaleMax = 1.1f, ScaleCurve = Curve((0f, 1f), (1f, 0f)),
            ColorRamp = Ramp((0f, new Color(mid, 1f)), (1f, new Color(cool, 0f))),
        }, 0.26f, 1.3f, 1f).Explosiveness = 0.7f;
        return root;
    }

    /// <summary>Plain grey puff used when an effect id cannot be found.</summary>
    public static Node3D FallbackPuff()
    {
        var root = new Node3D { Name = "fallback_puff" };
        var process = new ParticleProcessMaterial
        {
            Direction = new Vector3(0, 1, 0),
            Spread = 60f,
            InitialVelocityMin = 0.5f,
            InitialVelocityMax = 1.4f,
            Gravity = new Vector3(0, 0.5f, 0),
            ScaleMin = 0.7f,
            ScaleMax = 1.2f,
            ScaleCurve = Curve((0f, 0.5f), (1f, 1.3f)),
            ColorRamp = Ramp((0f, new Color(0.9f, 0.9f, 0.9f, 0.7f)), (1f, new Color(0.9f, 0.9f, 0.9f, 0f))),
        };
        root.AddChild(new GpuParticles3D
        {
            Name = "Puff",
            Amount = 6,
            Lifetime = 0.6,
            OneShot = true,
            Explosiveness = 0.9f,
            Emitting = false,
            ProcessMaterial = process,
            DrawPass1 = new QuadMesh { Size = new Vector2(0.5f, 0.5f), Material = ParticleMaterial("res://shaders/vfx_soft.gdshader") },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
        return root;
    }
}
