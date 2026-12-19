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
        spawner.Register("signal_fire", () => Strike("signal_fire", new Color(1f, 0.9f, 0.55f), new Color(1f, 0.48f, 0.1f), new Color(0.7f, 0.12f, 0.05f), 1f));
        spawner.Register("grove_wrath", () => Strike("grove_wrath", new Color(0.85f, 1f, 0.6f), new Color(0.4f, 0.8f, 0.22f), new Color(0.2f, 0.36f, 0.1f), 0.7f));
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
    /// A strike over a circle of 10 m radius (the spawner scales it to the real one): the ground
    /// lights up and a shock wave runs to the rim (StrikeGround), soft flames stand over the whole
    /// disc, sparks fly from the rim and dark smoke hangs for a moment. <paramref name="rise"/>
    /// scales how fast the flames climb. The three colours are the only difference between the
    /// races' strikes until real effects exist.
    /// </summary>
    public static Node3D Strike(string name, Color hot, Color mid, Color cool, float rise)
    {
        const float radius = 10f;
        const float seconds = 1.6f;
        var root = new Node3D { Name = name };
        root.SetMeta("lifetime", seconds);
        var box = new Aabb(new Vector3(-16, -2, -16), new Vector3(32, 30, 32));
        // The ground carries the effect: fill, shock wave, rim and a glow that dies away.
        root.AddChild(new StrikeGround(radius, seconds, hot, mid, cool));

        GpuParticles3D Emitter(string id, int amount, double life, ParticleProcessMaterial process, float quad, string shader, float energy, float shape)
        {
            var p = new GpuParticles3D
            {
                Name = id, Amount = amount, Lifetime = life, OneShot = true, Explosiveness = 0.85f, Emitting = false, ProcessMaterial = process,
                DrawPass1 = new QuadMesh { Size = new Vector2(quad, quad), Material = ParticleMaterial(shader, energy, shape) },
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityAabb = box,
            };
            root.AddChild(p);
            return p;
        }

        // Soft, alpha-blended tongues over the whole disc: they keep their colour where many overlap.
        Emitter("Flames", 110, 0.95, new ParticleProcessMaterial
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Ring, EmissionRingAxis = Vector3.Up, EmissionRingRadius = radius * 0.95f,
            EmissionRingInnerRadius = 0f, EmissionRingHeight = 0.3f,
            Direction = Vector3.Up, Spread = 14f, InitialVelocityMin = 3f * rise, InitialVelocityMax = 8f * rise, Gravity = new Vector3(0, 2f, 0),
            ScaleMin = 0.7f, ScaleMax = 1.4f, ScaleCurve = Curve((0f, 0.5f), (0.3f, 1f), (1f, 0.35f)),
            ColorRamp = Ramp((0f, new Color(hot, 0.95f)), (0.35f, new Color(mid, 0.9f)), (0.75f, new Color(cool, 0.55f)), (1f, new Color(cool, 0f))),
        }, 2.6f, "res://shaders/vfx_soft.gdshader", 1f, 0f);

        // Sparks thrown up from the rim.
        Emitter("Rim", 90, 0.9, new ParticleProcessMaterial
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Ring, EmissionRingAxis = Vector3.Up, EmissionRingRadius = radius,
            EmissionRingInnerRadius = radius - 0.4f, EmissionRingHeight = 0.2f,
            Direction = Vector3.Up, Spread = 30f, InitialVelocityMin = 5f, InitialVelocityMax = 12f, Gravity = new Vector3(0, -18f, 0),
            ScaleMin = 0.7f, ScaleMax = 1.4f, ScaleCurve = Curve((0f, 1f), (1f, 0f)),
            ColorRamp = Ramp((0f, new Color(hot, 1f)), (0.5f, new Color(mid, 1f)), (1f, new Color(cool, 0f))),
        }, 0.3f, "res://shaders/vfx_add.gdshader", 1.1f, 1f);

        // Dark smoke that hangs for a moment after the fire.
        var smoke = new Color(cool.R * 0.25f, cool.G * 0.25f, cool.B * 0.25f);
        Emitter("Smoke", 40, 1.5, new ParticleProcessMaterial
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Ring, EmissionRingAxis = Vector3.Up, EmissionRingRadius = radius * 0.85f,
            EmissionRingInnerRadius = 0f, EmissionRingHeight = 0.3f,
            Direction = Vector3.Up, Spread = 20f, InitialVelocityMin = 1.5f, InitialVelocityMax = 4f, Gravity = new Vector3(0, 1f, 0),
            ScaleMin = 0.8f, ScaleMax = 1.5f, ScaleCurve = Curve((0f, 0.4f), (1f, 1.3f)),
            ColorRamp = Ramp((0f, new Color(smoke, 0f)), (0.3f, new Color(smoke, 0.45f)), (1f, new Color(smoke, 0f))),
        }, 3.2f, "res://shaders/vfx_soft.gdshader", 1f, 0f).Explosiveness = 0.6f;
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
