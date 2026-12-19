using System;
using System.Collections.Generic;
using Godot;
using LaneWars.App;
using LaneWars.Cameras;
using LaneWars.Render;
using LaneWars.Sim;
using LaneWars.World;

namespace LaneWars.Game;

/// <summary>
/// The player's hands in the world: choosing a building, moving its ghost over the build grid,
/// placing it, selecting buildings and buying upgrades. Mouse and keys arrive in
/// <see cref="_UnhandledInput"/> (clicks on the HUD never get here) and are turned into the
/// public methods below; the HUD buttons and the playtest bot call the same methods, so there
/// is one path for every way of giving an order.
/// </summary>
public sealed partial class PlacementController : Node
{
    private MatchRunner _runner = null!;
    private MatchView _view = null!;
    private Battlefield _field = null!;
    private StrategyCamera _rig = null!;
    private GroundMarks _marks = null!;
    private Node3D _ghostRoot = null!;
    private Node3D? _ghost;
    private string _ghostId = "";
    private Vector2 _cursor;
    private bool _hasCursor;
    private Cell _cell;
    private CommandResult _hover = CommandResult.OutsideBuildZone;
    private readonly List<Key> _hotkeys = new();

    private static readonly Color Valid = new("7fe06a");
    private static readonly Color Unaffordable = new("f0c24a");
    private static readonly Color Invalid = new("f0584a");
    private static readonly Color RangeColor = new(0.95f, 0.82f, 0.45f, 0.9f);
    private static readonly Color LinkColor = new(0.55f, 0.92f, 0.5f, 0.9f);
    private static readonly Color LinkDim = new(0.55f, 0.92f, 0.5f, 0.45f);

    /// <summary>The side that gives orders here.</summary>
    public int Player { get; private set; }
    /// <summary>False while a menu is open or nobody plays (autoplay).</summary>
    public bool Enabled { get; set; }
    /// <summary>The building being placed, or null.</summary>
    public BuildingDef? Placing { get; private set; }
    /// <summary>Entity id of the selected building, 0 if none.</summary>
    public int SelectedId { get; private set; }
    /// <summary>The cell under the ghost and what the simulation says about it.</summary>
    public Cell HoverCell => _cell;
    public CommandResult HoverResult => _hover;

    public event Action<BuildingDef?>? PlacingChanged;
    public event Action<int>? SelectionChanged;
    /// <summary>An order could not be given; the reason is for the message line and the error sound.</summary>
    public event Action<CommandResult>? Refused;
    public event Action<BuildingDef>? Placed;
    public event Action<UpgradeDef>? UpgradeBought;
    /// <summary>Escape with nothing to cancel: the pause menu's cue.</summary>
    public event Action? EscapePressed;
    /// <summary>A build hotkey: index into the race's build menu.</summary>
    public event Action<int>? HotkeyPressed;

    public void Setup(MatchRunner runner, MatchView view, Battlefield field, StrategyCamera rig)
    {
        Name = "Placement";
        _runner = runner;
        _view = view;
        _field = field;
        _rig = rig;
        _marks = new GroundMarks();
        view.AddChild(_marks);
        _ghostRoot = new Node3D { Name = "Ghost" };
        view.AddChild(_ghostRoot);

        var keys = ClientConfig.Section("build_hotkeys");
        if (keys.ValueKind == System.Text.Json.JsonValueKind.Array)
            foreach (var k in keys.EnumerateArray())
            {
                var key = OS.FindKeycodeFromString(k.GetString() ?? "");
                if (key != Key.None) _hotkeys.Add(key);
            }
        if (_hotkeys.Count == 0)
            _hotkeys.AddRange(new[] { Key.Key1, Key.Key2, Key.Key3, Key.Key4, Key.Key5, Key.Key6, Key.Key7, Key.Key8, Key.Key9, Key.Key0 });
    }

    /// <summary>Text of the hotkey for the n-th entry of the build menu, or "" if it has none.</summary>
    public string HotkeyLabel(int index) => index >= 0 && index < _hotkeys.Count ? OS.GetKeycodeString(_hotkeys[index]) : "";

    public void SetPlayer(int player)
    {
        Player = player;
        Reset();
    }

    /// <summary>Drops ghost and selection (round end, menus).</summary>
    public void Reset()
    {
        if (Placing != null) Cancel();
        if (SelectedId != 0) Select(0);
    }

    private Match? Match => _runner.Running ? _runner.Match : null;

    // ------------------------------------------------------------------ orders

    /// <summary>Whether the player can pay for a building right now; the reason if not.</summary>
    public CommandResult CanAfford(BuildingDef def)
    {
        var match = Match;
        if (match == null || match.Phase != MatchPhase.Playing) return CommandResult.RoundNotRunning;
        var player = match.Players[Player];
        if (player.Gold < player.GetGoldCost(def)) return CommandResult.NotEnoughGold;
        if (player.Special < def.SpecialCost) return CommandResult.NotEnoughSpecialResource;
        return CommandResult.Ok;
    }

    /// <summary>
    /// Starts placing a building: its ghost follows the cursor until it is placed or cancelled.
    /// A building that cannot be paid is refused, unless <paramref name="evenIfUnaffordable"/>
    /// (the screenshot tour shows the preview of any building).
    /// </summary>
    public CommandResult BeginPlacement(BuildingDef def, bool evenIfUnaffordable = false)
    {
        var afford = CanAfford(def);
        if (afford != CommandResult.Ok && !(evenIfUnaffordable && afford != CommandResult.RoundNotRunning))
        {
            Refused?.Invoke(afford);
            return afford;
        }
        if (SelectedId != 0) Select(0);
        Placing = def;
        _field.SetGridVisible(Player, true);
        ShowGhost(def);
        if (_hasCursor) Hover(_cursor);
        else HoverWorld(_rig.Focus);
        PlacingChanged?.Invoke(def);
        return CommandResult.Ok;
    }

    public void Cancel()
    {
        if (Placing == null) return;
        Placing = null;
        _field.SetGridVisible(Player, false);
        _field.SetPlacementPreview(null, Colors.White);
        HideGhost();
        PlacingChanged?.Invoke(null);
    }

    /// <summary>Moves the ghost to the cell under a screen position.</summary>
    public void Hover(Vector2 screen)
    {
        _cursor = screen;
        _hasCursor = true;
        if (Placing != null && _rig.GroundUnder(screen, out var point)) HoverWorld(point);
    }

    /// <summary>Moves the ghost so that its footprint is centred as near as the grid allows to a point on the ground.</summary>
    public void HoverWorld(Vector3 point)
    {
        var match = Match;
        if (Placing == null || match == null) return;
        var map = match.Data.Map;
        var cell = map.WorldToFootprintCell(Player, Mathf.RoundToInt(point.X * 1000f), Mathf.RoundToInt(point.Z * 1000f), Placing.FootprintW, Placing.FootprintH);
        var result = match.CanPlace(Player, Placing, cell);
        if (cell != _cell && result is CommandResult.Ok or CommandResult.NotEnoughGold or CommandResult.NotEnoughSpecialResource) Sfx("placement_snap");
        _cell = cell;
        _hover = result;
    }

    /// <summary>Places the building at the ghost's cell. With <paramref name="keepPlacing"/> the ghost stays for the next one.</summary>
    public CommandResult Confirm(bool keepPlacing = false)
    {
        var match = Match;
        if (Placing == null || match == null) return CommandResult.UnknownCommand;
        var def = Placing;
        var result = _runner.Submit(new PlaceBuildingCommand(Player, def.Id, _cell));
        if (result != CommandResult.Ok)
        {
            _hover = result;
            Refused?.Invoke(result);
            return result;
        }
        Sfx("purchase");
        Placed?.Invoke(def);
        // The order applies in the next tick; until then the cell still looks free.
        _hover = CommandResult.CellOccupied;
        if (!keepPlacing) Cancel();
        return result;
    }

    public void Select(int buildingId)
    {
        if (buildingId == SelectedId) return;
        SelectedId = buildingId;
        SelectionChanged?.Invoke(buildingId);
    }

    /// <summary>A click in the world with nothing in hand: selects the building under it, or nothing.</summary>
    public void ClickWorld(Vector2 screen)
    {
        var camera = _rig.Camera;
        var slot = _view.PickBuilding(camera.ProjectRayOrigin(screen), camera.ProjectRayNormal(screen));
        Select(slot?.Id ?? 0);
        if (slot != null) Sfx("button_click");
    }

    /// <summary>Buys an upgrade at the selected building.</summary>
    public CommandResult BuyUpgrade(UpgradeDef upgrade)
    {
        if (SelectedId == 0) return CommandResult.UnknownBuilding;
        var result = _runner.Submit(new UpgradeBuildingCommand(Player, SelectedId, upgrade.Id));
        if (result != CommandResult.Ok) Refused?.Invoke(result);
        else
        {
            Sfx("purchase");
            UpgradeBought?.Invoke(upgrade);
        }
        return result;
    }

    public static void Sfx(string eventName)
    {
        var audio = Main.Instance.Audio;
        var id = audio.EventSound(eventName);
        if (id.Length > 0) audio.Play(id);
    }

    // ------------------------------------------------------------------ input

    public override void _UnhandledInput(InputEvent e)
    {
        if (!Enabled || Match == null) return;
        switch (e)
        {
            case InputEventMouseMotion motion:
                Hover(motion.Position);
                break;
            case InputEventMouseButton { Pressed: true } button:
                if (button.ButtonIndex == MouseButton.Left)
                {
                    if (Placing != null)
                    {
                        Hover(button.Position);
                        Confirm(button.ShiftPressed);
                    }
                    else ClickWorld(button.Position);
                    GetViewport().SetInputAsHandled();
                }
                else if (button.ButtonIndex == MouseButton.Right)
                {
                    if (Placing != null) Cancel();
                    else Select(0);
                    GetViewport().SetInputAsHandled();
                }
                break;
            case InputEventKey { Pressed: true, Echo: false } key:
                if (key.PhysicalKeycode == Key.Escape)
                {
                    if (Placing != null) Cancel();
                    else if (SelectedId != 0) Select(0);
                    else EscapePressed?.Invoke();
                    GetViewport().SetInputAsHandled();
                }
                else if (!key.CtrlPressed && !key.AltPressed)
                {
                    var index = _hotkeys.IndexOf(key.PhysicalKeycode);
                    if (index < 0) break;
                    HotkeyPressed?.Invoke(index);
                    GetViewport().SetInputAsHandled();
                }
                break;
        }
    }

    // ------------------------------------------------------------------ ghost and marks

    private void ShowGhost(BuildingDef def)
    {
        if (_ghost != null && _ghostId == def.Id)
        {
            _ghost.Visible = true;
            return;
        }
        _ghost?.QueueFree();
        _ghostId = def.Id;
        var team = TeamColors.OfPlayer(Player);
        var size = new Vector2(def.FootprintW, def.FootprintH) * Match!.Data.Map.CellSizeMm * 0.001f;
        _ghost = ModelLibrary.Instantiate(ModelKind.Building, def.Id, team) ?? Placeholders.Building(def.Id, team, size);
        foreach (var mesh in TeamColors.FindMeshes(_ghost))
        {
            mesh.Transparency = 0.45f;
            mesh.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        }
        _ghostRoot.AddChild(_ghost);
    }

    private void HideGhost()
    {
        if (_ghost != null) _ghost.Visible = false;
    }

    private static Vector3 Centre(Building b) => MatchView.W(b.X, b.Y);

    public override void _Process(double delta)
    {
        var match = Match;
        _marks.Begin();
        if (match != null && Enabled)
        {
            if (Placing != null) DrawPlacement(match, Placing);
            else if (SelectedId != 0) DrawSelection(match);
        }
        _marks.End();
    }

    private void DrawPlacement(Match match, BuildingDef def)
    {
        var map = match.Data.Map;
        // Re-ask every frame: gold arrives, cells fill up.
        _hover = match.CanPlace(Player, def, _cell);
        var centre = MatchView.W(map.FootprintCenterX(Player, _cell, def.FootprintW), map.FootprintCenterY(_cell, def.FootprintH));
        var size = new Vector2(def.FootprintW, def.FootprintH) * map.CellSizeMm * 0.001f;
        var color = _hover == CommandResult.Ok ? Valid
            : _hover is CommandResult.NotEnoughGold or CommandResult.NotEnoughSpecialResource ? Unaffordable : Invalid;
        if (_ghost != null)
        {
            _ghost.Position = centre;
            _ghost.Visible = true;
        }
        _field.SetPlacementPreview(new Rect2(new Vector2(centre.X, centre.Z) - size / 2f, size), new Color(color, 0.5f));
        _marks.Frame(centre, size, color, 0.14f);

        DrawChains(match, LinkDim);
        if (def.Aura != null)
        {
            _marks.Ring(centre, def.Aura.RadiusMm * 0.001f, RangeColor);
            foreach (var b in match.Buildings)
                if (b.Player == Player && Affects(def.Aura, b.Def) && Within(b, centre, def.Aura.RadiusMm))
                    _marks.Frame(Centre(b), new Vector2(b.HalfWidth, b.HalfHeight) * 0.002f, RangeColor, 0.12f);
        }
        else if (def.Category == BuildingCategory.Military)
        {
            // Where the bread reaches: a military building inside a ring trains faster.
            foreach (var b in match.Buildings)
                if (b.Player == Player && b.Def.Aura != null && Affects(b.Def.Aura, def))
                    _marks.Ring(Centre(b), b.Def.Aura.RadiusMm * 0.001f, b.IsWorking ? RangeColor : new Color(RangeColor, 0.35f), 0.12f, fill: b.IsWorking);
        }
        if (def.Link != null)
        {
            // The supplier this building would draw from.
            _marks.Ring(centre, def.Link.RangeMm * 0.001f, new Color(LinkColor, 0.55f), 0.08f, fill: false);
            Building? best = null;
            var bestDistance = float.MaxValue;
            foreach (var b in match.Buildings)
            {
                if (b.Player != Player || b.Def != def.Link.Requires) continue;
                var d = Centre(b).DistanceTo(centre);
                if (d < bestDistance) { bestDistance = d; best = b; }
            }
            if (best != null)
            {
                var inRange = bestDistance * 1000f <= def.Link.RangeMm;
                _marks.Line(centre, Centre(best), inRange ? LinkColor : Invalid, 0.24f, inRange ? 0f : 0.5f);
            }
        }
        // The buildings this one would supply.
        foreach (var b in match.Buildings)
            if (b.Player == Player && b.Def.Link != null && b.Def.Link.Requires == def && Within(b, centre, b.Def.Link.RangeMm))
                _marks.Line(centre, Centre(b), LinkColor, 0.24f);
    }

    private void DrawSelection(Match match)
    {
        if (!match.Buildings.TryGet(SelectedId, out var b))
        {
            Select(0); // it was destroyed
            return;
        }
        var centre = Centre(b);
        _marks.Frame(centre, new Vector2(b.HalfWidth, b.HalfHeight) * 0.002f + new Vector2(0.3f, 0.3f), new Color(1f, 0.95f, 0.7f, 0.95f), 0.16f);
        if (b.Def.Aura != null) _marks.Ring(centre, b.Def.Aura.RadiusMm * 0.001f, b.IsWorking ? RangeColor : new Color(RangeColor, 0.4f));
        if (b.Def.Link != null && !b.IsLinked) _marks.Ring(centre, b.Def.Link.RangeMm * 0.001f, new Color(Invalid, 0.6f), 0.08f, fill: false);
        if (b.Player == Player && (b.Def.Link != null || b.Def.Aura != null || IsSupplier(match, b.Def))) DrawChains(match, LinkColor);
    }

    private static bool IsSupplier(Match match, BuildingDef def)
    {
        foreach (var other in match.Data.Buildings)
            if (other.Link?.Requires == def) return true;
        return false;
    }

    /// <summary>Lines along the working supply links of the player's buildings.</summary>
    private void DrawChains(Match match, Color color)
    {
        foreach (var b in match.Buildings)
        {
            if (b.Player != Player || b.Def.Link == null || b.SupplierId == 0) continue;
            if (match.Buildings.TryGet(b.SupplierId, out var supplier)) _marks.Line(Centre(supplier), Centre(b), color, 0.2f);
        }
    }

    private static bool Affects(AuraDef aura, BuildingDef def)
        => aura.Affects == AuraTargets.All || def.Category == BuildingCategory.Military;

    private static bool Within(Building b, Vector3 centre, int rangeMm) => Centre(b).DistanceTo(centre) * 1000f <= rangeMm;
}
