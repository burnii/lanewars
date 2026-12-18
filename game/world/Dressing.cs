using System;
using System.Collections.Generic;
using Godot;

namespace LaneWars.World;

/// <summary>
/// Provisional environment dressing, made in code: trees, bushes, rocks, grass tufts, flowers
/// and a few race-flavoured props around the playable strip. It exists so the battlefield reads
/// as a place before the art lead's env/*.glb props arrive, and it is the scatter system those
/// props will plug into: every prop kind is a list of meshes, scattered into MultiMeshes.
///
/// Rules the scatter follows:
///  - nothing solid on the lane or in the build zones;
///  - on the camera side (+Z) tall things keep their distance so they never cover the lane;
///  - each half of the field uses the look of its race (<see cref="SideLook"/>).
/// Placement is deterministic (fixed seed), so screenshots are comparable between runs.
/// </summary>
public sealed partial class Dressing : Node3D
{
    private const int Seed = 20261218;

    private BattlefieldLayout _layout = null!;
    private SideLook[] _looks = null!;
    private ShaderMaterial _solid = null!;
    private ShaderMaterial _foliage = null!;
    private ShaderMaterial _grass = null!;
    private ShaderMaterial _crop = null!;
    private FastNoiseLite _clearings = null!;
    private readonly List<MultiMesh> _multiMeshes = new();
    private readonly List<int> _fullCounts = new();

    public void Build(BattlefieldLayout layout, SideLook[] looks)
    {
        Name = "Dressing";
        _layout = layout;
        _looks = looks;

        var shader = GD.Load<Shader>("res://shaders/prop.gdshader");
        _solid = new ShaderMaterial { Shader = shader };
        _foliage = new ShaderMaterial { Shader = shader };
        _foliage.SetShaderParameter("sway_amount", 0.012f);
        _foliage.SetShaderParameter("roughness", 1.0f);
        _foliage.SetShaderParameter("specular", 0.1f);
        _grass = new ShaderMaterial { Shader = shader };
        _grass.SetShaderParameter("sway_amount", 0.10f);
        _grass.SetShaderParameter("sway_speed", 1.8f);
        _grass.SetShaderParameter("roughness", 1.0f);
        _grass.SetShaderParameter("specular", 0.0f);
        _grass.SetShaderParameter("normal_up", 0.85f);
        _crop = new ShaderMaterial { Shader = shader };
        _crop.SetShaderParameter("sway_amount", 0.04f);
        _crop.SetShaderParameter("roughness", 1.0f);
        _crop.SetShaderParameter("specular", 0.0f);

        _clearings = new FastNoiseLite { Seed = Seed, NoiseType = FastNoiseLite.NoiseTypeEnum.Simplex, Frequency = 0.022f };

        for (var side = 0; side < 2; side++)
        {
            var rng = new Random(Seed + side * 7919);
            BuildTrees(side, rng);
            BuildBushesAndRocks(side, rng);
            BuildGroundCover(side, rng);
            if (_looks[side].Cultivated) BuildFarmland(side, rng);
            else BuildWildGrove(side, rng);
        }
        BuildLaneMarkers(new Random(Seed + 3));
    }

    /// <summary>Scales the number of drawn instances (quality presets).</summary>
    public void SetDensity(float density)
    {
        for (var i = 0; i < _multiMeshes.Count; i++)
            _multiMeshes[i].VisibleInstanceCount = Mathf.Clamp(Mathf.RoundToInt(_fullCounts[i] * density), 0, _fullCounts[i]);
    }

    // ------------------------------------------------------------------ regions

    /// <summary>Distance in metres from the playable area (lane and zones); negative inside.</summary>
    private float DistToPlayable(Vector2 p)
    {
        static float Sd(Vector2 q, Rect2 r)
        {
            var d = (q - r.GetCenter()).Abs() - r.Size / 2f;
            return new Vector2(Mathf.Max(d.X, 0), Mathf.Max(d.Y, 0)).Length() + Mathf.Min(Mathf.Max(d.X, d.Y), 0f);
        }
        return Mathf.Min(Sd(p, _layout.Lane), Mathf.Min(Sd(p, _layout.BuildZones[0]), Sd(p, _layout.BuildZones[1])));
    }

    /// <summary>True if the point is between the camera and the playable strip (the +Z side).</summary>
    private bool CameraSide(Vector2 p) => p.Y > _layout.Playable.End.Y;

    private bool OnSide(int side, Vector2 p, Random rng)
    {
        // A soft seam: props of both halves mix over ~16 m around the middle.
        var t = Mathf.SmoothStep(-8f, 8f, p.X - _layout.MidX);
        return (rng.NextDouble() < t ? 1 : 0) == side;
    }

    private Rect2 ScatterArea => _layout.Playable.Grow(0f).GrowIndividual(75f, 85f, 75f, 50f);

    // ------------------------------------------------------------------ scatter core

    private sealed class Placement
    {
        public Vector2 Pos;
        public float Yaw, Scale;
        public Color Tint = Colors.White;
        public int Variant;
    }

    /// <summary>
    /// Rejection sampling with a minimum spacing. <paramref name="chance"/> returns the
    /// probability (0..1) that a candidate position is kept.
    /// </summary>
    private List<Placement> Sample(Random rng, Rect2 area, int attempts, float spacing, Func<Vector2, float> chance)
    {
        var result = new List<Placement>();
        var grid = new Dictionary<(int, int), List<Vector2>>();
        var cell = Mathf.Max(spacing, 0.5f);
        for (var i = 0; i < attempts; i++)
        {
            var p = new Vector2(area.Position.X + (float)rng.NextDouble() * area.Size.X,
                area.Position.Y + (float)rng.NextDouble() * area.Size.Y);
            var c = chance(p);
            if (c <= 0f || rng.NextDouble() > c) continue;
            var key = (Mathf.FloorToInt(p.X / cell), Mathf.FloorToInt(p.Y / cell));
            var ok = true;
            if (spacing > 0f)
            {
                for (var dx = -1; dx <= 1 && ok; dx++)
                for (var dy = -1; dy <= 1 && ok; dy++)
                    if (grid.TryGetValue((key.Item1 + dx, key.Item2 + dy), out var list))
                        foreach (var q in list)
                            if (q.DistanceSquaredTo(p) < spacing * spacing) { ok = false; break; }
            }
            if (!ok) continue;
            if (!grid.TryGetValue(key, out var bucket)) grid[key] = bucket = new List<Vector2>();
            bucket.Add(p);
            result.Add(new Placement { Pos = p });
        }
        return result;
    }

    private void Emit(string name, Mesh[] variants, List<Placement> placements, Material material, bool shadows)
    {
        for (var v = 0; v < variants.Length; v++)
        {
            var mine = placements.FindAll(pl => pl.Variant == v);
            if (mine.Count == 0) continue;
            var mm = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                UseColors = true,
                Mesh = variants[v],
                InstanceCount = mine.Count,
            };
            for (var i = 0; i < mine.Count; i++)
            {
                var pl = mine[i];
                var basis = new Basis(Vector3.Up, pl.Yaw).Scaled(Vector3.One * pl.Scale);
                mm.SetInstanceTransform(i, new Transform3D(basis, new Vector3(pl.Pos.X, 0f, pl.Pos.Y)));
                mm.SetInstanceColor(i, pl.Tint);
            }
            var node = new MultiMeshInstance3D
            {
                Name = $"{name}_{v}",
                Multimesh = mm,
                MaterialOverride = material,
                CastShadow = shadows ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off,
            };
            AddChild(node);
            _multiMeshes.Add(mm);
            _fullCounts.Add(mine.Count);
        }
    }

    private static void Randomise(List<Placement> list, Random rng, int variants, float scaleMin, float scaleMax, float tintSpread)
    {
        foreach (var pl in list)
        {
            pl.Variant = rng.Next(variants);
            pl.Yaw = (float)rng.NextDouble() * Mathf.Tau;
            pl.Scale = Mathf.Lerp(scaleMin, scaleMax, (float)rng.NextDouble());
            var b = 1f - tintSpread + (float)rng.NextDouble() * tintSpread * 2f;
            var warm = ((float)rng.NextDouble() - 0.5f) * tintSpread;
            pl.Tint = new Color(Mathf.Clamp(b + warm, 0f, 1f), Mathf.Clamp(b, 0f, 1f), Mathf.Clamp(b - warm, 0f, 1f));
        }
    }

    private static Color Pick(Color[] colors, Random rng) => colors[rng.Next(colors.Length)];

    // ------------------------------------------------------------------ trees

    private void BuildTrees(int side, Random rng)
    {
        var look = _looks[side];
        var meshes = new List<Mesh>();
        var conifers = Mathf.RoundToInt(look.ConiferShare * 6f);
        for (var i = 0; i < 6; i++)
            meshes.Add(i < conifers ? Conifer(rng, look) : look.Cultivated ? Broadleaf(rng, look) : ChoirTree(rng, look));

        var placements = Sample(rng, ScatterArea, 9000, 3.4f, p =>
        {
            if (!OnSide(side, p, rng)) return 0f;
            var d = DistToPlayable(p);
            var min = CameraSide(p) ? 15f : 5.5f;
            if (d < min) return 0f;
            var clearing = Mathf.SmoothStep(-0.35f, 0.25f, _clearings.GetNoise2D(p.X, p.Y));
            var edge = Mathf.SmoothStep(min, min + 16f, d);
            return (0.10f + 0.85f * edge) * Mathf.Lerp(0.25f, 1f, clearing);
        });
        Randomise(placements, rng, meshes.Count, 0.8f * look.TreeScale, 1.3f * look.TreeScale, 0.10f);
        foreach (var pl in placements)
        {
            // Smaller trees right at the forest edge on the camera side.
            if (CameraSide(pl.Pos) && DistToPlayable(pl.Pos) < 24f) pl.Scale *= 0.75f;
        }
        Emit($"Trees{side}", meshes.ToArray(), placements, _foliage, shadows: true);
    }

    private static Mesh Conifer(Random rng, SideLook look)
    {
        var mb = new MeshBuilder();
        var height = 6.5f + (float)rng.NextDouble() * 2.5f;
        mb.Prism(5, 0f, 0.26f, height * 0.3f, 0.16f, look.Trunk, capTop: false);
        var tiers = 4;
        var baseCol = Pick(look.Foliage, rng).Darkened(0.12f);
        for (var i = 0; i < tiers; i++)
        {
            var t = i / (float)(tiers - 1);
            var y0 = Mathf.Lerp(height * 0.16f, height * 0.68f, t);
            var y1 = y0 + height * Mathf.Lerp(0.36f, 0.32f, t);
            var r = Mathf.Lerp(1.75f, 0.75f, t);
            mb.Xf = new Transform3D(new Basis(Vector3.Up, (float)rng.NextDouble() * Mathf.Tau), Vector3.Zero);
            var col = baseCol.Lerp(look.FoliageHighlight, t * 0.35f);
            mb.Prism(7, y0, r, y1, 0f, col, capBottom: true);
        }
        return mb.Build();
    }

    private static Mesh Broadleaf(Random rng, SideLook look)
    {
        var mb = new MeshBuilder();
        var trunkH = 2.0f + (float)rng.NextDouble() * 0.8f;
        mb.Prism(6, 0f, 0.32f, trunkH + 0.6f, 0.18f, look.Trunk, capTop: false);
        var col = Pick(look.Foliage, rng);
        var top = col.Lerp(look.FoliageHighlight, 0.55f);
        var blobs = 3 + rng.Next(2);
        for (var i = 0; i < blobs; i++)
        {
            var a = Mathf.Tau * i / blobs + (float)rng.NextDouble();
            var off = i == 0 ? Vector3.Zero : new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a)) * (0.9f + (float)rng.NextDouble() * 0.5f);
            var r = i == 0 ? 1.9f : 1.2f + (float)rng.NextDouble() * 0.4f;
            var c = new Vector3(off.X, trunkH + (i == 0 ? 1.7f : 0.9f + (float)rng.NextDouble() * 0.8f), off.Z);
            mb.Blob(c, new Vector3(r, r * 0.82f, r), col, rng, 0.13f, 1, shade: 0.30f, topColor: top);
        }
        return mb.Build();
    }

    /// <summary>Verdant tree: tall leaning trunk, layered teal canopy, a few pale blossoms.</summary>
    private static Mesh ChoirTree(Random rng, SideLook look)
    {
        var mb = new MeshBuilder();
        var h = 3.4f + (float)rng.NextDouble() * 1.4f;
        var lean = new Vector3(((float)rng.NextDouble() - 0.5f) * 1.2f, 0, ((float)rng.NextDouble() - 0.5f) * 1.2f);
        mb.Prism(6, 0f, 0.46f, h * 0.5f, 0.30f, look.Trunk, capTop: false);
        mb.Xf = new Transform3D(Basis.Identity, lean * 0.15f);
        mb.Prism(6, h * 0.5f, 0.30f, h + 0.5f, 0.16f, look.Trunk.Lightened(0.05f), capTop: false);
        mb.Xf = Transform3D.Identity;
        var col = Pick(look.Foliage, rng);
        var top = col.Lerp(look.FoliageHighlight, 0.5f);
        var layers = 3;
        for (var i = 0; i < layers; i++)
        {
            var t = i / (float)(layers - 1);
            var r = Mathf.Lerp(2.5f, 1.3f, t);
            var c = lean * (0.3f + 0.5f * t) + new Vector3(0, h + 0.6f + i * 1.15f, 0);
            mb.Blob(c, new Vector3(r, r * 0.5f, r), col, rng, 0.14f, 1, shade: 0.35f, topColor: top);
        }
        for (var i = 0; i < 5; i++)
        {
            var a = (float)rng.NextDouble() * Mathf.Tau;
            var c = lean * 0.5f + new Vector3(Mathf.Sin(a) * 1.8f, h + 0.9f + (float)rng.NextDouble() * 2.0f, Mathf.Cos(a) * 1.8f);
            mb.Blob(c, Vector3.One * 0.32f, Pick(look.Flowers, rng), rng, 0.1f, 0);
        }
        return mb.Build();
    }

    // ------------------------------------------------------------------ bushes, rocks

    private void BuildBushesAndRocks(int side, Random rng)
    {
        var look = _looks[side];
        var bushes = new Mesh[4];
        for (var i = 0; i < bushes.Length; i++)
        {
            var mb = new MeshBuilder();
            var col = Pick(look.Foliage, rng).Lightened(0.06f);
            var n = 2 + rng.Next(2);
            for (var j = 0; j < n; j++)
            {
                var r = 0.55f + (float)rng.NextDouble() * 0.35f;
                var c = new Vector3(((float)rng.NextDouble() - 0.5f) * 1.0f, r * 0.55f, ((float)rng.NextDouble() - 0.5f) * 1.0f);
                mb.Blob(c, new Vector3(r, r * 0.75f, r), col, rng, 0.16f, 1, shade: 0.3f, topColor: col.Lerp(look.FoliageHighlight, 0.5f));
            }
            if (!look.Cultivated)
                for (var j = 0; j < 3; j++)
                {
                    var a = (float)rng.NextDouble() * Mathf.Tau;
                    mb.Blob(new Vector3(Mathf.Sin(a) * 0.5f, 0.75f + (float)rng.NextDouble() * 0.2f, Mathf.Cos(a) * 0.5f),
                        Vector3.One * 0.13f, Pick(look.Flowers, rng), rng, 0.1f, 0);
                }
            bushes[i] = mb.Build();
        }
        var bushPlacements = Sample(rng, ScatterArea, 2600, 2.2f, p =>
        {
            if (!OnSide(side, p, rng)) return 0f;
            var d = DistToPlayable(p);
            if (d < 1.6f) return 0f;
            return d < 14f ? 0.30f : 0.6f;
        });
        Randomise(bushPlacements, rng, bushes.Length, 0.7f, 1.35f, 0.08f);
        Emit($"Bushes{side}", bushes, bushPlacements, _foliage, shadows: true);

        var rocks = new Mesh[4];
        for (var i = 0; i < rocks.Length; i++)
        {
            var mb = new MeshBuilder();
            var r = 0.45f + (float)rng.NextDouble() * 0.5f;
            mb.Blob(new Vector3(0, r * 0.35f, 0), new Vector3(r * 1.25f, r * 0.8f, r), look.Rock.Darkened(0.12f), rng, 0.24f, 0,
                shade: 0.25f, topColor: look.RockTop);
            if (i % 2 == 0)
                mb.Blob(new Vector3(r * 0.9f, r * 0.2f, r * 0.3f), new Vector3(r * 0.6f, r * 0.45f, r * 0.55f), look.Rock.Darkened(0.05f), rng,
                    0.24f, 0, shade: 0.25f, topColor: look.RockTop);
            rocks[i] = mb.Build();
        }
        var rockPlacements = Sample(rng, ScatterArea, 1500, 3.0f, p =>
        {
            if (!OnSide(side, p, rng)) return 0f;
            var d = DistToPlayable(p);
            if (d < 0.8f) return 0f;
            // A loose line of stones marks the lane edge; fewer further out.
            return d < 3.0f ? 0.55f : d < 20f ? 0.10f : 0.2f;
        });
        Randomise(rockPlacements, rng, rocks.Length, 0.6f, 1.6f, 0.07f);
        Emit($"Rocks{side}", rocks, rockPlacements, _solid, shadows: true);
    }

    // ------------------------------------------------------------------ grass tufts, flowers

    private void BuildGroundCover(int side, Random rng)
    {
        var look = _looks[side];

        var tufts = new Mesh[3];
        for (var i = 0; i < tufts.Length; i++)
        {
            var mb = new MeshBuilder();
            var blades = 5 + i;
            for (var b = 0; b < blades; b++)
            {
                var a = Mathf.Tau * b / blades + (float)rng.NextDouble() * 0.6f;
                var tilt = 0.25f + (float)rng.NextDouble() * 0.40f;
                var h = 0.17f + (float)rng.NextDouble() * 0.17f;
                var basis = new Basis(Vector3.Up, a) * new Basis(Vector3.Right, tilt);
                mb.Xf = new Transform3D(basis, new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a)) * 0.07f);
                var col = look.Tuft.Lerp(look.GrassLight, (float)rng.NextDouble() * 0.7f).Lightened(0.10f);
                mb.Prism(3, 0f, 0.045f, h, 0f, col);
            }
            tufts[i] = mb.Build();
        }
        var tuftPlacements = Sample(rng, ScatterArea.Grow(-30f), 26000, 0.5f, p =>
        {
            if (!OnSide(side, p, rng)) return 0f;
            var d = DistToPlayable(p);
            if (d < -0.6f) return 0.035f;         // the odd tuft on the lane itself
            if (d > 34f) return 0f;               // not worth drawing far from the action
            var n = Mathf.SmoothStep(-0.5f, 0.3f, _clearings.GetNoise2D(p.X * 3.1f + 40f, p.Y * 3.1f));
            return (d < 4f ? 0.9f : 0.5f) * Mathf.Lerp(0.2f, 1f, n);
        });
        Randomise(tuftPlacements, rng, tufts.Length, 0.8f, 1.5f, 0.08f);
        Emit($"Tufts{side}", tufts, tuftPlacements, _grass, shadows: false);

        var flowers = new Mesh[look.Flowers.Length];
        for (var i = 0; i < flowers.Length; i++)
        {
            var mb = new MeshBuilder();
            var count = 3 + rng.Next(3);
            for (var f = 0; f < count; f++)
            {
                var off = new Vector3(((float)rng.NextDouble() - 0.5f) * 0.6f, 0, ((float)rng.NextDouble() - 0.5f) * 0.6f);
                var h = 0.22f + (float)rng.NextDouble() * 0.18f;
                mb.Xf = new Transform3D(Basis.Identity, off);
                mb.Prism(3, 0f, 0.02f, h, 0.012f, look.Tuft.Darkened(0.2f), capTop: false);
                mb.Prism(5, h - 0.02f, 0.035f, h + 0.05f, 0.10f, look.Flowers[i], capTop: true, topColor: look.Flowers[i].Lightened(0.25f));
            }
            flowers[i] = mb.Build();
        }
        var flowerPlacements = Sample(rng, ScatterArea.Grow(-34f), 5200, 0.9f, p =>
        {
            if (!OnSide(side, p, rng)) return 0f;
            var d = DistToPlayable(p);
            if (d < 0.5f || d > 28f) return 0f;
            var n = Mathf.SmoothStep(0.0f, 0.5f, _clearings.GetNoise2D(p.X * 2.3f - 90f, p.Y * 2.3f + 15f));
            return n * (look.Cultivated ? 0.6f : 0.9f);
        });
        Randomise(flowerPlacements, rng, flowers.Length, 0.9f, 1.6f, 0.0f);
        Emit($"Flowers{side}", flowers, flowerPlacements, _grass, shadows: false);
    }

    // ------------------------------------------------------------------ race flavour

    /// <summary>Highmark half: fences along the far edge, hay bales, wheat fields behind them.</summary>
    private void BuildFarmland(int side, Random rng)
    {
        var look = _looks[side];
        var wood = Palette.Wood;
        var zone = _layout.BuildZones[side];
        var farZ = _layout.Playable.Position.Y - 3.2f;
        float x0 = side == 0 ? zone.Position.X - 2f : _layout.MidX + 10f;
        float x1 = side == 0 ? _layout.MidX - 10f : zone.End.X + 2f;

        // Fence: 2 m segments with a few gaps.
        var fence = new MeshBuilder();
        fence.Box(new Vector3(-1f, 0.5f, 0), new Vector3(0.16f, 1.0f, 0.16f), wood.Darkened(0.1f), 0.8f);
        fence.Box(new Vector3(0, 0.72f, 0), new Vector3(2.0f, 0.10f, 0.07f), wood.Lightened(0.08f));
        fence.Box(new Vector3(0, 0.40f, 0), new Vector3(2.0f, 0.10f, 0.07f), wood.Lightened(0.02f));
        var fenceMesh = fence.Build();
        var fencePl = new List<Placement>();
        for (var x = x0 + 1f; x < x1 - 1f; x += 2f)
        {
            if (rng.NextDouble() < 0.14) continue;
            fencePl.Add(new Placement
            {
                Pos = new Vector2(x, farZ + ((float)rng.NextDouble() - 0.5f) * 0.12f),
                Yaw = ((float)rng.NextDouble() - 0.5f) * 0.06f,
                Scale = 1f,
                Tint = Colors.White.Darkened((float)rng.NextDouble() * 0.08f),
            });
        }
        Emit($"Fence{side}", new[] { fenceMesh }, fencePl, _solid, shadows: true);

        // Wheat fields: rectangles of rows behind the fence.
        var row = new MeshBuilder();
        var wheat = new Color("d9b85a");
        row.Box(new Vector3(0, 0.30f, 0), new Vector3(6.0f, 0.60f, 0.50f), wheat.Darkened(0.14f), 0.80f, wheat.Lightened(0.12f));
        var rowMesh = row.Build();
        var rowPl = new List<Placement>();
        var fieldCount = 3;
        for (var f = 0; f < fieldCount; f++)
        {
            var fx = Mathf.Lerp(x0 + 6f, x1 - 8f, (f + 0.5f) / fieldCount) + ((float)rng.NextDouble() - 0.5f) * 4f;
            var fz = farZ - 2.5f;
            var rows = 7 + rng.Next(4);
            var cols = 2 + rng.Next(2);
            var yaw = ((float)rng.NextDouble() - 0.5f) * 0.12f;
            for (var c = 0; c < cols; c++)
            for (var r = 0; r < rows; r++)
            {
                var local = new Vector2((c - (cols - 1) / 2f) * 6.2f, -r * 0.95f);
                var pos = new Vector2(fx, fz) + local.Rotated(-yaw);
                if (DistToPlayable(pos) < 2.5f) continue;
                rowPl.Add(new Placement { Pos = pos, Yaw = yaw, Scale = 1f, Tint = Colors.White.Darkened((float)rng.NextDouble() * 0.07f) });
            }
        }
        Emit($"Wheat{side}", new[] { rowMesh }, rowPl, _crop, shadows: true);

        // Hay bales near the fields.
        var bale = new MeshBuilder();
        bale.Xf = new Transform3D(new Basis(Vector3.Right, Mathf.Pi / 2f), new Vector3(0, 0.6f, 0.55f));
        bale.Prism(10, 0f, 0.6f, 1.1f, 0.6f, new Color("d6b25a"), capTop: true, capBottom: true, topColor: new Color("c49a48"));
        var balePl = Sample(rng, new Rect2(x0, farZ - 12f, x1 - x0, 11f), 60, 2.5f, p => DistToPlayable(p) > 3.5f ? 0.3f : 0f);
        Randomise(balePl, rng, 1, 0.9f, 1.1f, 0.05f);
        // Keep bales out of the wheat.
        balePl.RemoveAll(b => rowPl.Exists(r => r.Pos.DistanceTo(b.Pos) < 3.6f));
        Emit($"Hay{side}", new[] { bale.Build() }, balePl, _solid, shadows: true);
    }

    /// <summary>Verdant half: giant mushrooms and glowing bloom clusters at the forest edge.</summary>
    private void BuildWildGrove(int side, Random rng)
    {
        var look = _looks[side];
        var shrooms = new Mesh[3];
        for (var i = 0; i < shrooms.Length; i++)
        {
            var mb = new MeshBuilder();
            var count = 1 + i;
            for (var s = 0; s < count; s++)
            {
                var h = 1.1f + (float)rng.NextDouble() * 1.3f - s * 0.25f;
                var r = 0.55f + (float)rng.NextDouble() * 0.5f;
                var off = s == 0 ? Vector3.Zero : new Vector3(((float)rng.NextDouble() - 0.5f) * 2.2f, 0, ((float)rng.NextDouble() - 0.5f) * 2.2f);
                var cap = Pick(look.Flowers, rng).Darkened(0.12f);
                mb.Xf = new Transform3D(new Basis(Vector3.Right, ((float)rng.NextDouble() - 0.5f) * 0.25f), off);
                mb.Prism(6, 0f, 0.20f, h, 0.13f, new Color("e8e0d0"), capTop: false);
                mb.Prism(8, h - 0.08f, r, h + 0.18f, r * 0.72f, cap.Darkened(0.1f), capTop: false, capBottom: true);
                mb.Prism(8, h + 0.18f, r * 0.72f, h + 0.42f, r * 0.22f, cap, capTop: true, topColor: cap.Lightened(0.25f));
            }
            shrooms[i] = mb.Build();
        }
        var pl = Sample(rng, ScatterArea, 1400, 5.5f, p =>
        {
            if (!OnSide(side, p, rng)) return 0f;
            var d = DistToPlayable(p);
            var min = CameraSide(p) ? 6f : 2.5f;
            if (d < min || d > 40f) return 0f;
            return 0.22f;
        });
        Randomise(pl, rng, shrooms.Length, 0.7f, 1.5f, 0.06f);
        Emit($"Mushrooms{side}", shrooms, pl, _solid, shadows: true);
    }

    /// <summary>Neutral standing stones at the middle of the lane edges: a landmark for the eye and the centre of the map.</summary>
    private void BuildLaneMarkers(Random rng)
    {
        var mb = new MeshBuilder();
        var stone = Palette.Stone;
        mb.Xf = new Transform3D(new Basis(Vector3.Forward, 0.06f), Vector3.Zero);
        mb.Box(new Vector3(0, 1.5f, 0), new Vector3(1.0f, 3.0f, 0.7f), stone.Darkened(0.08f), 0.72f, stone.Lightened(0.15f));
        mb.Xf = Transform3D.Identity;
        mb.Box(new Vector3(0, 0.15f, 0), new Vector3(1.6f, 0.3f, 1.3f), stone.Darkened(0.2f), 0.85f);
        mb.Box(new Vector3(0, 1.9f, 0.31f), new Vector3(0.5f, 0.5f, 0.06f), Palette.Gold, 0.8f);
        mb.Box(new Vector3(0, 1.9f, -0.31f), new Vector3(0.5f, 0.5f, 0.06f), Palette.Gold, 0.8f);
        var mesh = mb.Build();
        var placements = new List<Placement>();
        var lane = _layout.Lane;
        foreach (var z in new[] { lane.Position.Y - 2.6f, lane.End.Y + 2.6f })
        foreach (var dx in new[] { -3.5f, 3.5f })
        {
            placements.Add(new Placement
            {
                Pos = new Vector2(_layout.MidX + dx, z),
                Yaw = ((float)rng.NextDouble() - 0.5f) * 0.5f,
                Scale = 0.9f + (float)rng.NextDouble() * 0.25f,
            });
        }
        Emit("LaneMarkers", new[] { mesh }, placements, _solid, shadows: true);
    }
}
