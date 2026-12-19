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
        var report = AssetReport.Build(subject, kind, _name, sourcePath, bounds, _main.Battlefield.Layout, archetype).Text;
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

    internal static void Pose(AnimationPlayer player, string animation, float time)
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

    internal static List<string> OrderedAnimations(AnimationPlayer player)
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

    internal static Aabb MeasureBounds(Node3D root)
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

    internal static void CollectSkeletons(Node node, List<Skeleton3D> into)
    {
        if (node is Skeleton3D s) into.Add(s);
        foreach (var child in node.GetChildren()) CollectSkeletons(child, into);
    }

    internal static void WriteText(string path, string text)
    {
        var abs = (path.StartsWith("user://") || path.StartsWith("res://") ? ProjectSettings.GlobalizePath(path) : path).Replace('\\', '/');
        DirAccess.MakeDirRecursiveAbsolute(abs.Substring(0, abs.LastIndexOf('/')));
        using var file = FileAccess.Open(abs, FileAccess.ModeFlags.Write);
        file?.StoreString(text);
    }
}
