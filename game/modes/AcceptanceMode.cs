using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading.Tasks;
using Godot;
using LaneWars.App;
using LaneWars.Cameras;
using LaneWars.Render;
using LaneWars.World;

namespace LaneWars.Modes;

/// <summary>
/// <c>--viewer=all</c>: the in-engine acceptance run over every model in assets/models. One
/// launch loads each .glb, runs the contract report (<see cref="AssetReport"/>) and saves, under
/// <c>--viewer-out</c> (default out/acceptance):
///
///   summary.txt                     every [FAIL] and [warn], per asset, with totals
///   reports.txt                     the full report of every asset
///   assets/&lt;folder&gt;/&lt;id&gt;.png         the asset from the game camera's angle, blue and red; the
///                                   inset shows it at the default game zoom, pixels 1:1.
///                                   Units: blue is the node renderer, red the GPU-instanced one
///   assets/&lt;folder&gt;/&lt;id&gt;_clips.png   animated assets: one row per clip, five moments
///                                   (units: around the hit time; node left, instanced right;
///                                   "build": scrubbed by progress through BuildingView;
///                                   stored goods: the store bones hidden one by one)
///   assets/units/&lt;id&gt;_hit.png      the frames just before and after the hit time, large
///   pages/*.png                     the same tiles as contact sheets, plus growth.png
///                                   (sapling next to mature) and transitions.png (pop, debris)
///
/// Then it quits (unless --stay). Nothing here judges looks: a person reads the pages.
/// </summary>
public sealed partial class AcceptanceMode : Node
{
    private const float ClosePitch = 46f;
    private const float CloseFov = 30f;
    // Clip rows compare two renderers side by side: a long lens keeps the two views alike.
    private const float CompareFov = 14f;
    private static readonly Vector2I HitTile = new(960, 720);
    private static readonly Vector2I Tile = new(640, 480);
    private static readonly Vector2I SmallTile = new(480, 360);
    private static readonly Vector2I ClipTile = new(384, 288);
    private const int ClipColumns = 5;

    private sealed class Entry
    {
        public string Id = "";
        public ModelKind Kind;
        public AssetReportResult? Report;
        public Image? Tile;
        public readonly List<Image> ClipRows = new();
    }

    private Main _main = null!;
    private StrategyCamera _rig = null!;
    private BattlefieldLayout _layout = null!;
    private InstancedUnitRenderer _instanced = null!;
    private string _out = "";
    private Vector3 _lane;
    private Vector3 _yard;
    private readonly List<Entry> _entries = new();

    public override void _Ready() => _ = Run();

    private async Task Run()
    {
        _main = Main.Instance;
        _rig = _main.Rig;
        _layout = _main.Battlefield.Layout;
        _out = _main.Args.GetString("viewer-out", _main.Args.GetString("out", Screenshot.DefaultOutput("acceptance"))).TrimEnd('/', '\\');
        _main.Ui.HudVisible = false;
        _main.SetPlaceholderLabels(false);
        // A bare stage: nothing but the ground, so every pixel that is not ground is the asset.
        _main.Battlefield.Dressing.Visible = false;
        foreach (var castle in _main.Battlefield.Castles)
            if (castle != null) castle.Visible = false;
        _lane = new Vector3(_layout.MidX, 0f, _layout.Lane.GetCenter().Y);
        var zone = _layout.BuildZones[0];
        _yard = new Vector3(zone.GetCenter().X + zone.Size.X * 0.1f, 0f, zone.GetCenter().Y);
        _instanced = new InstancedUnitRenderer();
        _main.World.AddChild(_instanced);
        await Screenshot.Frames(this, 12);

        try
        {
            foreach (var kind in new[] { ModelKind.Unit, ModelKind.Building, ModelKind.Env, ModelKind.Projectile })
            {
                foreach (var id in ModelLibrary.List(kind))
                {
                    var entry = new Entry { Id = id, Kind = kind };
                    _entries.Add(entry);
                    await Asset(entry);
                }
            }
            await GrowthPage();
            await TransitionsPage();
            SavePages();
            SaveText();
        }
        catch (Exception ex)
        {
            GD.PushError($"[acceptance] stopped: {ex}");
        }

        _main.Ui.SetCaption("");
        GD.Print($"[acceptance] done: {_out}");
        if (!_main.Args.Has("stay")) _main.Quit();
    }

    // ------------------------------------------------------------------ one asset

    private async Task Asset(Entry entry)
    {
        var kind = entry.Kind;
        var id = entry.Id;
        var path = ModelLibrary.PathOf(kind, id);
        var stage = kind is ModelKind.Unit or ModelKind.Projectile ? _lane : _yard;
        var blue = ModelLibrary.InstantiatePath(path);
        if (blue == null)
        {
            entry.Report = new AssetReportResult { Name = id, Kind = kind, Text = $"== {id} ==\n  [FAIL] does not load\n" };
            entry.Report.Fails.Add("does not load in Godot");
            return;
        }
        _main.World.AddChild(blue);
        blue.Position = stage;
        var teamSurfaces = TeamColors.Apply(blue, Team.Blue);
        var player = ModelLibrary.FindAnimationPlayer(blue);
        var isUnit = kind == ModelKind.Unit && player != null;
        if (isUnit && player!.HasAnimation(UnitAnim.Idle)) ViewerMode.Pose(player, UnitAnim.Idle, 0f);

        var bounds = ViewerMode.MeasureBounds(blue);
        UnitArchetype? archetype = null;
        if (isUnit)
        {
            archetype = UnitArchetypes.Get(id, this);
            bounds = archetype.PosedBounds;
        }
        var report = AssetReport.Build(blue, kind, id, path, bounds, _layout, archetype);
        entry.Report = report;
        GD.Print(report.Text);

        // ---- the tile: game camera angle, both team colours
        var size = bounds.Size;
        var wide = Mathf.Max(size.X, size.Z);
        var pair = isUnit || teamSurfaces > 0;
        // Units face each other: keep the gap wider than both forward reaches.
        var forward = Mathf.Max(Mathf.Abs(bounds.Position.Z), Mathf.Abs(bounds.End.Z));
        var gap = isUnit ? Mathf.Max(wide * 1.15f, forward * 2.1f) + 0.3f : pair ? wide * 1.15f + 0.3f : 0f;
        Node3D? red = null;
        var handle = -1;
        var bluePos = stage + new Vector3(-gap / 2f, 0f, 0f);
        var redPos = stage + new Vector3(gap / 2f, 0f, 0f);
        blue.Position = bluePos;
        if (isUnit)
        {
            blue.Rotation = new Vector3(0f, Facing.March(0), 0f);
            handle = _instanced.Spawn(id, Team.Red, redPos, Facing.March(1));
            _instanced.Play(handle, UnitAnim.Idle, 0f, true);
            _instanced.SetAnimationTime(handle, 0f);
        }
        else if (pair)
        {
            red = ModelLibrary.InstantiatePath(path, Team.Red)!;
            _main.World.AddChild(red);
            red.Position = redPos;
        }
        var centreY = bounds.GetCenter().Y;
        var focus = stage + new Vector3(pair ? 0f : bounds.GetCenter().X, centreY, isUnit ? 0f : bounds.GetCenter().Z);
        var halfWidth = pair ? gap / 2f + wide / 2f : Mathf.Max(size.X, size.Z * 0.8f) / 2f;
        var flags = (report.Fails.Count > 0 ? $"   FAIL {report.Fails.Count}" : "") + (report.Warns.Count > 0 ? $"   warn {report.Warns.Count}" : "");
        var caption = $"{id}   {report.Triangles} tris{(report.Bones > 0 ? $", {report.Bones} bones" : "")}{flags}";
        var tile = await Grab(Fit(focus, halfWidth, size.Y, isUnit ? wide : size.Z), Tile, caption, 44, isUnit ? 5 : 3);

        // ---- inset: default game zoom, pixels 1:1
        var gameFocus = new Vector3(pair ? bluePos.X : focus.X, centreY, focus.Z);
        var inset = await GrabGameZoom(gameFocus, wide, size.Y, size.Z);
        Frame(inset, new Color(1f, 1f, 1f));
        tile.BlitRect(inset, new Rect2I(Vector2I.Zero, inset.GetSize()), new Vector2I(Tile.X - inset.GetWidth() - 6, 6));
        entry.Tile = tile;
        Screenshot.SaveImage(tile, $"{_out}/assets/{ModelLibrary.Folder(kind)}/{id}.png");
        red?.QueueFree();

        // ---- clips
        if (player != null)
        {
            if (isUnit) await UnitClips(entry, blue, player, handle, stage, bounds);
            else await PropClips(entry, blue, player, stage, bounds);
            if (entry.ClipRows.Count > 0)
                Screenshot.SaveImage(Stack(entry.ClipRows), $"{_out}/assets/{ModelLibrary.Folder(kind)}/{id}_clips.png");
        }

        if (handle >= 0) _instanced.Remove(handle);
        blue.QueueFree();
        await Screenshot.Frames(this, 1);
    }

    /// <summary>Units: every clip at five moments, node renderer (blue) next to the instanced one (red).</summary>
    private async Task UnitClips(Entry entry, Node3D node, AnimationPlayer player, int handle, Vector3 stage, Aabb bounds)
    {
        var meta = ModelLibrary.MetaOf(ModelKind.Unit, entry.Id);
        var reach = Mathf.Max(Mathf.Max(bounds.Size.X, bounds.Size.Z), bounds.Size.Y);
        var gap = Mathf.Max(bounds.Size.X, bounds.Size.Z) * 1.2f + 0.3f;
        const float yaw = 0.7f;
        node.Position = stage + new Vector3(-gap / 2f, 0f, 0f);
        node.Rotation = new Vector3(0f, yaw, 0f);
        _instanced.SetTransform(handle, stage + new Vector3(gap / 2f, 0f, 0f), yaw);
        var shot = Fit(stage + new Vector3(0f, bounds.Size.Y * 0.4f, 0f), gap / 2f + reach * 0.55f, bounds.Size.Y, reach * 0.8f, CompareFov);
        var hitTiles = new List<Image>();

        foreach (var full in ViewerMode.OrderedAnimations(player))
        {
            var clip = ModelLibrary.BaseName(full);
            var anim = player.GetAnimation(full);
            var length = (float)anim.Length;
            var info = meta?.Animation(clip);
            var times = Moments(length, anim.LoopMode != Animation.LoopModeEnum.None, info?.HitSeconds ?? -1f);
            var tiles = new List<Image>();
            for (var i = 0; i < times.Length; i++)
            {
                var t = times[i];
                ViewerMode.Pose(player, full, t);
                _instanced.Play(handle, clip, 0f, true);
                _instanced.SetAnimationTime(handle, t);
                var mark = info is { HitSeconds: >= 0f } ? (i == 2 ? " before hit" : i == 3 ? " after hit" : "") : "";
                var label = i == 0 ? $"{entry.Id}  {clip}  {F(t)} s  (node | instanced)" : $"{clip}  {F(t)} / {F(length)} s{mark}";
                tiles.Add(await Grab(shot, ClipTile, label, 60, 5));
                // The frames around the hit once more, large: nocked projectiles must vanish here.
                if (mark.Length > 0)
                    hitTiles.Add(await Grab(shot, HitTile, $"{entry.Id}  {clip}  {F(t)} s{mark}  (node | instanced)", 30, 2));
            }
            entry.ClipRows.Add(Sheet(tiles, ClipColumns, ClipTile));
        }
        if (hitTiles.Count > 0)
            Screenshot.SaveImage(Sheet(hitTiles, 2, HitTile), $"{_out}/assets/{ModelLibrary.Folder(entry.Kind)}/{entry.Id}_hit.png");
        ViewerMode.Pose(player, player.HasAnimation(UnitAnim.Idle) ? UnitAnim.Idle : ViewerMode.OrderedAnimations(player)[0], 0f);
    }

    /// <summary>Buildings and rigged props: work loops, the construction scrub, stored goods.</summary>
    private async Task PropClips(Entry entry, Node3D node, AnimationPlayer player, Vector3 stage, Aabb bounds)
    {
        var meta = ModelLibrary.MetaOf(entry.Kind, entry.Id);
        var size = bounds.Size;
        node.Position = stage;
        var shot = Fit(stage + new Vector3(bounds.GetCenter().X, bounds.GetCenter().Y, bounds.GetCenter().Z),
            Mathf.Max(size.X, size.Z * 0.8f) / 2f * 1.1f, size.Y * 1.1f, size.Z);

        foreach (var full in ViewerMode.OrderedAnimations(player))
        {
            var clip = ModelLibrary.BaseName(full);
            var anim = player.GetAnimation(full);
            var length = (float)anim.Length;
            var tiles = new List<Image>();

            if (clip == BuildingAnim.Build && entry.Kind == ModelKind.Building && SiteOf(entry.Id, out var race, out var cells))
            {
                // The real path: BuildingView picks the site from the theme and scrubs it.
                node.Visible = false;
                var view = BuildingView.Create("acceptance_site", race, Team.Blue, new Vector2I(cells, cells), _layout.CellSize);
                view.ConstructionAudible = false;
                _main.World.AddChild(view);
                view.Position = stage;
                for (var i = 0; i < ClipColumns; i++)
                {
                    var progress = i / (float)(ClipColumns - 1);
                    view.Apply(new BuildingViewState(BuildingStage.Construction, progress), instant: true);
                    var label = i == 0
                        ? $"{entry.Id}  build scrubbed by BuildingView{(view.ModelId == entry.Id ? "" : $"  (SHOWS {view.ModelId})")}  0 %"
                        : $"progress {progress * 100f:0} %";
                    tiles.Add(await Grab(shot, ClipTile, label, 60));
                }
                view.QueueFree();
                node.Visible = true;
            }
            else
            {
                var loops = anim.LoopMode != Animation.LoopModeEnum.None;
                for (var i = 0; i < ClipColumns; i++)
                {
                    var t = loops ? length * i / ClipColumns : Mathf.Min(length * i / (ClipColumns - 1), length - 0.001f);
                    ViewerMode.Pose(player, full, t);
                    var label = i == 0 ? $"{entry.Id}  {clip}  {F(t)} / {F(length)} s  ({(loops ? "loop" : "once")})" : $"{clip}  {F(t)} s";
                    tiles.Add(await Grab(shot, ClipTile, label, 60));
                }
            }
            entry.ClipRows.Add(Sheet(tiles, ClipColumns, ClipTile));
        }

        if (meta != null && meta.StoreBones.Length > 0 && entry.Kind == ModelKind.Building)
        {
            node.Visible = false;
            var cells = CellsOf(entry.Id, meta);
            var view = BuildingView.Create(entry.Id, meta.Race, Team.Blue, cells, _layout.CellSize);
            view.ConstructionAudible = false;
            _main.World.AddChild(view);
            view.Position = stage;
            var tiles = new List<Image>();
            var counts = new[] { 0, 1, 2, meta.StoreBones.Length - 2, meta.StoreBones.Length };
            for (var i = 0; i < counts.Length; i++)
            {
                view.Apply(new BuildingViewState(BuildingStage.Complete, 1f, false, counts[i]), instant: true);
                tiles.Add(await Grab(shot, ClipTile, i == 0 ? $"{entry.Id}  stored 0 of {meta.StoreBones.Length} (BuildingView)" : $"stored {counts[i]}", 60));
            }
            entry.ClipRows.Add(Sheet(tiles, ClipColumns, ClipTile));
            view.QueueFree();
            node.Visible = true;
        }
    }

    /// <summary>Footprint in cells: from game data, else from the sidecar's footprint in metres.</summary>
    private Vector2I CellsOf(string id, ModelMeta? meta)
    {
        if (_layout.HasFootprint(id)) return _layout.FootprintCells(id);
        if (meta == null || meta.Footprint == Vector2.Zero) return new Vector2I(2, 2);
        return new Vector2I(Mathf.Max(1, Mathf.RoundToInt(meta.Footprint.X / _layout.CellSize)),
            Mathf.Max(1, Mathf.RoundToInt(meta.Footprint.Y / _layout.CellSize)));
    }

    /// <summary>Is this model a construction site of some race theme, and for which footprint?</summary>
    private static bool SiteOf(string id, out string race, out int cells)
    {
        foreach (var name in RaceTheme.Races)
        {
            var theme = RaceTheme.For(name);
            for (var n = 1; n <= 8; n++)
            {
                if (theme.ConstructionModel(n) != id) continue;
                race = name;
                cells = n;
                return true;
            }
        }
        race = "";
        cells = 0;
        return false;
    }

    /// <summary>Five moments of a clip. Clips with a hit time show the frames around it (hidden projectiles).</summary>
    private static float[] Moments(float length, bool loops, float hit)
    {
        const float frame = 1f / 30f;
        var end = Mathf.Max(length - 0.001f, 0f);
        if (hit >= 0f && hit <= length)
            return new[] { 0f, hit * 0.5f, Mathf.Max(hit - 2f * frame, 0f), Mathf.Min(hit + frame, end), end };
        if (loops) return new[] { 0f, length * 0.2f, length * 0.4f, length * 0.6f, length * 0.8f };
        return new[] { 0f, length * 0.25f, length * 0.5f, length * 0.75f, end };
    }

    // ------------------------------------------------------------------ building view pages

    /// <summary>Every building that grows: sapling (left) next to mature (right), through BuildingView.</summary>
    private async Task GrowthPage()
    {
        var tiles = new List<Image>();
        foreach (var id in ModelLibrary.List(ModelKind.Building))
        {
            var meta = ModelLibrary.MetaOf(ModelKind.Building, id);
            var sapling = meta?.SaplingId.Length > 0 ? meta!.SaplingId : $"{id}_sapling";
            if (!ModelLibrary.Exists(ModelKind.Building, sapling)) continue;
            var cells = CellsOf(id, meta);
            var race = meta?.Race ?? "";
            var width = cells.X * _layout.CellSize;
            var views = new List<BuildingView>();
            foreach (var (stage, x) in new[] { (BuildingStage.Sapling, -0.6f), (BuildingStage.Complete, 0.6f) })
            {
                var view = BuildingView.Create(id, race, Team.Blue, cells, _layout.CellSize);
                view.ConstructionAudible = false;
                _main.World.AddChild(view);
                view.Position = _yard + new Vector3(x * width, 0f, 0f);
                view.Apply(new BuildingViewState(stage, 1f, false), instant: true);
                views.Add(view);
            }
            var height = Mathf.Max(meta?.Height ?? 4f, 2f);
            var note = views[0].ModelId == sapling ? "" : "  (NO SAPLING MODEL SHOWN)";
            tiles.Add(await Grab(Fit(_yard + new Vector3(0f, height / 2f, 0f), width * 1.15f, height, width), Tile,
                $"{id}: sapling | mature{note}", 44));
            foreach (var view in views) view.QueueFree();
            await Screenshot.Frames(this, 1);
        }
        if (tiles.Count > 0) Screenshot.SaveImage(Sheet(tiles, 3, Tile), $"{_out}/pages/growth.png");
    }

    /// <summary>The transitions of BuildingView in real time: the pop of a stage change, debris of a destruction.</summary>
    private async Task TransitionsPage()
    {
        var rows = new List<Image>();
        var cases = new List<(string Id, string Race, BuildingStage From, BuildingStage To)>();
        foreach (var race in _layout.Races)
        {
            var theme = RaceTheme.For(race);
            string? pick = null;
            foreach (var id in ModelLibrary.List(ModelKind.Building))
            {
                var meta = ModelLibrary.MetaOf(ModelKind.Building, id);
                if (meta == null || meta.Race != race || meta.State.Length > 0 || id.EndsWith("_sapling") || id.EndsWith("_castle")) continue;
                if (theme.Matures && !ModelLibrary.Exists(ModelKind.Building, $"{id}_sapling")) continue;
                pick = id;
                break;
            }
            if (pick == null) continue;
            cases.Add((pick, race, BuildingStage.Construction, theme.Matures ? BuildingStage.Sapling : BuildingStage.Complete));
            if (theme.Matures) cases.Add((pick, race, BuildingStage.Sapling, BuildingStage.Complete));
            cases.Add((pick, race, BuildingStage.Complete, BuildingStage.Ruin));
        }
        var times = new[] { 0.06f, 0.16f, 0.32f, 0.7f, 1.6f };
        foreach (var c in cases)
        {
            var cells = CellsOf(c.Id, ModelLibrary.MetaOf(ModelKind.Building, c.Id));
            var width = cells.X * _layout.CellSize;
            var view = BuildingView.Create(c.Id, c.Race, Team.Blue, cells, _layout.CellSize);
            view.ConstructionAudible = false;
            _main.World.AddChild(view);
            view.Position = _yard;
            view.Apply(new BuildingViewState(c.From, 1f, false), instant: true);
            var shot = Fit(_yard + new Vector3(0f, 1.5f, 0f), width * 1.05f, 4.2f, width * 1.15f);
            _rig.ShadowRangeOverride = shot.Distance * 3f;
            _rig.Snap(shot);
            await Screenshot.Frames(this, 4);
            view.Apply(new BuildingViewState(c.To, 1f, false));
            var start = Time.GetTicksMsec();
            var tiles = new List<Image>();
            for (var i = 0; i < times.Length; i++)
            {
                SetCaption(i == 0 ? $"{c.Id}  {c.From} > {c.To}  +{F(times[i])} s" : $"+{F(times[i])} s", 60);
                while (Time.GetTicksMsec() - start < times[i] * 1000f) await Screenshot.Frames(this, 1);
                tiles.Add(Crop(await Screenshot.Grab(this), ClipTile));
            }
            rows.Add(Sheet(tiles, ClipColumns, ClipTile));
            view.QueueFree();
            await Screenshot.Frames(this, 1);
        }
        if (rows.Count > 0) Screenshot.SaveImage(Stack(rows), $"{_out}/pages/transitions.png");
    }

    // ------------------------------------------------------------------ camera and images

    /// <summary>A shot from the game camera's angle that fits a box of the given size around <paramref name="centre"/>.</summary>
    private static CameraShot Fit(Vector3 centre, float halfWidth, float height, float depth, float lens = CloseFov)
    {
        var tan = Mathf.Tan(Mathf.DegToRad(lens / 2f));
        var pitch = Mathf.DegToRad(ClosePitch);
        var halfV = (height * Mathf.Cos(pitch) + depth * Mathf.Sin(pitch)) / 2f;
        var distance = Mathf.Max(halfWidth * 1.12f / (tan * 4f / 3f), halfV * 1.32f / tan);
        distance = Mathf.Max(distance, 0.3f);
        // Tiny things: stay outside the near plane and narrow the lens instead.
        const float nearest = 3f;
        if (distance >= nearest) return new CameraShot(centre, distance, 0f, ClosePitch, lens);
        var fov = Mathf.RadToDeg(2f * Mathf.Atan(tan * distance / nearest));
        return new CameraShot(centre, nearest, 0f, ClosePitch, fov);
    }

    private async Task<Image> Grab(CameraShot shot, Vector2I size, string caption, int fontSize, int settle = 3)
    {
        // The shadow map only has to cover what the lens sees.
        var lens = float.IsNaN(shot.Fov) ? CloseFov : shot.Fov;
        _rig.ShadowRangeOverride = Mathf.Max(shot.Distance * 3f * lens / CloseFov, 12f);
        _rig.Snap(shot);
        SetCaption(caption, fontSize);
        await Screenshot.Frames(this, settle);
        return Crop(await Screenshot.Grab(this), size);
    }

    /// <summary>The middle 4:3 part of a frame, scaled to a tile.</summary>
    private static Image Crop(Image frame, Vector2I size)
    {
        frame.Convert(Image.Format.Rgb8);
        var h = frame.GetHeight();
        var w = Mathf.Min(frame.GetWidth(), h * size.X / size.Y);
        var region = frame.GetRegion(new Rect2I((frame.GetWidth() - w) / 2, 0, w, h));
        region.Resize(size.X, size.Y, Image.Interpolation.Lanczos);
        return region;
    }

    /// <summary>The asset as the player sees it at the default zoom, cut out at true pixel size.</summary>
    private async Task<Image> GrabGameZoom(Vector3 focus, float wide, float height, float depth)
    {
        _rig.ShadowRangeOverride = 0f;
        _rig.Snap(new CameraShot(focus, _rig.DefaultDistance));
        SetCaption("", 0);
        await Screenshot.Frames(this, 3);
        var frame = await Screenshot.Grab(this);
        frame.Convert(Image.Format.Rgb8);
        var pixelsPerMetre = frame.GetHeight() / (2f * _rig.DefaultDistance * Mathf.Tan(Mathf.DegToRad(_rig.Fov / 2f)));
        // Large models are cut off rather than allowed to cover the close-up.
        var w = Mathf.Clamp((int)(wide * pixelsPerMetre * 1.3f), 110, 170);
        var h = Mathf.Clamp((int)((height * 0.68f + depth * 0.74f) * pixelsPerMetre * 1.3f), 84, 170);
        return frame.GetRegion(new Rect2I((frame.GetWidth() - w) / 2, (frame.GetHeight() - h) / 2, w, h));
    }

    private void SetCaption(string text, int fontSize)
    {
        if (text.Length == 0)
        {
            _main.Ui.SetCaption("");
            return;
        }
        // The tile is the middle 4:3 of the frame; keep the caption inside it.
        var ui = GetViewport().GetVisibleRect().Size;
        var left = (ui.X - ui.Y * 4f / 3f) / 2f;
        _main.Ui.SetCaption(text, fontSize, new Vector2(Mathf.Max(left, 0f) + 12f, ui.Y - 10f));
    }

    private static void Frame(Image image, Color colour)
    {
        var w = image.GetWidth();
        var h = image.GetHeight();
        image.FillRect(new Rect2I(0, 0, w, 2), colour);
        image.FillRect(new Rect2I(0, h - 2, w, 2), colour);
        image.FillRect(new Rect2I(0, 0, 2, h), colour);
        image.FillRect(new Rect2I(w - 2, 0, 2, h), colour);
    }

    private static Image Sheet(List<Image> tiles, int columns, Vector2I tileSize)
    {
        var rows = (tiles.Count + columns - 1) / columns;
        var sheet = Image.CreateEmpty(columns * tileSize.X, rows * tileSize.Y, false, Image.Format.Rgb8);
        sheet.Fill(new Color(0.11f, 0.11f, 0.12f));
        for (var i = 0; i < tiles.Count; i++)
        {
            var tile = tiles[i];
            if (tile.GetSize() != tileSize)
            {
                tile = (Image)tile.Duplicate();
                tile.Resize(tileSize.X, tileSize.Y, Image.Interpolation.Lanczos);
            }
            sheet.BlitRect(tile, new Rect2I(Vector2I.Zero, tileSize), new Vector2I(i % columns * tileSize.X, i / columns * tileSize.Y));
        }
        return sheet;
    }

    /// <summary>Rows of equal width below each other.</summary>
    private static Image Stack(List<Image> rows)
    {
        var height = 0;
        var width = 0;
        foreach (var row in rows)
        {
            height += row.GetHeight();
            width = Mathf.Max(width, row.GetWidth());
        }
        var image = Image.CreateEmpty(width, height, false, Image.Format.Rgb8);
        var y = 0;
        foreach (var row in rows)
        {
            image.BlitRect(row, new Rect2I(Vector2I.Zero, row.GetSize()), new Vector2I(0, y));
            y += row.GetHeight();
        }
        return image;
    }

    // ------------------------------------------------------------------ output

    private void SavePages()
    {
        foreach (var kind in new[] { ModelKind.Unit, ModelKind.Building, ModelKind.Env, ModelKind.Projectile })
        {
            var small = kind is ModelKind.Env or ModelKind.Projectile;
            var columns = small ? 4 : 3;
            var perPage = columns * columns;
            var tiles = new List<Image>();
            var rows = new List<Image>();
            foreach (var entry in _entries)
            {
                if (entry.Kind != kind) continue;
                if (entry.Tile != null) tiles.Add(entry.Tile);
                if (kind != ModelKind.Unit) rows.AddRange(entry.ClipRows);
            }
            var folder = ModelLibrary.Folder(kind);
            for (var page = 0; page * perPage < tiles.Count; page++)
            {
                var part = tiles.GetRange(page * perPage, Mathf.Min(perPage, tiles.Count - page * perPage));
                Screenshot.SaveImage(Sheet(part, columns, small ? SmallTile : Tile), $"{_out}/pages/{folder}_{page + 1:00}.png");
            }
            // Unit clip sheets are one image per unit already (assets/units/<id>_clips.png).
            const int rowsPerPage = 5;
            for (var page = 0; page * rowsPerPage < rows.Count; page++)
            {
                var part = rows.GetRange(page * rowsPerPage, Mathf.Min(rowsPerPage, rows.Count - page * rowsPerPage));
                Screenshot.SaveImage(Stack(part), $"{_out}/pages/clips_{folder}_{page + 1:00}.png");
            }
        }
    }

    private void SaveText()
    {
        var reports = new StringBuilder();
        var summary = new StringBuilder();
        int fails = 0, warns = 0, flagged = 0;
        var clean = new List<string>();
        var body = new StringBuilder();
        foreach (var entry in _entries)
        {
            var r = entry.Report;
            if (r == null) continue;
            reports.AppendLine(r.Text);
            fails += r.Fails.Count;
            warns += r.Warns.Count;
            if (r.Fails.Count == 0 && r.Warns.Count == 0)
            {
                clean.Add(entry.Id);
                continue;
            }
            flagged++;
            body.AppendLine($"{ModelLibrary.Folder(entry.Kind)}/{entry.Id}");
            foreach (var f in r.Fails) body.AppendLine($"  [fail] {f}");
            foreach (var w in r.Warns) body.AppendLine($"  [warn] {w}");
        }
        summary.AppendLine("Lane Wars - in-engine asset acceptance (contract checks only; looks are judged on the pages)");
        summary.AppendLine($"Godot {Engine.GetVersionInfo()["string"]}, {Time.GetDatetimeStringFromSystem(false, true)}");
        summary.AppendLine($"{_entries.Count} models, {fails} fail, {warns} warn, {flagged} models flagged, {clean.Count} clean");
        summary.AppendLine();
        summary.Append(body);
        summary.AppendLine();
        summary.AppendLine("clean: " + string.Join(", ", clean));
        ViewerMode.WriteText($"{_out}/summary.txt", summary.ToString());
        ViewerMode.WriteText($"{_out}/reports.txt", reports.ToString());
        GD.Print(summary.ToString());
    }

    private static string F(float seconds) => seconds.ToString("0.00", CultureInfo.InvariantCulture);
}
