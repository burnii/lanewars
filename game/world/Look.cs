using Godot;
using LaneWars.App;

namespace LaneWars.World;

/// <summary>
/// Lighting and post-processing of the battlefield: a warm sun with soft shadows, cool ambient
/// fill, SSAO, a mild depth fog and tonemapping. Built in code; tuned for flat-palette low-poly
/// models seen from above at 20–120 m.
///
/// The strategy camera calls <see cref="FitToCamera"/> whenever it moves so that the shadow
/// range and the fog follow the zoom: the single orthogonal shadow map then always covers
/// exactly the visible ground, which keeps shadow edges sharp at every zoom level.
/// </summary>
public sealed partial class Look : Node3D
{
    public DirectionalLight3D Sun { get; private set; } = null!;
    public WorldEnvironment WorldEnv { get; private set; } = null!;
    public Godot.Environment Env { get; private set; } = null!;

    /// <summary>Direction the sunlight travels (world space, normalised).</summary>
    public Vector3 SunDirection => -Sun.GlobalBasis.Z;

    public override void _Ready()
    {
        Name = "Look";
        BuildEnvironment();
        BuildSun();
    }

    private void BuildEnvironment()
    {
        var skyMat = new ProceduralSkyMaterial
        {
            SkyTopColor = new Color("4f7fc4"),
            SkyHorizonColor = new Color("c9dcec"),
            GroundHorizonColor = new Color("c9dcec"),
            GroundBottomColor = new Color("7f9bb0"),
            SkyCurve = 0.12f,
            SunAngleMax = 20f,
            SunCurve = 0.1f,
        };
        Env = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Sky,
            Sky = new Sky { SkyMaterial = skyMat, RadianceSize = Sky.RadianceSizeEnum.Size128 },

            // Flat, cool ambient fill: shadows go blue-violet instead of black, which keeps
            // palette colours readable and gives the warm/cool contrast of the style.
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new Color(0.70f, 0.75f, 0.90f),
            AmbientLightEnergy = 0.62f,
            ReflectedLightSource = Godot.Environment.ReflectionSource.Sky,

            TonemapMode = Godot.Environment.ToneMapper.Filmic,
            TonemapExposure = 1.0f,
            TonemapWhite = 1.6f,

            SsaoEnabled = true,
            SsaoRadius = 1.4f,
            SsaoIntensity = 2.2f,
            SsaoPower = 1.6f,
            SsaoDetail = 0.5f,
            SsaoHorizon = 0.06f,
            SsaoSharpness = 0.98f,
            SsaoLightAffect = 0.30f,

            FogEnabled = true,
            FogMode = Godot.Environment.FogModeEnum.Depth,
            FogLightColor = new Color("b9cfe0"),
            FogLightEnergy = 1.0f,
            FogSunScatter = 0.0f,
            FogDensity = 0.55f,
            FogSkyAffect = 0.0f,
            FogAerialPerspective = 0.0f,
            FogDepthCurve = 1.6f,
            FogDepthBegin = 60f,
            FogDepthEnd = 260f,

            GlowEnabled = true,
            GlowIntensity = 0.5f,
            GlowStrength = 0.9f,
            GlowBloom = 0.0f,
            GlowHdrThreshold = 1.15f,
            GlowHdrScale = 1.5f,
            GlowBlendMode = Godot.Environment.GlowBlendModeEnum.Screen,

            AdjustmentEnabled = true,
            AdjustmentBrightness = 1.0f,
            AdjustmentContrast = 1.05f,
            AdjustmentSaturation = 1.08f,
        };
        WorldEnv = new WorldEnvironment { Name = "WorldEnvironment", Environment = Env };
        AddChild(WorldEnv);
    }

    private void BuildSun()
    {
        Sun = new DirectionalLight3D
        {
            Name = "Sun",
            LightColor = new Color(1.0f, 0.93f, 0.80f),
            LightEnergy = 1.45f,
            LightAngularDistance = 0.0f,
            ShadowEnabled = true,
            DirectionalShadowMode = DirectionalLight3D.ShadowMode.Orthogonal,
            DirectionalShadowMaxDistance = 120f,
            DirectionalShadowFadeStart = 0.95f,
            DirectionalShadowPancakeSize = 30f,
            ShadowBias = 0.035f,
            ShadowNormalBias = 1.2f,
            ShadowBlur = 1.3f,
            ShadowOpacity = 1.0f,
            LightSpecular = 0.5f,
        };
        AddChild(Sun);
        // From the upper left and behind the camera's left shoulder: shadows fall to the lower
        // right of every object, towards the viewer, which shows shape best from above.
        Sun.RotationDegrees = new Vector3(-50f, -128f, 0f);
    }

    /// <summary>
    /// Called by the camera rig. <paramref name="farGround"/> is the distance from the camera to
    /// the farthest ground it can see, <paramref name="focusDistance"/> the distance to the point
    /// it looks at.
    /// </summary>
    public void FitToCamera(float focusDistance, float farGround)
    {
        Sun.DirectionalShadowMaxDistance = Mathf.Clamp(farGround + 6f, 30f, 400f);
        // Depth cue: clear around the focus, soft haze towards the top of the screen.
        Env.FogDepthBegin = focusDistance * 1.05f;
        Env.FogDepthEnd = Mathf.Max(focusDistance * 3.4f, focusDistance + 120f);
    }

    public void ApplyQuality(QualityPreset preset)
    {
        Env.SsaoEnabled = preset.Ssao;
        Env.GlowEnabled = preset.Glow;
        Sun.ShadowBlur = preset.SoftShadows ? 1.3f : 0.8f;
    }

    /// <summary>
    /// Screen-space silhouette outline (shaders/outline_post.gdshader). Off by default; kept as
    /// an option. The quad is created on first use.
    /// </summary>
    public void SetOutline(bool on, float thicknessPixels = 1.25f)
    {
        if (_outline == null)
        {
            if (!on) return;
            var material = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/outline_post.gdshader"), RenderPriority = -100 };
            _outline = new MeshInstance3D
            {
                Name = "OutlinePass",
                Mesh = new QuadMesh { Size = new Vector2(2, 2), FlipFaces = true },
                MaterialOverride = material,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                // The vertex shader places it on the screen; this only stops it from being culled.
                CustomAabb = new Aabb(new Vector3(-10000, -10000, -10000), new Vector3(20000, 20000, 20000)),
            };
            AddChild(_outline);
        }
        _outline.Visible = on;
        ((ShaderMaterial)_outline.MaterialOverride).SetShaderParameter("thickness", thicknessPixels);
    }

    public bool OutlineEnabled => _outline is { Visible: true };
    private MeshInstance3D? _outline;

    public void SetTonemapper(string name)
    {
        Env.TonemapMode = name.ToLowerInvariant() switch
        {
            "linear" => Godot.Environment.ToneMapper.Linear,
            "aces" => Godot.Environment.ToneMapper.Aces,
            "agx" => Godot.Environment.ToneMapper.Agx,
            "reinhard" => Godot.Environment.ToneMapper.Reinhardt,
            _ => Godot.Environment.ToneMapper.Filmic,
        };
    }
}
