using System;
using System.Collections.Generic;
using Godot;
using LaneWars.App;
using LaneWars.Cameras;
using LaneWars.Render;
using LaneWars.Sim;
using LaneWars.Ui;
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
    private static readonly Color AttackRangeColor = new(1f, 0.62f, 0.3f, 0.8f);
    private static readonly Color PowerColor = new(1f, 0.72f, 0.25f, 0.85f);
    private static readonly Color LinkDim = new(0.55f, 0.92f, 0.5f, 0.45f);
    private static readonly Color LinkFaint = new(0.55f, 0.92f, 0.5f, 0.28f);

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
    /// <summary>The demolish key (Delete) with a building selected.</summary>
    public event Action? DemolishPressed;
    /// <summary>The Last Resort key.</summary>
    public event Action? PowerPressed;
    /// <summary>Aiming the Last Resort strike started (true) or ended.</summary>
    public event Action<bool>? TargetingChanged;
    /// <summary>A power could not be used; the text key of the reason.</summary>
    public event Action<string>? PowerRefused;

    /// <summary>True while the player aims the Last Resort strike: a circle follows the cursor.</summary>
    public bool Targeting { get; private set; }
    /// <summary>Where the strike would land, and whether it may be called there now.</summary>
    public Vector3 TargetPoint { get; private set; }
    public bool TargetValid { get; private set; }
    private Key _demolishKey = Key.Delete, _powerKey = Key.R;
    public string PowerKeyLabel => OS.GetKeycodeString(_powerKey);
    public string DemolishKeyLabel => OS.GetKeycodeString(_demolishKey);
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
        var keys2 = ClientConfig.Section("hotkeys");
        if (keys2.ValueKind == System.Text.Json.JsonValueKind.Object)
        {
            if (keys2.TryGetProperty("demolish", out var d) && OS.FindKeycodeFromString(d.GetString() ?? "") is var dk && dk != Key.None) _demolishKey = dk;
            if (keys2.TryGetProperty("last_resort", out var l) && OS.FindKeycodeFromString(l.GetString() ?? "") is var lk && lk != Key.None) _powerKey = lk;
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
        CancelTargeting();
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
        CancelTargeting();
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
        SetNote("", false);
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

    // ------------------------------------------------------------------ last resort

    /// <summary>Starts aiming the Last Resort strike, or says why it cannot be used.</summary>
    public bool BeginTargeting()
    {
        var match = Match;
        if (match == null || !Enabled) return false;
        if (Targeting) { CancelTargeting(); return false; }
        // Everything but the place: charges, cooldown, availability.
        var centre = SimPowers.ZoneRect(match, Player).GetCenter();
        if (!SimPowers.CanTarget(match, Player, new Vector3(centre.X, 0f, centre.Y), out var reason))
        {
            PowerRefused?.Invoke(reason);
            return false;
        }
        if (Placing != null) Cancel();
        if (SelectedId != 0) Select(0);
        Targeting = true;
        Aim(match);
        TargetingChanged?.Invoke(true);
        return true;
    }

    public void CancelTargeting()
    {
        if (!Targeting) return;
        Targeting = false;
        TargetingChanged?.Invoke(false);
    }

    /// <summary>Calls the strike on the aimed point.</summary>
    public bool FireTargeting()
    {
        var match = Match;
        if (!Targeting || match == null) return false;
        Aim(match);
        if (!SimPowers.UseLastResort(_runner, Player, TargetPoint, out var reason))
        {
            PowerRefused?.Invoke(reason);
            return false;
        }
        Sfx("purchase");
        CancelTargeting();
        return true;
    }

    /// <summary>The point under the cursor, held inside the player's own build zone.</summary>
    private void Aim(Match match)
    {
        var point = _hasCursor && _rig.GroundUnder(_cursor, out var ground) ? ground : _rig.Focus;
        var zone = SimPowers.ZoneRect(match, Player);
        point = new Vector3(Mathf.Clamp(point.X, zone.Position.X, zone.End.X), 0f, Mathf.Clamp(point.Z, zone.Position.Y, zone.End.Y));
        TargetPoint = point;
        TargetValid = SimPowers.CanTarget(match, Player, point, out _);
    }

    private void DrawTargeting(Match match)
    {
        Aim(match);
        var zone = SimPowers.ZoneRect(match, Player);
        var middle = zone.GetCenter();
        _marks.Frame(new Vector3(middle.X, 0f, middle.Y), zone.Size, new Color(PowerColor, 0.5f), 0.2f);
        var color = TargetValid ? PowerColor : Invalid;
        _marks.Ring(TargetPoint, SimPowers.RadiusMm(match) * 0.001f, color, 0.35f);
        _marks.Ring(TargetPoint, 0.6f, color, 0.3f);
    }

    /// <summary>Warning rings of strikes that are on their way, either side's: the ring fills from the rim as the time runs out.</summary>
    private void DrawStrikes()
    {
        foreach (var strike in _view.Strikes)
        {
            var left = 1f - Mathf.Clamp(strike.Age / strike.Warning, 0f, 1f);
            var pulse = 0.65f + 0.35f * Mathf.Sin(strike.Age * 22f);
            _marks.Ring(strike.Centre, strike.Radius, new Color(Invalid, 0.9f * pulse), 0.45f);
            _marks.Ring(strike.Centre, Mathf.Max(strike.Radius * left, 0.3f), new Color(PowerColor, 0.9f), 0.3f, fill: false);
        }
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
        if (Targeting)
        {
            switch (e)
            {
                case InputEventMouseMotion aim:
                    Hover(aim.Position);
                    break;
                case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } fire:
                    Hover(fire.Position);
                    FireTargeting();
                    GetViewport().SetInputAsHandled();
                    break;
                case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right }:
                    CancelTargeting();
                    GetViewport().SetInputAsHandled();
                    break;
                case InputEventKey { Pressed: true, Echo: false } stop when stop.PhysicalKeycode == Key.Escape || stop.PhysicalKeycode == _powerKey:
                    CancelTargeting();
                    GetViewport().SetInputAsHandled();
                    break;
            }
            return;
        }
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
                else if (key.PhysicalKeycode == _demolishKey)
                {
                    if (SelectedId != 0) DemolishPressed?.Invoke();
                    GetViewport().SetInputAsHandled();
                }
                else if (key.PhysicalKeycode == _powerKey && !key.CtrlPressed && !key.AltPressed)
                {
                    PowerPressed?.Invoke();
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
        if (match != null) DrawStrikes();
        if (match != null && Placing == null && !(SelectedId != 0 && Enabled)) DrawChainStatus(match);
        if (match != null && Enabled)
        {
            if (Targeting) DrawTargeting(match);
            else if (Placing != null) DrawPlacement(match, Placing);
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
        DrawAttackRange(centre, def.Attack, 1f);
        var x = map.FootprintCenterX(Player, _cell, def.FootprintW);
        var y = map.FootprintCenterY(_cell, def.FootprintH);
        var note = "";
        var noteBad = false;
        if (def.Aura != null)
        {
            // What the bread would reach from here: the ring, and a frame round every building it speeds up.
            _marks.Ring(centre, def.Aura.RadiusMm * 0.001f, RangeColor);
            _covered.Clear();
            var count = Supply.Covered(match, Player, def.Aura, x, y, _covered);
            foreach (var b in _covered)
                _marks.Frame(Centre(b), new Vector2(b.HalfWidth, b.HalfHeight) * 0.002f + new Vector2(0.3f, 0.3f), RangeColor, 0.16f);
            note = count > 0 ? Loc.T("place.aura.covers", count, def.Aura.SpawnSpeedPct - 100) : Loc.T("place.aura.none");
        }
        else if (def.Category == BuildingCategory.Military)
        {
            // Where the bread reaches: a military building inside a ring trains faster.
            foreach (var b in match.Buildings)
                if (b.Player == Player && b.Def.Aura != null && Affects(b.Def.Aura, def))
                    _marks.Ring(Centre(b), b.Def.Aura.RadiusMm * 0.001f, b.IsWorking ? RangeColor : new Color(RangeColor, 0.35f), 0.12f, fill: b.IsWorking);
            if (Supply.Booster(match, Player, def, x, y, out var working) is { } booster)
                note = working ? Loc.T("place.boost.inside", booster.Def.Name, booster.Def.Aura!.SpawnSpeedPct - 100) : Loc.T("place.boost.idle", booster.Def.Name);
            else if (Supply.AnyBooster(match, Player, def) is { } other)
                note = Loc.T("place.boost.outside", other.Def.Name);
        }
        if (def.Link != null)
        {
            // Every building it could draw from gets a frame; the line goes to the one it would use.
            _marks.Ring(centre, def.Link.RangeMm * 0.001f, new Color(LinkColor, 0.55f), 0.08f, fill: false);
            foreach (var b in match.Buildings)
                if (b.Player == Player && b.IsAlive && b.Def == def.Link.Requires)
                    _marks.Frame(Centre(b), new Vector2(b.HalfWidth, b.HalfHeight) * 0.002f + new Vector2(0.3f, 0.3f),
                        Supply.Within(b.X, b.Y, x, y, def.Link.RangeMm) ? LinkColor : new Color(LinkColor, 0.35f), 0.16f);
            var supplier = Supply.Supplier(match, Player, def.Link, x, y, out var inRange);
            if (supplier != null) _marks.Line(centre, Centre(supplier), inRange ? LinkColor : Invalid, 0.24f, inRange ? 0f : 0.5f);
            var range = def.Link.RangeMm / 1000;
            var link = supplier == null ? Loc.T("place.link.none", def.Link.Requires.Name, range)
                : inRange ? Loc.T("place.link.ok", supplier.Def.Name)
                : Loc.T("place.link.far", def.Link.Requires.Name, range);
            // The link decides whether it works at all, so it comes before what the aura would reach.
            noteBad = supplier == null || !inRange;
            note = noteBad || note.Length == 0 ? link : link + "  ·  " + note;
        }
        // The buildings this one would supply.
        var feeds = 0;
        foreach (var b in match.Buildings)
            if (b.Player == Player && b.IsAlive && b.Def.Link != null && b.Def.Link.Requires == def && !b.IsLinked && Within(b, centre, b.Def.Link.RangeMm))
            {
                _marks.Line(centre, Centre(b), LinkColor, 0.24f);
                feeds++;
            }
        if (def.Link == null && def.Aura == null && feeds == 0 && Supply.Next(match.Data, def) is { } next)
        {
            // A Farm: show how close the Mill has to come.
            _marks.Ring(centre, next.Link!.RangeMm * 0.001f, new Color(LinkColor, 0.55f), 0.08f, fill: false);
            note = Loc.T("place.feeds", next.Name, next.Link.RangeMm / 1000);
        }
        SetNote(note, noteBad);
    }

    private readonly System.Collections.Generic.List<Building> _covered = new();

    /// <summary>What placing here would mean for supply and bonuses, in words ("" for nothing to say); the HUD shows it.</summary>
    public string PlacementNote { get; private set; } = "";
    public bool PlacementNoteBad { get; private set; }
    public event System.Action? PlacementNoteChanged;

    private void SetNote(string note, bool bad)
    {
        if (note == PlacementNote && bad == PlacementNoteBad) return;
        PlacementNote = note;
        PlacementNoteBad = bad;
        PlacementNoteChanged?.Invoke();
    }

    /// <summary>
    /// Always on the ground, nothing selected: a faint line along every working supply link of
    /// the viewing player, and for a chain building without supply a dashed red line to the
    /// building it is missing (or its empty link range if there is none to point at).
    /// </summary>
    private void DrawChainStatus(Match match)
    {
        var player = _view.ViewPlayer;
        foreach (var b in match.Buildings)
        {
            if (b.Player != player || !b.IsAlive || b.Def.Link == null) continue;
            if (b.SupplierId != 0 && b.IsLinked)
            {
                if (match.Buildings.TryGet(b.SupplierId, out var supplier)) _marks.Line(Centre(supplier), Centre(b), LinkFaint, 0.14f);
                continue;
            }
            if (!b.IsComplete) continue;
            _marks.Ring(Centre(b), b.Def.Link.RangeMm * 0.001f, new Color(Invalid, 0.45f), 0.08f, fill: false);
            var missing = Supply.Supplier(match, player, b.Def.Link, b.X, b.Y, out _, b.Id);
            if (missing != null && Supply.Within(missing.X, missing.Y, b.X, b.Y, b.Def.Link.RangeMm * MissingLinkReach))
                _marks.Line(Centre(b), Centre(missing), new Color(Invalid, 0.8f), 0.18f, 0.5f);
        }
    }

    /// <summary>A broken link points at a building of the needed type up to this many link ranges away.</summary>
    private const int MissingLinkReach = 4;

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
        DrawAttackRange(centre, b.Def.Attack, b.IsComplete ? 1f : 0.5f);
        if (b.Def.Link != null && !b.IsLinked) _marks.Ring(centre, b.Def.Link.RangeMm * 0.001f, new Color(Invalid, 0.6f), 0.08f, fill: false);
        if (b.Player == Player && (b.Def.Link != null || b.Def.Aura != null || IsSupplier(match, b.Def))) DrawChains(match, LinkColor);
    }

    /// <summary>
    /// How far a building that shoots reaches (towers, artillery, the castle): an outline ring, and
    /// a second, red one for the ground too close to be hit when the attack has a minimum range.
    /// </summary>
    private void DrawAttackRange(Vector3 centre, AttackDef? attack, float strength)
    {
        if (attack == null || attack.RangeMm <= 0) return;
        _marks.Ring(centre, attack.RangeMm * 0.001f, new Color(AttackRangeColor, AttackRangeColor.A * strength), 0.1f, fill: false);
        if (attack.MinRangeMm > 0) _marks.Ring(centre, attack.MinRangeMm * 0.001f, new Color(Invalid, 0.55f * strength), 0.08f, fill: false);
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
