using Godot;
using LaneWars.Render;

namespace LaneWars.World;

/// <summary>
/// The battlefield as the player sees it, without any game logic: ground, dressing and the two
/// castles. Everything is derived from a <see cref="BattlefieldLayout"/>. Units and buildings are
/// not children of this node; the match view (later stage) owns them.
/// </summary>
public sealed partial class Battlefield : Node3D
{
    public BattlefieldLayout Layout { get; private set; } = BattlefieldLayout.Provisional();
    public Dressing Dressing { get; private set; } = null!;
    public Node3D[] Castles { get; } = new Node3D[2];
    public ShaderMaterial GroundMaterial { get; private set; } = null!;

    private readonly float[] _gridAlpha = new float[2];
    private readonly float[] _gridGoal = new float[2];

    public void Build(BattlefieldLayout layout)
    {
        Name = "Battlefield";
        Layout = layout;
        var looks = new[] { RaceTheme.For(layout.Races[0]), RaceTheme.For(layout.Races[1]) };

        BuildGround(looks);

        Dressing = new Dressing();
        AddChild(Dressing);
        Dressing.Build(layout, looks);

        for (var player = 0; player < 2; player++)
        {
            var race = layout.Races[player];
            var team = TeamColors.OfPlayer(player);
            var castle = ModelLibrary.Instantiate(ModelKind.Building, $"{race}_castle", team)
                         ?? Placeholders.Castle(race, team, layout.CastleFootprint);
            castle.Position = layout.CastleWorld(player);
            var half = layout.CastleFootprint / 2f;
            Dressing.SetGroundCleared(new Rect2(layout.Castles[player] - half, layout.CastleFootprint), true);
            AddChild(castle);
            Castles[player] = castle;
        }
    }

    private void BuildGround(RaceTheme[] looks)
    {
        GroundMaterial = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/ground.gdshader") };
        GroundMaterial.SetShaderParameter("noise_tex", BuildNoiseTexture());
        GroundMaterial.SetShaderParameter("lane_rect", RectParam(Layout.LanePath));
        GroundMaterial.SetShaderParameter("zone0_rect", RectParam(Layout.BuildZones[0]));
        GroundMaterial.SetShaderParameter("zone1_rect", RectParam(Layout.BuildZones[1]));
        GroundMaterial.SetShaderParameter("mid_x", Layout.MidX);
        GroundMaterial.SetShaderParameter("cell_size", Layout.CellSize);
        GroundMaterial.SetShaderParameter("grid_color", Palette.Gold);
        for (var i = 0; i < 2; i++)
        {
            GroundMaterial.SetShaderParameter($"grass_light_{i}", looks[i].GrassLight);
            GroundMaterial.SetShaderParameter($"grass_dark_{i}", looks[i].GrassDark);
            GroundMaterial.SetShaderParameter($"dirt_light_{i}", looks[i].DirtLight);
            GroundMaterial.SetShaderParameter($"dirt_dark_{i}", looks[i].DirtDark);
            GroundMaterial.SetShaderParameter($"yard_{i}", looks[i].Yard);
            GroundMaterial.SetShaderParameter($"accent_{i}", looks[i].Accent);
        }

        var size = new Vector2(Layout.Playable.Size.X + 900f, Layout.Playable.Size.Y + 900f);
        var ground = new MeshInstance3D
        {
            Name = "Ground",
            Mesh = new PlaneMesh { Size = size },
            MaterialOverride = GroundMaterial,
            Position = Layout.CentreWorld,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        AddChild(ground);
    }

    private static Vector4 RectParam(Rect2 r)
    {
        var c = r.GetCenter();
        return new Vector4(c.X, c.Y, r.Size.X / 2f, r.Size.Y / 2f);
    }

    /// <summary>
    /// Four tileable noise layers in one RGBA texture (R/G soft noise at two characters,
    /// B rounder blobs for brush-stroke shapes, A fine grain). Generated at start, about 0.2 s.
    /// </summary>
    private static ImageTexture BuildNoiseTexture()
    {
        const int size = 512;
        var layers = new[]
        {
            new FastNoiseLite { Seed = 11, NoiseType = FastNoiseLite.NoiseTypeEnum.SimplexSmooth, Frequency = 0.009f,
                FractalType = FastNoiseLite.FractalTypeEnum.Fbm, FractalOctaves = 3 },
            new FastNoiseLite { Seed = 23, NoiseType = FastNoiseLite.NoiseTypeEnum.Perlin, Frequency = 0.014f,
                FractalType = FastNoiseLite.FractalTypeEnum.Fbm, FractalOctaves = 4 },
            new FastNoiseLite { Seed = 37, NoiseType = FastNoiseLite.NoiseTypeEnum.SimplexSmooth, Frequency = 0.022f,
                FractalType = FastNoiseLite.FractalTypeEnum.Fbm, FractalOctaves = 2, FractalGain = 0.4f },
            new FastNoiseLite { Seed = 51, NoiseType = FastNoiseLite.NoiseTypeEnum.Simplex, Frequency = 0.06f,
                FractalType = FastNoiseLite.FractalTypeEnum.Fbm, FractalOctaves = 2 },
        };
        var data = new byte[size * size * 4];
        for (var c = 0; c < 4; c++)
        {
            using var img = layers[c].GetSeamlessImage(size, size, false, false, 0.2f, true);
            var src = img.GetData();
            var stride = src.Length / (size * size);
            for (var i = 0; i < size * size; i++) data[i * 4 + c] = src[i * stride];
        }
        var image = Image.CreateFromData(size, size, false, Image.Format.Rgba8, data);
        image.GenerateMipmaps();
        return ImageTexture.CreateFromImage(image);
    }

    // ------------------------------------------------------------------ placement mode visuals

    /// <summary>Shows or hides the build grid of a player's zone (fades over ~0.2 s).</summary>
    public void SetGridVisible(int player, bool visible, bool instant = false)
    {
        _gridGoal[player] = visible ? 1f : 0f;
        if (instant)
        {
            _gridAlpha[player] = _gridGoal[player];
            GroundMaterial.SetShaderParameter($"grid_alpha_{player}", _gridAlpha[player]);
        }
    }

    public bool IsGridVisible(int player) => _gridGoal[player] > 0.5f;

    /// <summary>Highlights a footprint rectangle on the ground (metres, X/Z). Pass null to clear.</summary>
    public void SetPlacementPreview(Rect2? rect, Color color)
    {
        if (rect is { } r)
        {
            GroundMaterial.SetShaderParameter("preview_rect", RectParam(r));
            GroundMaterial.SetShaderParameter("preview_color", color);
        }
        else
        {
            GroundMaterial.SetShaderParameter("preview_color", new Color(0, 0, 0, 0));
        }
    }

    public override void _Process(double delta)
    {
        for (var i = 0; i < 2; i++)
        {
            if (Mathf.IsEqualApprox(_gridAlpha[i], _gridGoal[i])) continue;
            _gridAlpha[i] = Mathf.MoveToward(_gridAlpha[i], _gridGoal[i], (float)delta * 5f);
            GroundMaterial.SetShaderParameter($"grid_alpha_{i}", _gridAlpha[i]);
        }
    }
}
