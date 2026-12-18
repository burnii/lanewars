using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using Godot;
using LaneWars.App;
using LaneWars.Cameras;
using LaneWars.Render;

namespace LaneWars.Modes;

/// <summary>
/// <c>--viewer=&lt;glb path or asset id&gt;</c>: the in-engine check for one model. It puts the model
/// on the lane in the game's lighting and writes to <c>--out</c> (default user://viewer/&lt;name&gt;):
///
///   01_turntable.png        8 angles around the model, blue team
///   02_teams.png            blue and red side by side
///   03_game_camera.png      groups of both teams at four game zoom levels, pixels 1:1
///   04_animations.png       every animation at four moments (rows = animations)
///   05_instanced.png        node-rendered next to GPU-instanced (units only): must look the same
///   report.txt              triangles, bones, materials, animations and asset-contract checks
///
/// "standin" as id shows the code-built stand-in unit. Then it quits (unless --stay).
/// </summary>
public sealed partial class ViewerMode : Node
{
    private Main _main = null!;
    private StrategyCamera _rig = null!;
    private Vector3 _stage;
    private string _name = "";
    private string _outDir = "";

    public override void _Ready() => _ = Run();

    private async Task Run()
    {
        _main = Main.Instance;
        _rig = _main.Rig;
        var arg = _main.Args.GetString("viewer");
        Func<Node3D>? make = null;
        var kind = ModelKind.Unit;
        var sourcePath = "";

        if (arg == StandInUnit.Id)
        {
            make = StandInUnit.Instantiate;
            _name = StandInUnit.Id;
            sourcePath = "(built in code: render/StandInUnit.cs)";
        }
        else
        {
            var path = ModelLibrary.Resolve(arg);
            if (path == null)
            {
                GD.PushError($"[viewer] '{arg}' not found. Give a .glb path or an asset id. Models on disk:");
                foreach (var k in new[] { ModelKind.Unit, ModelKind.Building, ModelKind.Env, ModelKind.Projectile })
                    GD.Print($"  {ModelLibrary.Folder(k)}: {string.Join(", ", ModelLibrary.List(k))}");
                _main.Quit(1);
                return;
            }
            sourcePath = path;
            var file = path.Replace('\\', '/');
            _name = file.Substring(file.LastIndexOf('/') + 1).Replace(".glb", "");
            if (file.Contains("/buildings/")) kind = ModelKind.Building;
            else if (file.Contains("/env/")) kind = ModelKind.Env;
            else if (file.Contains("/projectiles/")) kind = ModelKind.Projectile;
            make = () => ModelLibrary.InstantiatePath(path)!;
            if (ModelLibrary.InstantiatePath(path) is not { } probe)
            {
                _main.Quit(1);
                return;
            }
            probe.Free();
        }

        _outDir = _main.Args.GetString("out", Screenshot.DefaultOutput($"viewer/{_name}")).TrimEnd('/', '\\');
        _main.Ui.HudVisible = false;
        _main.SetPlaceholderLabels(false);
        var layout = _main.Battlefield.Layout;
        _stage = new Vector3(layout.MidX, 0, layout.Lane.GetCenter().Y);

        var subject = make();
        _main.World.AddChild(subject);
        subject.Position = _stage;
        TeamColors.Apply(subject, Team.Blue);
        var player = ModelLibrary.FindAnimationPlayer(subject);
        var isUnit = kind == ModelKind.Unit && player != null;
        if (player != null && player.HasAnimation(UnitAnim.Idle)) Pose(player, UnitAnim.Idle, 0f);

        var bounds = MeasureBounds(subject);
        UnitArchetype? archetype = null;
        if (isUnit)
        {
            // Skinned models: the mesh box is the bind pose; measure the idle pose instead.
            archetype = UnitArchetypes.BakeFrom($"viewer_{_name}", make, this);
            UnitArchetypes.Register(archetype.Id, archetype);
            bounds = archetype.PosedBounds;
        }
        var report = BuildReport(subject, kind, sourcePath, bounds);
        GD.Print(report);
        WriteText($"{_outDir}/report.txt", report);

        var centre = _stage + new Vector3(bounds.GetCenter().X, bounds.GetCenter().Y, bounds.GetCenter().Z);
        var radius = Mathf.Max(bounds.Size.Length() / 2f, 0.4f);
        const float fov = 30f;
        var close = radius * 1.35f / Mathf.Tan(Mathf.DegToRad(fov) / 2f);
        _rig.ShadowRangeOverride = close * 3f;

        await Screenshot.Frames(this, 12);

        // ---- 1. turntable
        var tiles = new List<Image>();
        for (var i = 0; i < 8; i++)
        {
            var yaw = i * 45f;
            _main.Ui.SetCaption($"{_name}  ·  {yaw:0}°", 40);
            tiles.Add(await Frame(new CameraShot(centre, close, yaw, 22f, fov)));
        }
        SaveSheet("01_turntable", tiles, 4, new Vector2I(960, 540), crop: false);

        // ---- 2. teams
        var red = make();
        _main.World.AddChild(red);
        var gap = Mathf.Max(bounds.Size.X, bounds.Size.Z) * 1.25f + 0.3f;
        subject.Position = _stage + new Vector3(-gap / 2f, 0, 0);
        red.Position = _stage + new Vector3(gap / 2f, 0, 0);
        var redCount = TeamColors.Apply(red, Team.Red);
        var redPlayer = ModelLibrary.FindAnimationPlayer(red);
        if (redPlayer != null && redPlayer.HasAnimation(UnitAnim.Idle)) Pose(redPlayer, UnitAnim.Idle, 0f);
        _main.Ui.SetCaption($"{_name}  ·  team colours (blue, red){(redCount == 0 ? "  ·  NO TeamColor MATERIAL" : "")}", 30);
        var teamsDistance = (radius + gap / 2f) * 1.25f / Mathf.Tan(Mathf.DegToRad(fov) / 2f);
        var teams = await Frame(new CameraShot(centre, teamsDistance, 25f, 20f, fov));
        Screenshot.SaveImage(teams, $"{_outDir}/02_teams.png");

        // ---- 3. game camera, true pixel size
        _rig.ShadowRangeOverride = 0f;
        var extras = new List<Node3D>();
        var spacing = Mathf.Max(Mathf.Max(bounds.Size.X, bounds.Size.Z) * 1.15f, 1.2f);
        if (isUnit)
        {
            subject.Position = _stage + new Vector3(-spacing, 0, 0);
            subject.Rotation = new Vector3(0, Facing.March(0), 0);
            red.Position = _stage + new Vector3(spacing, 0, 0);
            red.Rotation = new Vector3(0, Facing.March(1), 0);
            for (var i = 0; i < 4; i++)
            {
                var team = i < 2 ? Team.Blue : Team.Red;
                var extra = make();
                _main.World.AddChild(extra);
                var side = i < 2 ? -1f : 1f;
                extra.Position = _stage + new Vector3(side * spacing * (1.9f + 0.2f * (i % 2)), 0, (i % 2 == 0 ? -1f : 1f) * spacing);
                extra.Rotation = new Vector3(0, Facing.March(i < 2 ? 0 : 1), 0);
                TeamColors.Apply(extra, team);
                var p = ModelLibrary.FindAnimationPlayer(extra);
                if (p != null && p.HasAnimation(UnitAnim.Walk)) Pose(p, UnitAnim.Walk, 0.2f * (i + 1));
                extras.Add(extra);
            }
        }
        tiles.Clear();
        foreach (var distance in new[] { _rig.MinDistance, 38f, _rig.DefaultDistance, _rig.MaxDistance })
        {
            _main.Ui.SetCaption($"{_name}  ·  game camera {distance:0} m (1:1 pixels)", 22, new Vector2(490, 800));
            tiles.Add(await Frame(new CameraShot(_stage, distance)));
        }
        SaveSheet("03_game_camera", tiles, 2, new Vector2I(960, 540), crop: true);
        foreach (var extra in extras) extra.QueueFree();
        red.QueueFree();
        subject.Position = _stage;
        subject.Rotation = Vector3.Zero;

        // ---- 4. animations
        _rig.ShadowRangeOverride = close * 3f;
        if (player != null)
        {
            tiles.Clear();
            var names = OrderedAnimations(player);
            foreach (var anim in names)
            {
                var length = (float)player.GetAnimation(anim).Length;
                for (var i = 0; i < 4; i++)
                {
                    var t = length * i / 3f;
                    Pose(player, anim, Mathf.Min(t, length - 0.001f));
                    _main.Ui.SetCaption($"{_name}  ·  {ModelLibrary.BaseName(anim)}  {t:0.00} / {length:0.00} s", 48);
                    tiles.Add(await Frame(new CameraShot(centre, close * 1.25f, 40f, 16f, fov)));
                }
            }
            if (tiles.Count > 0) SaveSheet("04_animations", tiles, 4, new Vector2I(640, 360), crop: false);

            // ---- 5. node vs instanced
            if (isUnit && names.Count > 0)
            {
                var anim = names.Contains(UnitAnim.Walk) ? UnitAnim.Walk : names[0];
                var t = (float)player.GetAnimation(anim).Length / 3f;
                Pose(player, anim, t);
                subject.Position = _stage + new Vector3(-gap / 2f, 0, 0);
                var instanced = new InstancedUnitRenderer();
                _main.World.AddChild(instanced);
                var handle = instanced.Spawn(archetype!.Id, Team.Blue, _stage + new Vector3(gap / 2f, 0, 0), 0f);
                instanced.Play(handle, ModelLibrary.BaseName(anim), 0f);
                instanced.SetAnimationTime(handle, t);
                _main.Ui.SetCaption($"{_name}  ·  left: node + AnimationPlayer   right: GPU-instanced   ({ModelLibrary.BaseName(anim)} at {t:0.00} s)", 28);
                var compare = await Frame(new CameraShot(centre, teamsDistance, 25f, 20f, fov), settle: 6);
                Screenshot.SaveImage(compare, $"{_outDir}/05_instanced.png");
                instanced.QueueFree();
            }
        }

        _main.Ui.SetCaption("");
        GD.Print($"[viewer] done: {ProjectSettings.GlobalizePath(_outDir)}");
        if (!_main.Args.Has("stay")) _main.Quit();
    }

    private static void Pose(AnimationPlayer player, string animation, float time)
    {
        // Bones an animation does not key keep their last value; start every pose from rest.
        var skeletons = new List<Skeleton3D>();
        CollectSkeletons(player.GetParent(), skeletons);
        foreach (var skeleton in skeletons) skeleton.ResetBonePoses();
        player.Stop();
        player.Play(animation);
        player.Seek(time, true);
        player.Pause();
    }

    private static List<string> OrderedAnimations(AnimationPlayer player)
    {
        var all = new List<string>(player.GetAnimationList());
        var ordered = new List<string>();
        foreach (var wanted in UnitAnim.Order)
            foreach (var a in all)
                if (ModelLibrary.BaseName(a) == wanted && !ordered.Contains(a)) ordered.Add(a);
        foreach (var a in all)
            if (!ordered.Contains(a) && a != "RESET") ordered.Add(a);
        return ordered;
    }

    private async Task<Image> Frame(CameraShot shot, int settle = 3)
    {
        _rig.Snap(shot);
        await Screenshot.Frames(this, settle);
        var image = await Screenshot.Grab(this);
        image.Convert(Image.Format.Rgb8);
        return image;
    }

    /// <summary>
    /// Arranges tiles in a grid. With <paramref name="crop"/> the centre of each frame is cut
    /// out at 1:1 (to judge true on-screen size), otherwise frames are scaled down.
    /// </summary>
    private void SaveSheet(string name, List<Image> tiles, int columns, Vector2I tileSize, bool crop)
    {
        var rows = (tiles.Count + columns - 1) / columns;
        var sheet = Image.CreateEmpty(columns * tileSize.X, rows * tileSize.Y, false, Image.Format.Rgb8);
        for (var i = 0; i < tiles.Count; i++)
        {
            var tile = tiles[i];
            if (crop)
            {
                var origin = (tile.GetSize() - tileSize) / 2;
                tile = tile.GetRegion(new Rect2I(origin.Max(Vector2I.Zero), tileSize.Min(tile.GetSize())));
            }
            else
            {
                tile.Resize(tileSize.X, tileSize.Y, Image.Interpolation.Lanczos);
            }
            sheet.BlitRect(tile, new Rect2I(Vector2I.Zero, tile.GetSize()), new Vector2I(i % columns * tileSize.X, i / columns * tileSize.Y));
        }
        Screenshot.SaveImage(sheet, $"{_outDir}/{name}.png");
    }

    private static Aabb MeasureBounds(Node3D root)
    {
        var inverse = root.GlobalTransform.AffineInverse();
        Aabb? total = null;
        foreach (var mesh in TeamColors.FindMeshes(root))
        {
            if (mesh.Mesh == null) continue;
            var box = inverse * mesh.GlobalTransform * mesh.Mesh.GetAabb();
            total = total.HasValue ? total.Value.Merge(box) : box;
        }
        return total ?? new Aabb(Vector3.Zero, Vector3.One);
    }

    private string BuildReport(Node3D subject, ModelKind kind, string path, Aabb bounds)
    {
        var sb = new StringBuilder();
        var meshes = TeamColors.FindMeshes(subject);
        var triangles = 0;
        var materials = new List<string>();
        var hasTeam = false;
        foreach (var mi in meshes)
        {
            if (mi.Mesh == null) continue;
            for (var s = 0; s < mi.Mesh.GetSurfaceCount(); s++)
            {
                var arrays = mi.Mesh.SurfaceGetArrays(s);
                var index = arrays[(int)Mesh.ArrayType.Index];
                triangles += index.VariantType == Variant.Type.Nil
                    ? arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array().Length / 3
                    : index.AsInt32Array().Length / 3;
                var mat = mi.Mesh.SurfaceGetMaterial(s);
                var matName = mat == null ? "(none)" : mat.ResourceName.Length > 0 ? mat.ResourceName : "(unnamed)";
                if (!materials.Contains(matName)) materials.Add(matName);
                if (matName == TeamColors.MaterialName) hasTeam = true;
            }
        }
        var skeletons = new List<Skeleton3D>();
        CollectSkeletons(subject, skeletons);
        var bones = 0;
        foreach (var s in skeletons) bones += s.GetBoneCount();
        var player = ModelLibrary.FindAnimationPlayer(subject);

        sb.AppendLine($"Asset report: {_name}");
        sb.AppendLine($"  source      {path}");
        sb.AppendLine($"  kind        {kind}");
        sb.AppendLine($"  triangles   {triangles}");
        sb.AppendLine($"  meshes      {meshes.Count}");
        sb.AppendLine($"  materials   {materials.Count}: {string.Join(", ", materials)}");
        sb.AppendLine($"  skeletons   {skeletons.Count} ({bones} bones)");
        sb.AppendLine($"  bounds      min ({bounds.Position.X:0.00}, {bounds.Position.Y:0.00}, {bounds.Position.Z:0.00})  " +
                      $"size ({bounds.Size.X:0.00}, {bounds.Size.Y:0.00}, {bounds.Size.Z:0.00}) m");
        if (player != null)
        {
            sb.AppendLine("  animations");
            foreach (var anim in OrderedAnimations(player))
            {
                var a = player.GetAnimation(anim);
                sb.AppendLine($"    {ModelLibrary.BaseName(anim),-10} {a.Length:0.00} s  {(a.LoopMode != Animation.LoopModeEnum.None ? "loop" : "once")}  {a.GetTrackCount()} tracks");
            }
        }
        else sb.AppendLine("  animations  none");

        sb.AppendLine("  contract (ARCHITECTURE.md §6)");
        void Check(bool ok, string text) => sb.AppendLine($"    [{(ok ? "ok" : "FAIL")}] {text}");
        var maxMaterials = 4;
        Check(materials.Count <= maxMaterials, $"at most {maxMaterials} materials ({materials.Count})");
        // The code-built stand-in is not a file and has no sidecar.
        var isFile = path.EndsWith(".glb", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".gltf", StringComparison.OrdinalIgnoreCase);
        var meta = isFile ? ModelMeta.ForModel(path) : null;
        if (isFile) Check(meta != null, $"sidecar {ModelMeta.PathFor(path).GetFile()}");
        if (meta != null)
        {
            foreach (var (animName, animMeta) in meta.Animations)
            {
                var has = player != null && player.HasAnimation(animName);
                var length = has ? (float)player!.GetAnimation(animName).Length : 0f;
                Check(has && Mathf.Abs(length - animMeta.Seconds) < 0.05f,
                    $"sidecar animation '{animName}' matches the file ({animMeta.Seconds:0.00} s{(animMeta.Loop ? ", loop" : "")}" +
                    $"{(animMeta.HitSeconds >= 0f ? $", hit at {animMeta.HitSeconds:0.00} s" : "")}" +
                    $"{(animMeta.StrideMetres > 0f ? $", stride {animMeta.StrideMetres:0.00} m" : "")})");
            }
            if (kind == ModelKind.Unit)
                Check(meta.Points.ContainsKey(ModelMeta.PointOverhead), "sidecar point 'overhead'");
        }
        if (kind == ModelKind.Unit)
        {
            Check(triangles <= 1500, $"at most 1,500 triangles ({triangles})");
            Check(skeletons.Count == 1, $"one armature ({skeletons.Count})");
            Check(bones <= 24, $"at most 24 bones ({bones})");
            Check(hasTeam, "has a material named TeamColor");
            foreach (var needed in new[] { UnitAnim.Idle, UnitAnim.Walk, UnitAnim.Attack, UnitAnim.Death })
                Check(player != null && player.HasAnimation(needed), $"animation '{needed}'");
            Check(Mathf.Abs(bounds.Position.Y) < 0.06f, $"origin at the feet (lowest point y = {bounds.Position.Y:0.00})");
            sb.AppendLine("    [look] faces +Z: in 01_turntable the 0° tile must show the front");
        }
        else if (kind == ModelKind.Building)
        {
            Check(triangles <= 4000, $"at most 4,000 triangles ({triangles})");
            Check(hasTeam, "has a material named TeamColor");
            var c = bounds.GetCenter();
            Check(Mathf.Abs(bounds.Position.Y) < 0.1f, $"origin on the ground (lowest point y = {bounds.Position.Y:0.00})");
            Check(Mathf.Abs(c.X) < bounds.Size.X * 0.15f + 0.1f && Mathf.Abs(c.Z) < bounds.Size.Z * 0.15f + 0.1f,
                $"origin at the centre of the footprint (bounds centre x = {c.X:0.00}, z = {c.Z:0.00})");
            var layout = Main.Instance.Battlefield.Layout;
            var cells = layout.FootprintCells(_name);
            var slot = new Vector2(cells.X, cells.Y) * layout.CellSize;
            Check(bounds.Size.X <= slot.X + 0.05f && bounds.Size.Z <= slot.Y + 0.05f,
                $"fits its footprint from buildings.json and map.json ({cells.X} x {cells.Y} cells = {slot.X:0.0} x {slot.Y:0.0} m; model {bounds.Size.X:0.0} x {bounds.Size.Z:0.0} m)");
            if (bounds.Size.X < slot.X * 0.8f && bounds.Size.Z < slot.Y * 0.8f)
                sb.AppendLine($"    [note] the model covers less than 80 % of its footprint{(meta != null && meta.Footprint != Vector2.Zero ? $" (built for {meta.Footprint.X:0.0} x {meta.Footprint.Y:0.0} m)" : "")}");
            sb.AppendLine("    [look] front faces +Z: in 01_turntable the 0° tile must show the front");
        }
        else
        {
            Check(Mathf.Abs(bounds.Position.Y) < 0.1f || kind == ModelKind.Projectile, $"origin on the ground (lowest point y = {bounds.Position.Y:0.00})");
        }
        return sb.ToString();
    }

    private static void CollectSkeletons(Node node, List<Skeleton3D> into)
    {
        if (node is Skeleton3D s) into.Add(s);
        foreach (var child in node.GetChildren()) CollectSkeletons(child, into);
    }

    private static void WriteText(string path, string text)
    {
        var abs = (path.StartsWith("user://") || path.StartsWith("res://") ? ProjectSettings.GlobalizePath(path) : path).Replace('\\', '/');
        DirAccess.MakeDirRecursiveAbsolute(abs.Substring(0, abs.LastIndexOf('/')));
        using var file = FileAccess.Open(abs, FileAccess.ModeFlags.Write);
        file?.StoreString(text);
    }
}
