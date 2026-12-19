using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Godot;
using LaneWars.Render;
using LaneWars.World;

namespace LaneWars.Modes;

/// <summary>What <see cref="AssetReport.Build"/> found out about one model.</summary>
public sealed class AssetReportResult
{
    public string Name = "";
    public ModelKind Kind;
    /// <summary>The whole report, ready to print or save.</summary>
    public string Text = "";
    /// <summary>Broken asset-contract rules (the "[FAIL]" lines).</summary>
    public readonly List<string> Fails = new();
    /// <summary>Things that work but deserve a look (the "[warn]" lines).</summary>
    public readonly List<string> Warns = new();
    public int Triangles;
    public int Bones;
    public int TeamSurfaces;
    public int GlowSurfaces;
    public readonly List<string> Clips = new();
}

/// <summary>
/// The in-engine check of one model against the asset contract (docs/ART_BIBLE.md §3 and
/// docs/ARCHITECTURE.md §6): what Godot actually imported (triangles, bones, materials, clips,
/// bounds) compared with the sidecar and with the limits. Used by <c>--viewer=&lt;id&gt;</c> for one
/// model and by <c>--viewer=all</c> for every model.
/// </summary>
public static class AssetReport
{
    // Hard limits of the art bible; a sidecar "budget" replaces them for an agreed exception.
    private const int UnitTriangles = 1500;
    private const int UnitBones = 24;
    private const int BuildingTriangles = 4000;
    private const int EnvTriangles = 700;
    private const int ProjectileTriangles = 120;
    private const int MaxMaterials = 4;
    private const float GroundTolerance = 0.06f;
    private const float LengthTolerance = 0.05f;
    private const float BoundsTolerance = 0.15f;

    private static readonly HashSet<string> ContractMaterials = new() { "Palette", TeamColors.MaterialName, ModelLibrary.GlowMaterialName };

    /// <param name="subject">An instance of the model inside the scene tree.</param>
    /// <param name="bounds">Its bounds in model space (for units: of the posed idle, not the bind pose).</param>
    /// <param name="archetype">The baked unit, if the model went through the instanced path.</param>
    public static AssetReportResult Build(Node3D subject, ModelKind kind, string name, string path, Aabb bounds,
        BattlefieldLayout layout, UnitArchetype? archetype = null)
    {
        var r = new AssetReportResult { Name = name, Kind = kind };
        var sb = new StringBuilder();
        var inv = CultureInfo.InvariantCulture;

        void Ok(string text) => sb.AppendLine($"  [ok]   {text}");
        void Note(string text) => sb.AppendLine($"  [note] {text}");
        void Warn(string text) { sb.AppendLine($"  [warn] {text}"); r.Warns.Add(text); }
        void Fail(string text) { sb.AppendLine($"  [FAIL] {text}"); r.Fails.Add(text); }
        void Check(bool ok, string text, string failDetail = "")
        {
            if (ok) Ok(text);
            else Fail(failDetail.Length > 0 ? $"{text}: {failDetail}" : text);
        }

        // ---------------------------------------------------------------- what was imported
        var meshes = TeamColors.FindMeshes(subject);
        var materials = new List<string>();
        var surfaces = 0;
        var uncoloured = 0;
        var glowWithoutEmission = 0;
        foreach (var mi in meshes)
        {
            var mesh = mi.Mesh;
            if (mesh == null) continue;
            for (var s = 0; s < mesh.GetSurfaceCount(); s++)
            {
                surfaces++;
                if (mesh is ArrayMesh am)
                {
                    var indices = am.SurfaceGetArrayIndexLen(s);
                    r.Triangles += (indices > 0 ? indices : am.SurfaceGetArrayLen(s)) / 3;
                    if ((am.SurfaceGetFormat(s) & Mesh.ArrayFormat.FormatColor) == 0) uncoloured++;
                }
                var mat = mesh.SurfaceGetMaterial(s);
                var matName = mat == null ? "(none)" : mat.ResourceName.Length > 0 ? mat.ResourceName : "(unnamed)";
                if (!materials.Contains(matName)) materials.Add(matName);
                if (matName == TeamColors.MaterialName) r.TeamSurfaces++;
                if (matName == ModelLibrary.GlowMaterialName)
                {
                    r.GlowSurfaces++;
                    if (mat is not BaseMaterial3D { EmissionEnabled: true }) glowWithoutEmission++;
                }
            }
        }
        var skeletons = new List<Skeleton3D>();
        ViewerMode.CollectSkeletons(subject, skeletons);
        foreach (var skeleton in skeletons) r.Bones += skeleton.GetBoneCount();
        var player = ModelLibrary.FindAnimationPlayer(subject);
        var isModelFile = path.EndsWith(".glb", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".gltf", StringComparison.OrdinalIgnoreCase);
        var meta = isModelFile ? ModelMeta.ForModel(path) : null;

        sb.AppendLine($"== {name} ==");
        sb.AppendLine($"  source     {path}");
        sb.AppendLine($"  kind       {kind.ToString().ToLowerInvariant()}{(meta != null && meta.Race.Length > 0 ? $" ({meta.Race})" : "")}");
        sb.AppendLine($"  triangles  {r.Triangles}   meshes {meshes.Count}   surfaces {surfaces}");
        sb.AppendLine($"  materials  {string.Join(", ", materials)}");
        sb.AppendLine($"  skeletons  {skeletons.Count}   bones {r.Bones}");
        sb.AppendLine(string.Format(inv, "  bounds     x {0:0.00}..{1:0.00}   y {2:0.00}..{3:0.00}   z {4:0.00}..{5:0.00}   (size {6:0.00} x {7:0.00} x {8:0.00} m)",
            bounds.Position.X, bounds.End.X, bounds.Position.Y, bounds.End.Y, bounds.Position.Z, bounds.End.Z, bounds.Size.X, bounds.Size.Y, bounds.Size.Z));

        var clipNames = new Dictionary<string, string>(); // base name → name in the player
        if (player != null)
        {
            foreach (var full in ViewerMode.OrderedAnimations(player))
            {
                var anim = player.GetAnimation(full);
                var baseName = ModelLibrary.BaseName(full);
                clipNames[baseName] = full;
                r.Clips.Add(baseName);
                sb.AppendLine(string.Format(inv, "  clip       {0,-8} {1:0.000} s  {2}  {3} tracks{4}",
                    baseName, anim.Length, anim.LoopMode == Animation.LoopModeEnum.None ? "once" : "loop", anim.GetTrackCount(), ScaleSummary(anim)));
            }
        }
        if (archetype != null)
        {
            sb.AppendLine($"  instanced  {archetype.Triangles} tris, {archetype.Vertices} vertices, {archetype.Bones} bones in the palette, " +
                          $"{archetype.Clips.Length} clips, bone texture {archetype.BoneTexture.GetWidth()}x{archetype.BoneTexture.GetHeight()}");
        }

        sb.AppendLine("  checks");
        // ---------------------------------------------------------------- materials
        Check(materials.Count <= MaxMaterials, $"at most {MaxMaterials} materials ({materials.Count})");
        foreach (var m in materials)
            if (!ContractMaterials.Contains(m)) Warn($"material '{m}' is not one of Palette / TeamColor / Glow");
        if (uncoloured > 0) Fail($"{uncoloured} surface(s) without vertex colours (they render white)");
        if (glowWithoutEmission > 0) Fail($"{glowWithoutEmission} Glow surface(s) without emission");

        // ---------------------------------------------------------------- sidecar
        if (isModelFile)
        {
            if (meta == null) Fail($"sidecar {ShortName(ModelMeta.PathFor(path))} missing or unreadable");
            else
            {
                Ok($"sidecar {ShortName(ModelMeta.PathFor(path))}");
                if (meta.Triangles > 0 && meta.Triangles != r.Triangles) Warn($"sidecar says {meta.Triangles} triangles, Godot imported {r.Triangles}");
                if (meta.BoneCount != r.Bones) Warn($"sidecar says {meta.BoneCount} bones, Godot imported {r.Bones}");
                foreach (var m in meta.Materials)
                    if (!materials.Contains(m)) Warn($"sidecar lists material '{m}' but no surface uses it");
            }
        }

        // ---------------------------------------------------------------- budgets
        var (triLimit, boneLimit) = kind switch
        {
            ModelKind.Unit => (UnitTriangles, UnitBones),
            ModelKind.Building => (BuildingTriangles, 0),
            ModelKind.Env => (EnvTriangles, 0),
            _ => (ProjectileTriangles, 0),
        };
        var exception = "";
        if (meta != null && meta.BudgetTriangles > 0 && (meta.BudgetTriangles != triLimit || (boneLimit > 0 && meta.BudgetBones != boneLimit)))
        {
            exception = $" (sidecar budget {meta.BudgetTriangles} / {meta.BudgetBones}, standard {triLimit}{(boneLimit > 0 ? $" / {boneLimit}" : "")})";
            triLimit = meta.BudgetTriangles;
            if (boneLimit > 0 && meta.BudgetBones > 0) boneLimit = meta.BudgetBones;
        }
        Check(r.Triangles <= triLimit, $"triangles {r.Triangles} within {triLimit}{exception}");
        if (boneLimit > 0) Check(r.Bones <= boneLimit, $"bones {r.Bones} within {boneLimit}{exception}");
        if (exception.Length > 0) Note($"uses a budget exception{exception}");

        // ---------------------------------------------------------------- clips against the sidecar
        if (meta != null)
        {
            foreach (var (clip, info) in meta.Animations)
            {
                if (player == null || !clipNames.TryGetValue(clip, out var full))
                {
                    Fail($"clip '{clip}' is in the sidecar but not in the imported model");
                    continue;
                }
                var length = (float)player.GetAnimation(full).Length;
                var extra = (info.Loop ? "loop" : "once")
                            + (info.HitSeconds >= 0f ? string.Format(inv, ", hit {0:0.00} s", info.HitSeconds) : "")
                            + (info.StrideMetres > 0f ? string.Format(inv, ", stride {0:0.00} m", info.StrideMetres) : "");
                Check(Mathf.Abs(length - info.Seconds) <= LengthTolerance,
                    string.Format(inv, "clip '{0}' {1:0.00} s as in the sidecar ({2})", clip, info.Seconds, extra),
                    string.Format(inv, "imported length is {0:0.00} s", length));
                if (info.HitSeconds > info.Seconds) Fail($"clip '{clip}': hit time is after the end of the clip");
            }
            foreach (var clip in r.Clips)
                if (!meta.Animations.ContainsKey(clip)) Warn($"clip '{clip}' is in the model but not in the sidecar (loop flag and timing unknown)");
            foreach (var bone in meta.StoreBones)
            {
                var found = false;
                foreach (var skeleton in skeletons) found |= skeleton.FindBone(bone) >= 0;
                if (!found) Fail($"store bone '{bone}' named in the sidecar does not exist in the skeleton");
            }
            if (meta.StoreBones.Length > 0) Ok($"store bones: {string.Join(", ", meta.StoreBones)}");
        }
        if (player != null && skeletons.Count == 0) Warn("has an AnimationPlayer but no skeleton");

        // ---------------------------------------------------------------- per kind
        var onGround = Mathf.Abs(bounds.Position.Y) < GroundTolerance;
        var groundDetail = string.Format(inv, "lowest point at y = {0:0.00} m", bounds.Position.Y);
        switch (kind)
        {
            case ModelKind.Unit:
                Check(skeletons.Count == 1, "one armature", $"{skeletons.Count} skeletons");
                Check(r.TeamSurfaces > 0, "has a TeamColor surface");
                foreach (var wanted in new[] { UnitAnim.Idle, UnitAnim.Walk, UnitAnim.Attack, UnitAnim.Death })
                    Check(clipNames.ContainsKey(wanted), $"clip '{wanted}' present");
                if (!onGround && meta?.Bounds is { } hover && hover.Position.Y > GroundTolerance && Mathf.Abs(hover.Position.Y - bounds.Position.Y) < 0.2f)
                    Note($"hovers by design (sidecar bounds start above the ground): {groundDetail}");
                else Check(onGround, "origin at the feet", groundDetail);
                if (meta != null)
                {
                    Check(meta.Points.ContainsKey(ModelMeta.PointOverhead), "sidecar point 'overhead'");
                    if (!meta.Points.ContainsKey(ModelMeta.PointHit) && !meta.Points.ContainsKey(ModelMeta.PointProjectileOrigin))
                        Warn("sidecar has neither a 'hit' point (melee reach) nor a 'projectile_origin' (ranged)");
                    if (meta.Animation(UnitAnim.Attack) is { HitSeconds: < 0f }) Warn("attack clip has no hit_seconds");
                    if (meta.Animation(UnitAnim.Walk) is { StrideMetres: <= 0f }) Warn("walk clip has no stride_m (feet will slide)");
                }
                if (archetype != null)
                {
                    foreach (var clip in r.Clips)
                        if (!archetype.HasClip(clip)) Fail($"clip '{clip}' did not make it into the instanced bake");
                    Check(archetype.HasTeamColor == r.TeamSurfaces > 0, "instanced bake kept the team colour surfaces");
                    Ok($"instanced path: baked {archetype.Bones} bones, {archetype.Clips.Length} clips");
                }
                break;

            case ModelKind.Building:
                var state = meta?.State ?? "";
                if (state == "ruin")
                {
                    if (r.TeamSurfaces == 0) Note("ruin without TeamColor");
                }
                else Check(r.TeamSurfaces > 0, "has a TeamColor surface");
                Check(onGround || (bounds.Position.Y < 0f && bounds.Position.Y > -0.35f), "origin on the ground", groundDetail);
                var footprint = Vector2.Zero;
                var source = "";
                if (layout.HasFootprint(name))
                {
                    footprint = (Vector2)layout.FootprintCells(name) * layout.CellSize;
                    source = "game data";
                }
                else if (meta != null && meta.MatureId.Length > 0 && layout.HasFootprint(meta.MatureId))
                {
                    footprint = (Vector2)layout.FootprintCells(meta.MatureId) * layout.CellSize;
                    source = $"game data of {meta.MatureId}";
                }
                else if (name.EndsWith("_sapling") && layout.HasFootprint(name.Substring(0, name.Length - 8)))
                {
                    footprint = (Vector2)layout.FootprintCells(name.Substring(0, name.Length - 8)) * layout.CellSize;
                    source = $"game data of {name.Substring(0, name.Length - 8)}";
                }
                else if (name.EndsWith("_castle"))
                {
                    footprint = layout.CastleFootprint;
                    source = "castle footprint in map.json";
                }
                else if (meta != null && meta.Footprint != Vector2.Zero)
                {
                    footprint = meta.Footprint;
                    source = "sidecar";
                    if (state.Length == 0) Note("building id is not in game data (buildings.json) yet; footprint judged from the sidecar");
                }
                if (footprint != Vector2.Zero)
                {
                    if (meta != null && meta.Footprint != Vector2.Zero && source != "sidecar" && !meta.Footprint.IsEqualApprox(footprint))
                        Fail(string.Format(inv, "sidecar footprint {0:0.0} x {1:0.0} m differs from {2} ({3:0.0} x {4:0.0} m)",
                            meta.Footprint.X, meta.Footprint.Y, source, footprint.X, footprint.Y));
                    // A little overhang (eaves, roots, scaffold poles) is fine; walls outside the slot are not.
                    const float overhang = 0.45f;
                    var fits = bounds.Position.X >= -footprint.X / 2f - overhang && bounds.End.X <= footprint.X / 2f + overhang
                               && bounds.Position.Z >= -footprint.Y / 2f - overhang && bounds.End.Z <= footprint.Y / 2f + overhang;
                    var detail = string.Format(inv, "model {0:0.00}..{1:0.00} x {2:0.00}..{3:0.00} m in a {4:0.0} x {5:0.0} m slot",
                        bounds.Position.X, bounds.End.X, bounds.Position.Z, bounds.End.Z, footprint.X, footprint.Y);
                    if (fits) Ok(string.Format(inv, "fits its footprint {0:0.0} x {1:0.0} m ({2})", footprint.X, footprint.Y, source));
                    else Warn($"reaches outside its footprint: {detail}");
                    var centre = bounds.GetCenter();
                    Check(Mathf.Abs(centre.X) < footprint.X * 0.15f && Mathf.Abs(centre.Z) < footprint.Y * 0.15f, "origin at the footprint centre",
                        string.Format(inv, "bounds centre is at {0:0.00}, {1:0.00}", centre.X, centre.Z));
                    var cover = bounds.Size.X * bounds.Size.Z / (footprint.X * footprint.Y);
                    if (cover < 0.5f) Note(string.Format(inv, "covers only {0:0} % of its slot", cover * 100f));
                }
                else Warn("no footprint known (not in game data, none in the sidecar)");
                if (meta != null)
                {
                    if (!meta.Points.ContainsKey(ModelMeta.PointOverhead)) Warn("sidecar has no 'overhead' point (health bar uses height + 0.4 m)");
                    if (state == "construction")
                    {
                        Check(clipNames.ContainsKey(BuildingAnim.Build), "construction site has the 'build' clip");
                        if (clipNames.TryGetValue(BuildingAnim.Build, out var build) && player!.GetAnimation(build).LoopMode != Animation.LoopModeEnum.None)
                            Fail("'build' clip is set to loop");
                    }
                    Partner(meta, name, Fail, Warn, Ok);
                }
                break;

            case ModelKind.Env:
                if (bounds.Position.Y > GroundTolerance) Warn($"does not touch the ground: {groundDetail}");
                else if (bounds.Position.Y < -0.35f) Note($"reaches below the ground: {groundDetail}");
                else Ok("stands on the ground");
                break;

            case ModelKind.Projectile:
                var longest = Mathf.Max(bounds.Size.X, Mathf.Max(bounds.Size.Y, bounds.Size.Z));
                if (longest > 1.6f) Warn(string.Format(inv, "large for a projectile: {0:0.00} m", longest));
                break;
        }

        // Sidecar bounds describe the rest pose; only comparable for models without a skeleton.
        if (meta?.Bounds is { } declared && skeletons.Count == 0)
        {
            var lo = (declared.Position - bounds.Position).Abs();
            var hi = (declared.End - bounds.End).Abs();
            var d = Mathf.Max(Mathf.Max(lo.X, Mathf.Max(lo.Y, lo.Z)), Mathf.Max(hi.X, Mathf.Max(hi.Y, hi.Z)));
            if (d > BoundsTolerance) Warn(string.Format(inv, "sidecar bounds differ from the imported mesh by {0:0.00} m", d));
        }

        r.Text = sb.ToString();
        return r;
    }

    /// <summary>Sapling and mature model must both exist and share footprint and spawn point.</summary>
    private static void Partner(ModelMeta meta, string name, Action<string> fail, Action<string> warn, Action<string> ok)
    {
        var partner = meta.SaplingId.Length > 0 ? meta.SaplingId : meta.MatureId;
        if (partner.Length == 0)
        {
            if (name.EndsWith("_sapling")) partner = name.Substring(0, name.Length - 8);
            else if (ModelLibrary.Exists(ModelKind.Building, name + "_sapling")) partner = name + "_sapling";
            else return;
        }
        if (!ModelLibrary.Exists(ModelKind.Building, partner))
        {
            fail($"growth partner '{partner}' does not exist");
            return;
        }
        var other = ModelLibrary.MetaOf(ModelKind.Building, partner);
        if (other == null) return;
        if (!other.Footprint.IsEqualApprox(meta.Footprint)) fail($"footprint differs from growth partner '{partner}'");
        var spawn = meta.Point(ModelMeta.PointSpawn, Vector3.Zero);
        var otherSpawn = other.Point(ModelMeta.PointSpawn, Vector3.Zero);
        if (spawn.DistanceTo(otherSpawn) > 0.05f) warn($"spawn point differs from growth partner '{partner}'");
        else ok($"growth partner '{partner}' exists, same footprint and spawn point");
    }

    /// <summary>Lists the bones a clip scales and how small they get (parts hidden by scale, pulses).</summary>
    private static string ScaleSummary(Animation anim)
    {
        var parts = new List<string>();
        for (var t = 0; t < anim.GetTrackCount(); t++)
        {
            if (anim.TrackGetType(t) != Animation.TrackType.Scale3D) continue;
            var keys = anim.TrackGetKeyCount(t);
            if (keys == 0) continue;
            float min = float.MaxValue, max = float.MinValue;
            for (var k = 0; k < keys; k++)
            {
                var v = anim.TrackGetKeyValue(t, k).AsVector3();
                min = Mathf.Min(min, Mathf.Min(v.X, Mathf.Min(v.Y, v.Z)));
                max = Mathf.Max(max, Mathf.Max(v.X, Mathf.Max(v.Y, v.Z)));
            }
            if (max - min < 0.005f && Mathf.Abs(min - 1f) < 0.005f) continue;
            var path = anim.TrackGetPath(t).ToString();
            var bone = path.Contains(':') ? path.Substring(path.LastIndexOf(':') + 1) : path;
            parts.Add(string.Format(CultureInfo.InvariantCulture, "{0} {1:0.###}..{2:0.###}", bone, min, max));
        }
        if (parts.Count == 0) return "";
        const int shown = 6;
        var text = string.Join(", ", parts.Count > shown ? parts.GetRange(0, shown) : parts);
        return $"   scale: {text}{(parts.Count > shown ? $" (+{parts.Count - shown} more)" : "")}";
    }

    private static string ShortName(string path)
    {
        var p = path.Replace('\\', '/');
        return p.Substring(p.LastIndexOf('/') + 1);
    }
}
