using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using LaneWars.App;
using LaneWars.Cameras;
using LaneWars.Game;
using LaneWars.Sim;
using LaneWars.Ui;

namespace LaneWars.Modes;

/// <summary>
/// <c>--playtest-bot</c>: a scripted player. Everything it does goes in as mouse and key events
/// at window pixels (Viewport.PushInput), the way the operating system delivers them, so the HUD
/// buttons, the hover and click handling of the placement controller, the hotkeys and the menus
/// are exercised without a person and without the window taking focus. It checks the result of
/// every step against the simulation and prints "ok" or "FAIL" lines; the exit code is 1 if a
/// check failed. After the scripted checks it plays the match to the end through the same path.
///
/// It reads the simulation to decide where to click (a free cell, an affordable building); it
/// never gives an order except through input events.
/// </summary>
public sealed partial class PlaytestBot : Node
{
    private GameMode _game = null!;
    private Main _main = null!;
    private int _checks, _failed, _placed, _upgrades;
    private const int Me = 0;

    public override void _Ready()
    {
        Name = "PlaytestBot";
        _game = GetParent<GameMode>();
        _main = Main.Instance;
        _game.ScriptOwnsExit = true;
        var window = GetWindow();
        window.MouseExited += () => Disturbed("the window reports the mouse leaving");
        window.MouseEntered += () => Disturbed("the window reports the mouse entering");
        window.FocusExited += () => Disturbed("the window lost the focus");
        window.FocusEntered += () => Disturbed("the window got the focus");
        _ = RunSafely();
    }

    private async Task RunSafely()
    {
        try
        {
            await Run();
        }
        catch (Exception e)
        {
            GD.PushError($"[bot] stopped by an exception: {e}");
            _main.Quit(1);
        }
    }

    // ------------------------------------------------------------------ input, the way a person gives it

    private Viewport Root => GetViewport();
    private bool _pushing;
    private int _foreign;
    private readonly List<string> _disturbances = new();

    private void Push(InputEvent e)
    {
        _pushing = true;
        Root.PushInput(e);
        _pushing = false;
    }

    /// <summary>
    /// Input the bot did not send (the real mouse or keyboard reaching the window) and the window
    /// losing its mouse can make a check fail without any fault in the game; both are counted and
    /// reported at the end so that such a failure can be told apart.
    /// </summary>
    public override void _Input(InputEvent e)
    {
        if (_pushing || e is not (InputEventMouse or InputEventKey)) return;
        _foreign++;
        Disturbed($"{e.GetType().Name}{(e is InputEventMouse m ? $" at {m.Position.X:0},{m.Position.Y:0}" : "")}");
    }

    private void Disturbed(string what)
    {
        if (_disturbances.Count < 12) _disturbances.Add($"{Time.GetTicksMsec() / 1000.0:0.0} s {what}");
    }
    private Vector2 Pixels(Vector2 canvas) => Root.GetFinalTransform() * canvas;

    private async Task Move(Vector2 canvas)
    {
        var p = Pixels(canvas);
        Push(new InputEventMouseMotion { Position = p, GlobalPosition = p });
        await Screenshot.Frames(this, 2);
    }

    private async Task Click(Vector2 canvas, MouseButton button = MouseButton.Left, bool shift = false)
    {
        await Move(canvas);
        var p = Pixels(canvas);
        var mask = button == MouseButton.Left ? MouseButtonMask.Left : MouseButtonMask.Right;
        Push(new InputEventMouseButton { Position = p, GlobalPosition = p, ButtonIndex = button, Pressed = true, ShiftPressed = shift, ButtonMask = mask });
        await Screenshot.Frames(this, 1);
        Push(new InputEventMouseButton { Position = p, GlobalPosition = p, ButtonIndex = button, Pressed = false, ShiftPressed = shift });
        await Screenshot.Frames(this, 2);
    }

    private Task Click(Control control) => Click(control.GetGlobalRect().GetCenter());

    private async Task Tap(Key key)
    {
        Push(new InputEventKey { PhysicalKeycode = key, Keycode = key, Pressed = true });
        await Screenshot.Frames(this, 1);
        Push(new InputEventKey { PhysicalKeycode = key, Keycode = key, Pressed = false });
        await Screenshot.Frames(this, 2);
    }

    private async Task Wheel(Vector2 canvas, bool up)
    {
        var p = Pixels(canvas);
        var button = up ? MouseButton.WheelUp : MouseButton.WheelDown;
        Push(new InputEventMouseButton { Position = p, GlobalPosition = p, ButtonIndex = button, Pressed = true, Factor = 1f });
        Push(new InputEventMouseButton { Position = p, GlobalPosition = p, ButtonIndex = button, Pressed = false });
        await Screenshot.Frames(this, 2);
    }

    // ------------------------------------------------------------------ helpers

    private void Check(bool ok, string what)
    {
        _checks++;
        if (ok) GD.Print($"[bot] ok    {what}");
        else
        {
            _failed++;
            GD.PushError($"[bot] FAIL  {what}");
        }
    }

    private void Step(string text)
    {
        _main.Ui.SetCaption(Loc.T("bot.caption", text), 0, new Vector2(18f, 124f));
        GD.Print($"[bot] -- {text}");
    }

    private async Task<bool> Until(Func<bool> done, double realSeconds)
    {
        var end = Time.GetTicksMsec() + (ulong)(realSeconds * 1000);
        while (!done())
        {
            if (Time.GetTicksMsec() > end) return false;
            await Screenshot.Frames(this, 1);
        }
        return true;
    }

    private Match Match => _game.Runner.Match;
    private PlacementController Placement => _game.Placement!;
    private StrategyCamera Rig => _main.Rig;

    private static Vector3 CellCentre(Match match, BuildingDef def, Cell cell)
        => MatchView.W(match.Data.Map.FootprintCenterX(Me, cell, def.FootprintW), match.Data.Map.FootprintCenterY(cell, def.FootprintH));

    /// <summary>The free cell for a building nearest to a point (the middle of the yard by default).</summary>
    private static bool FreeCell(Match match, BuildingDef def, Vector3? near, out Cell best)
    {
        var map = match.Data.Map;
        best = default;
        var bestDistance = float.MaxValue;
        var anchor = near ?? MatchView.W(map.FootprintCenterX(Me, new Cell(map.ZoneCols / 2, map.ZoneRows / 2), 1), map.FootprintCenterY(new Cell(map.ZoneCols / 2, map.ZoneRows / 2), 1));
        for (var x = 0; x < map.ZoneCols; x++)
        for (var y = 0; y < map.ZoneRows; y++)
        {
            var cell = new Cell(x, y);
            // "Not enough gold" still means the ground is free.
            var result = match.CanPlace(Me, def, cell);
            if (result is not (CommandResult.Ok or CommandResult.NotEnoughGold or CommandResult.NotEnoughSpecialResource)) continue;
            var d = CellCentre(match, def, cell).DistanceSquaredTo(anchor);
            if (d >= bestDistance) continue;
            bestDistance = d;
            best = cell;
        }
        return bestDistance < float.MaxValue;
    }

    private Building? BuildingAt(BuildingDef def, Cell cell)
    {
        foreach (var b in Match.Buildings)
            if (b.Player == Me && b.Def == def && b.Cell == cell) return b;
        return null;
    }

    /// <summary>Brings a ground point to the middle of the screen (clear of the HUD) and returns where it is on the canvas.</summary>
    private async Task<Vector2> LookAt(Vector3 point, float height = 0f)
    {
        Rig.Snap(new CameraShot(point, Rig.BaseDistance));
        await Screenshot.Frames(this, 2);
        return Rig.Camera.UnprojectPosition(point + new Vector3(0f, height, 0f));
    }

    /// <summary>
    /// Where a person would click to select a building: a part of it that is not hidden behind a
    /// taller neighbour (the castle in the middle of the yard hides the roofs right behind it).
    /// Tries the roof, the top and the sides, and takes the first point where the view's own
    /// picking answers with this building; the roof if none does.
    /// </summary>
    private async Task<Vector2> AimAt(Building b)
    {
        var centre = MatchView.W(b.X, b.Y);
        var roof = await LookAt(centre, RoofHeight(b));
        var height = _game.View!.Buildings.TryGetValue(b.Id, out var slot) ? slot.Height : 2f;
        var hw = b.HalfWidth * 0.001f * 0.8f;
        var hh = b.HalfHeight * 0.001f * 0.8f;
        var tries = new[]
        {
            new Vector3(0f, height * 0.55f, 0f), new Vector3(0f, height * 0.9f, 0f),
            new Vector3(0f, height * 0.4f, hh), new Vector3(-hw, height * 0.4f, 0f), new Vector3(hw, height * 0.4f, 0f),
            new Vector3(-hw, height * 0.5f, hh), new Vector3(hw, height * 0.5f, hh), new Vector3(0f, height * 0.4f, -hh),
        };
        foreach (var offset in tries)
        {
            var screen = Rig.Camera.UnprojectPosition(centre + offset);
            if (_game.View.PickBuilding(Rig.Camera.ProjectRayOrigin(screen), Rig.Camera.ProjectRayNormal(screen))?.Id == b.Id) return screen;
        }
        GD.Print($"[bot] no visible part of the {b.Def.Name} (id {b.Id}, cell {b.Cell.X},{b.Cell.Y}) found to click on from the default view");
        return roof;
    }

    /// <summary>A height on the building that the camera sees even with neighbours in front.</summary>
    private float RoofHeight(Building b) => _game.View!.Buildings.TryGetValue(b.Id, out var slot) ? slot.Height * 0.55f : 1.2f;

    private int EnemiesNear(Vector3 point, int radiusMm)
    {
        var n = 0;
        foreach (var u in Match.Units)
            if (u.Player != Me && u.IsAlive && Supply.Within(u.X, u.Y, Mathf.RoundToInt(point.X * 1000f), Mathf.RoundToInt(point.Z * 1000f), radiusMm)) n++;
        return n;
    }

    private int IndexOf(BuildingDef def)
    {
        var menu = _game.Hud.BuildMenu;
        for (var i = 0; i < menu.Count; i++)
            if (menu.DefAt(i) == def) return i;
        return -1;
    }

    /// <summary>The build button of a building; opens its tab with a click first when the menu has tabs.</summary>
    private async Task<Control> BuildButton(BuildingDef def)
    {
        var menu = _game.Hud.BuildMenu;
        if (!menu.IsShown(def) && menu.TabOf(def) is { } tab)
        {
            await Click(tab);
            Check(menu.IsShown(def), $"a click on the {menu.Category} tab shows the {def.Name} button");
        }
        return menu.ButtonOf(def)!;
    }

    private async Task TapHotkey(BuildingDef def)
    {
        await BuildButton(def);
        var key = OS.FindKeycodeFromString(Placement.HotkeyLabel(IndexOf(def)));
        await Tap(key);
    }

    private bool Affordable(BuildingDef def) => Placement.CanAfford(def) == CommandResult.Ok;

    // ------------------------------------------------------------------ the script

    private async Task Run()
    {
        var args = _main.Args;
        await Screenshot.Frames(this, 20);
        var size = GetWindow().Size;
        GD.Print($"[bot] window {size.X}x{size.Y}, canvas {Root.GetVisibleRect().Size.X:0}x{Root.GetVisibleRect().Size.Y:0}");
        GD.Print($"[bot] window position {GetWindow().Position} on a desktop of {DisplayServer.GetScreenCount()} screens; the mouse is at {DisplayServer.MouseGetPosition()}");

        // ---- start screen
        Step("start screen");
        Check(_game.Current == GameMode.Stage.Menu && _game.StartScreen.Visible, "the start screen is shown at launch");
        var wanted = _game.SetupFromArgs();
        var levels = MatchRunner.Data.Ai.Difficulties;
        var level = args.Has("ai") ? wanted.Ai[1] ?? "easy" : levels.Count > 0 ? levels[0].Id : "easy";
        foreach (var (group, id) in new[] { ("race", wanted.Races[0]), ("enemy", wanted.Races[1]), ("ai", level) })
        {
            if (_game.StartScreen.Find($"{group}_{id}") is not { } option) continue;
            await Click(option);
            Check(_game.StartScreen.Chosen(group) == id, $"click chooses {group} = {id}");
        }
        await Click(_game.StartScreen.Find("Start")!);
        Check(await Until(() => _game.Current == GameMode.Stage.Match && _game.Runner.Running, 8), "the start button starts a match");
        if (_game.Current != GameMode.Stage.Match) { Finish(); return; }
        Check(_game.Setup.Races[0] == wanted.Races[0] && _game.Setup.Races[1] == wanted.Races[1] && _game.Setup.Ai[1] == level,
            $"the match uses the chosen sides ({_game.Setup.Races[0]} against {_game.Setup.Races[1]}, {_game.Setup.Ai[1]})");
        // --speed is for the part after the scripted checks.
        _game.Runner.Speed = 1f;
        await Screenshot.Seconds(this, 1.0);
        Check(_game.Hud.Banner.Title.Length > 0, "the round banner is up");
        Check(_game.Hud.BuildMenu.Visible && _game.Hud.BuildMenu.Count == Match.Players[Me].Race.BuildMenu.Count, "the build menu lists the race's buildings");

        var menu = Match.Players[Me].Race.BuildMenu;
        BuildingDef cheapest = menu[0], dearest = menu[0];
        foreach (var def in menu)
        {
            if (def.GoldCost < cheapest.GoldCost) cheapest = def;
            if (def.GoldCost + def.SpecialCost * 1000 > dearest.GoldCost + dearest.SpecialCost * 1000) dearest = def;
        }

        // ---- mouse: button, ghost, click
        Step("build with the mouse");
        var first = Affordable(menu[0]) ? menu[0] : cheapest;
        var button = await BuildButton(first);
        await Move(button.GetGlobalRect().GetCenter());
        await Screenshot.Seconds(this, 0.4);
        Check(_game.Hud.Card.ShownFor == first, "resting the mouse on a build button shows its card");
        await Click(button);
        Check(Placement.Placing == first, $"a click on the {first.Name} button takes it in hand");
        FreeCell(Match, first, null, out var cellA);
        var at = await LookAt(CellCentre(Match, first, cellA));
        await Move(at);
        Check(Placement.HoverCell == cellA && Placement.HoverResult == CommandResult.Ok,
            $"the ghost follows the mouse to cell {cellA.X},{cellA.Y} and is valid (is at {Placement.HoverCell.X},{Placement.HoverCell.Y}: {Placement.HoverResult})");
        if (args.Has("out")) await Screenshot.Save(this, args.GetString("out").TrimEnd('/', '\\') + "/bot_01_ghost.png");
        await Click(at);
        Check(await Until(() => BuildingAt(first, cellA) != null, 3), "a left click places the building in that cell");
        Check(Placement.Placing == null, "after a plain click the hand is empty");
        _placed++;

        // ---- hotkey, Shift for several, right click
        Step("hotkey and Shift");
        await Until(() => Affordable(cheapest), 60);
        await TapHotkey(cheapest);
        Check(Placement.Placing == cheapest, $"hotkey {Placement.HotkeyLabel(IndexOf(cheapest))} takes the {cheapest.Name} in hand");
        var shiftPlaced = 0;
        for (var i = 0; i < 2 && Placement.Placing == cheapest && Affordable(cheapest); i++)
        {
            FreeCell(Match, cheapest, null, out var cell);
            at = await LookAt(CellCentre(Match, cheapest, cell));
            await Click(at, shift: true);
            if (await Until(() => BuildingAt(cheapest, cell) != null, 3)) shiftPlaced++;
        }
        Check(shiftPlaced >= 1 && Placement.Placing == cheapest, $"Shift + click places ({shiftPlaced}) and keeps the building in hand");
        _placed += shiftPlaced;
        if (args.Has("out")) await Screenshot.Save(this, args.GetString("out").TrimEnd('/', '\\') + "/bot_02_shift.png");

        // ---- refusals
        Step("refusals");
        var castle = Match.Players[Me].Castle!;
        at = await LookAt(MatchView.W(castle.X, castle.Y));
        await Move(at);
        Check(Placement.HoverResult == CommandResult.CellOccupied, $"over the castle the ghost is refused ({Placement.HoverResult})");
        var before = Match.Buildings.Count;
        await Click(at);
        await Screenshot.Seconds(this, 0.3);
        Check(Match.Buildings.Count == before && Placement.Placing == cheapest && _game.Hud.Message.Current.Length > 0,
            $"a click there builds nothing and says why (\"{_game.Hud.Message.Current}\")");
        await Click(at, MouseButton.Right);
        Check(Placement.Placing == null, "a right click puts the building back");

        if (!Affordable(dearest))
        {
            await Click(await BuildButton(dearest));
            Check(Placement.Placing == null && _game.Hud.Message.Current == _game.Hud.LastRefusal && _game.Hud.LastRefusal.Length > 0,
                $"the {dearest.Name} cannot be paid: nothing in hand, message \"{_game.Hud.LastRefusal}\"");
        }

        await Until(() => Affordable(cheapest), 60);
        await TapHotkey(cheapest);
        Check(Placement.Placing == cheapest, "the hotkey takes it in hand again");
        await Tap(Key.Escape);
        Check(Placement.Placing == null && !_game.PauseMenu.Visible, "Escape puts it back (and does not open the menu)");

        // ---- selection, info panel
        Step("select a building");
        var mine = BuildingAt(first, cellA)!;
        at = await AimAt(mine);
        await Click(at);
        Check(Placement.SelectedId == mine.Id, $"a click on a building's roof selects it (selected id {Placement.SelectedId}, wanted {mine.Id})");
        await Screenshot.Frames(this, 2);
        Check(_game.Hud.Info.Visible, "the info panel shows the selection");
        if (args.Has("out")) await Screenshot.Save(this, args.GetString("out").TrimEnd('/', '\\') + "/bot_03_selected.png");
        await Tap(Key.Escape);
        Check(Placement.SelectedId == 0 && !_game.PauseMenu.Visible, "Escape clears the selection");

        // ---- demolish and Last Resort
        if (SimPowers.Usable)
        {
            Step("demolish");
            at = await AimAt(mine);
            await Click(at);
            Check(Placement.SelectedId == mine.Id && _game.Hud.Info.DemolishButton.IsVisibleInTree(), "a selected building of mine offers demolish");
            await Click(_game.Hud.Info.DemolishButton);
            Check(_game.Hud.Info.DemolishArmed && Match.Buildings.TryGet(mine.Id, out _), "the first click on demolish only asks again");
            await Screenshot.Seconds(this, 2.8);
            Check(!_game.Hud.Info.DemolishArmed, "the question goes away by itself after a moment");
            var goldBefore = Match.Players[Me].Gold;
            var refund = SimPowers.DemolishRefund(Match, mine);
            await Tap(Key.Delete);
            await Tap(Key.Delete);
            var gone = await Until(() => !(Match.Buildings.TryGet(mine.Id, out var left) && left.IsAlive), 2);
            Check(gone && !_game.View!.HasBuilding(mine.Id), "the demolish key pressed twice takes the building down, in the match and in the view");
            Check(refund > 0 && Match.Players[Me].Gold >= goldBefore + refund, $"the refund shown on the button ({refund} gold) is paid");
            if (Placement.SelectedId != 0) await Tap(Key.Escape);
            var keep = Match.Players[Me].Castle!;
            await Click(await AimAt(keep));
            Check(Placement.SelectedId == keep.Id && !_game.Hud.Info.DemolishButton.IsVisibleInTree(), "the castle has no demolish button");
            await Tap(Key.Escape);

            Step("last resort");
            var chargesBefore = SimPowers.Charges(Match, Me);
            await Click(_game.Hud.Power.Button);
            Check(Placement.Targeting, "a click on the Last Resort button starts aiming");
            var zone = SimPowers.ZoneRect(Match, Me);
            var inside = new Vector3(zone.GetCenter().X + zone.Size.X * 0.2f, 0f, zone.GetCenter().Y);
            await Move(await LookAt(inside));
            Check(Placement.TargetValid && Placement.TargetPoint.DistanceTo(inside) < 1.5f, "the circle follows the mouse inside my yard and is allowed there");
            if (args.Has("out")) await Screenshot.Save(this, args.GetString("out").TrimEnd('/', '\\') + "/bot_06_last_resort_aim.png");
            await Click(await LookAt(inside), MouseButton.Right);
            Check(!Placement.Targeting && SimPowers.Charges(Match, Me) == chargesBefore, "a right click cancels without using a charge");
            await Tap(OS.FindKeycodeFromString(Placement.PowerKeyLabel));
            Check(Placement.Targeting, "the Last Resort key starts aiming");
            await Tap(Key.Escape);
            Check(!Placement.Targeting && !_game.PauseMenu.Visible, "Escape cancels aiming (and does not open the menu)");
            await Tap(OS.FindKeycodeFromString(Placement.PowerKeyLabel));
            at = await LookAt(inside);
            await Move(at);
            await Click(at);
            var called = await Until(() => SimPowers.Charges(Match, Me) == chargesBefore - 1 && _game.View!.Strikes.Count > 0, 2);
            Check(!Placement.Targeting && called,
                $"a left click calls the strike: a charge is used ({SimPowers.Charges(Match, Me)} left) and the warning ring is on the ground");
            await Screenshot.Seconds(this, 0.5);
            if (args.Has("out")) await Screenshot.Save(this, args.GetString("out").TrimEnd('/', '\\') + "/bot_07_last_resort_warning.png");
            var enemiesBefore = EnemiesNear(inside, SimPowers.RadiusMm(Match));
            Check(await Until(() => _game.View!.Strikes.Count == 0, 4), "the strike lands after the warning and the ring goes away");
            await Screenshot.Seconds(this, 0.25);
            GD.Print($"[bot] the strike found {enemiesBefore} enemy units in its circle; {EnemiesNear(inside, SimPowers.RadiusMm(Match))} are left there");
            if (args.Has("out")) await Screenshot.Save(this, args.GetString("out").TrimEnd('/', '\\') + "/bot_08_last_resort_strike.png");
            await Click(_game.Hud.Power.Button);
            Check(!Placement.Targeting && _game.Hud.LastRefusal.Length > 0, $"during the cooldown the button refuses (\"{_game.Hud.LastRefusal}\")");
        }
        else
        {
            await Click(_game.Hud.Power.Button);
            Check(!Placement.Targeting && _game.Hud.LastRefusal.Length > 0, $"Last Resort is not wired yet: the button refuses (\"{_game.Hud.LastRefusal}\")");
        }

        // ---- minimap
        Step("minimap");
        var enemyCastle = Match.Players[1 - Me].Castle!;
        var map = _game.Hud.Map;
        await Click(map.GlobalPosition + map.PointOf(MatchView.W(enemyCastle.X, enemyCastle.Y)));
        Check(await Until(() => _main.Rig.Focus.DistanceTo(MatchView.W(enemyCastle.X, enemyCastle.Y)) < 6f, 3), "a click on the minimap moves the camera to that place (the enemy castle)");
        await Tap(Key.Home);
        Check(await Until(() => _main.Rig.Focus.DistanceTo(MatchView.W(Match.Players[Me].Castle!.X, Match.Players[Me].Castle!.Y)) < 20f, 3), "Home brings the camera back to my base");

        // ---- pause menu, pause key, speed
        Step("pause and speed");
        await Tap(Key.Escape);
        Check(_game.PauseMenu.Visible && _game.Runner.Paused, "Escape with nothing in hand opens the pause menu and pauses");
        var tick = Match.Tick;
        await Screenshot.Seconds(this, 0.4);
        Check(Match.Tick == tick, "the match stands still while the menu is open");
        await Click(_game.PauseMenu.Find("Resume")!);
        Check(!_game.PauseMenu.Visible && !_game.Runner.Paused, "Resume closes the menu and continues");
        await Tap(Key.P);
        Check(_game.Runner.Paused, "P pauses");
        await Tap(Key.P);
        Check(!_game.Runner.Paused, "P resumes");
        await Tap(Key.Period);
        Check(_game.Runner.Speed > 1.5f, $"the . key speeds up ({_game.Runner.Speed:0.#}x)");
        await Tap(Key.Comma);
        Check(Mathf.IsEqualApprox(_game.Runner.Speed, 1f), "the , key slows down again");
        var distance = Rig.Distance;
        await Wheel(Root.GetVisibleRect().Size / 2f, up: true);
        await Screenshot.Seconds(this, 0.4);
        Check(Rig.Distance < distance - 0.5f, $"the mouse wheel zooms in ({distance:0} m -> {Rig.Distance:0} m)");
        var speeds = _game.Hud.SpeedBar.Speeds;
        if (_game.Hud.SpeedBar.FindChild("*", true, false) != null)
        {
            // The last speed button.
            Button? fastest = null;
            foreach (var child in _game.Hud.SpeedBar.FindChildren("*", "Button", true, false))
                if (child is Button b && b.Text.EndsWith("x")) fastest = b;
            if (fastest != null)
            {
                await Click(fastest);
                Check(Mathf.IsEqualApprox(_game.Runner.Speed, speeds[^1]), $"the {fastest.Text} button sets the speed");
            }
        }

        // ---- play the match through the same input path
        Step("playing on");
        var fast = args.GetFloat("speed", 0f);
        if (fast > 0f) _game.Runner.Speed = fast;
        var roundLimit = args.GetInt("rounds", 0);
        var rounds = 0;
        var placedBefore = 0;
        var failedBefore = 0;
        var failedOrders = 0;
        _game.View!.RoundEnded += _ =>
        {
            rounds++;
            GD.Print($"[bot] round {rounds}: {_placed - placedBefore} buildings placed through the input path, {failedOrders - failedBefore} orders did not go through");
            placedBefore = _placed;
            failedBefore = failedOrders;
        };
        var started = Time.GetTicksMsec();
        var limitMs = (ulong)(args.GetFloat("duration", 900f) * 1000f);
        var upgradeTried = new HashSet<string>();
        var chainSeen = false;
        var explained = new HashSet<string>();
        var hintSeen = false;
        var bonusSeen = false;
        while (_game.Current == GameMode.Stage.Match)
        {
            await Screenshot.Seconds(this, 0.15);
            if (_game.Current != GameMode.Stage.Match) break;
            if (roundLimit > 0 && rounds >= roundLimit) break;
            if (Time.GetTicksMsec() - started > limitMs)
            {
                GD.Print("[bot] time limit (--duration) reached before the match ended");
                break;
            }
            var match = Match;
            if (match.Phase != MatchPhase.Playing) continue;

            // Once: the supply chain the bot has built, with its cart, at normal speed.
            if (!chainSeen)
            {
                Building? fed = null, feeder = null;
                foreach (var b in match.Buildings)
                    if (b.Player == Me && b.Def.Link != null && b.IsComplete && b.IsLinked && b.SupplierId != 0
                        && match.Buildings.TryGet(b.SupplierId, out var s)) { fed = b; feeder = s; }
                if (fed != null && feeder != null)
                {
                    chainSeen = true;
                    var speed = _game.Runner.Speed;
                    _game.Runner.Speed = 1f;
                    await LookAt((MatchView.W(fed.X, fed.Y) + MatchView.W(feeder.X, feeder.Y)) * 0.5f);
                    await Screenshot.Seconds(this, 2.5);
                    Check(_game.View!.CartCount > 0, $"a cart walks between the {feeder.Def.Name} and the {fed.Def.Name} it supplies (carts on the field: {_game.View.CartCount})");
                    if (args.Has("out")) await Screenshot.Save(this, args.GetString("out").TrimEnd('/', '\\') + "/bot_05_supply_chain.png");
                    _game.Runner.Speed = speed;
                    continue;
                }
            }

            // Once each: the marker that says what a lonely chain building is waiting for, and the bonus marker.
            if (!hintSeen || !bonusSeen)
            {
                Building? waiting = null, boosted = null;
                foreach (var b in match.Buildings)
                {
                    if (b.Player != Me || !b.IsComplete) continue;
                    var tag = _game.View!.TagOf(b.Id);
                    if (tag.Length == 0) continue;
                    if (b.Def.Spawns != null && b.IsBoosted) boosted = b;
                    else if (b.Def.Spawns == null) waiting = b;
                }
                var show = !hintSeen && waiting != null ? waiting : !bonusSeen && boosted != null ? boosted : null;
                if (show != null)
                {
                    var isBonus = show == boosted && !(!hintSeen && waiting != null);
                    if (isBonus) bonusSeen = true; else hintSeen = true;
                    var speed = _game.Runner.Speed;
                    _game.Runner.Speed = 1f;
                    await LookAt(MatchView.W(show.X, show.Y));
                    await Screenshot.Seconds(this, 0.5);
                    Check(_game.View!.Numbers.TagCount > 0, isBonus
                        ? $"a {show.Def.Name} that gets bread carries the marker \"{_game.View.TagOf(show.Id)}\""
                        : $"a {show.Def.Name} that is waiting for the rest of its chain carries the marker \"{_game.View.TagOf(show.Id)}\"");
                    if (args.Has("out")) await Screenshot.Save(this, args.GetString("out").TrimEnd('/', '\\') + (isBonus ? "/bot_12_bread_bonus.png" : "/bot_11_chain_hint.png"));
                    _game.Runner.Speed = speed;
                    continue;
                }
            }

            // An upgrade, once per kind, through a click on the building and on the upgrade button.
            Building? upgradeAt = null;
            UpgradeDef? upgrade = null;
            foreach (var b in match.Buildings)
            {
                if (b.Player != Me || !b.IsComplete) continue;
                foreach (var u in b.Def.Upgrades)
                    if (!upgradeTried.Contains(u.Id) && match.CanUpgrade(Me, b.Id, u.Id) == CommandResult.Ok) { upgradeAt = b; upgrade = u; }
            }
            if (upgradeAt != null && upgrade != null)
            {
                upgradeTried.Add(upgrade.Id);
                at = await AimAt(upgradeAt);
                await Click(at);
                await Screenshot.Frames(this, 3);
                var upgradeButton = Placement.SelectedId == upgradeAt.Id ? _game.Hud.Info.ButtonOf(upgrade) : null;
                if (upgradeButton != null)
                {
                    await Click(upgradeButton);
                    var id = upgradeAt.Id;
                    var ok = await Until(() => !Match.Buildings.TryGet(id, out var b2) || b2.ActiveUpgrade == upgrade || b2.Def != upgradeAt.Def
                                               || Match.Players[Me].GetUpgradeLevel(upgrade) > 0, 3);
                    Check(ok, $"a click on the upgrade button starts \"{upgrade.Name}\" at the {upgradeAt.Def.Name}");
                    if (ok) _upgrades++;
                }
                else Check(false, $"selecting the {upgradeAt.Def.Name} for its upgrade \"{upgrade.Name}\" (selected id {Placement.SelectedId})");
                if (Placement.SelectedId != 0) await Tap(Key.Escape); // only to deselect: with nothing selected Esc opens the pause menu
                continue;
            }

            var next = Choose(match);
            if (next == null) continue;
            Vector3? near = null;
            if (next.Link != null)
                foreach (var b in match.Buildings)
                    if (b.Player == Me && b.Def == next.Link.Requires) near = MatchView.W(b.X, b.Y);
            if (!FreeCell(match, next, near, out var spot)) continue;
            var inChain = next.Link != null || Supply.Next(match.Data, next) != null;
            var explain = inChain && explained.Add(next.Id);
            if (explain)
            {
                // Once per chain building: its card has to say what it is for, at normal speed for the picture.
                var chainButton = await BuildButton(next);
                await Move(chainButton.GetGlobalRect().GetCenter());
                await Screenshot.Seconds(this, 0.4);
                Check(_game.Hud.Card.ShownFor == next && Describe.Purpose(match.Data, next, match.Players[Me].Race, next.GoldCost).Count > 0,
                    $"the {next.Name} card explains what it is for: \"{string.Join(" ", Describe.Purpose(match.Data, next, match.Players[Me].Race, next.GoldCost))}\"");
                if (args.Has("out")) await Screenshot.Save(this, args.GetString("out").TrimEnd('/', '\\') + $"/bot_09_card_{next.Id}.png");
            }
            await Click(await BuildButton(next));
            if (Placement.Placing != next)
            {
                if (failedOrders++ < 6)
                    GD.Print($"[bot] the {next.Name} button did not give the building (in hand: {Placement.Placing?.Name ?? "nothing"}, said \"{_game.Hud.LastRefusal}\", " +
                             $"paused {_game.Runner.Paused}, pause menu {_game.PauseMenu.Visible}, selected {Placement.SelectedId})");
                continue;
            }
            at = await LookAt(CellCentre(match, next, spot));
            if (explain)
            {
                await Move(at);
                await Screenshot.Frames(this, 3);
                Check(Placement.PlacementNote.Length > 0 && (near == null || next.Link == null || !Placement.PlacementNoteBad),
                    $"with the {next.Name} in hand the message line says what this spot means: \"{Placement.PlacementNote}\"");
                if (args.Has("out")) await Screenshot.Save(this, args.GetString("out").TrimEnd('/', '\\') + $"/bot_10_place_{next.Id}.png");
            }
            await Click(at);
            if (await Until(() => BuildingAt(next, spot) != null || _game.Current != GameMode.Stage.Match || Match.Phase != MatchPhase.Playing, 3)
                && _game.Current == GameMode.Stage.Match && BuildingAt(next, spot) != null) _placed++;
            else
            {
                if (failedOrders++ < 6)
                    GD.Print($"[bot] the click for the {next.Name} at cell {spot.X},{spot.Y} built nothing (in hand: {Placement.Placing?.Name ?? "nothing"}, " +
                             $"said \"{_game.Hud.LastRefusal}\", phase {Match.Phase}, paused {_game.Runner.Paused})");
                if (Placement.Placing != null) await Click(at, MouseButton.Right);
            }
        }
        Check(_placed >= 6, $"buildings placed through mouse and keys: {_placed} (orders that did not go through: {failedOrders})");

        if (_game.Current == GameMode.Stage.Match && (roundLimit <= 0 || rounds < roundLimit))
            await Until(() => _game.Current != GameMode.Stage.Match, 5);
        if (await Until(() => _game.Current == GameMode.Stage.Over, roundLimit > 0 ? 0.1 : 6))
        {
            Step("end screen");
            await Screenshot.Seconds(this, 0.5);
            Check(_game.EndScreen.Visible && _game.EndScreen.Title.Length > 0, $"the end screen is shown (\"{_game.EndScreen.Title}\")");
            if (args.Has("out")) await Screenshot.Save(this, args.GetString("out").TrimEnd('/', '\\') + "/bot_04_end.png");
            await Click(_game.EndScreen.Find("Back")!);
            Check(_game.Current == GameMode.Stage.Menu && _game.StartScreen.Visible, "\"Back to the start\" returns to the start screen");
        }
        Finish();
    }

    private BuildingDef? _target;
    private int _targetSince;
    private int _cycle;

    /// <summary>
    /// What to build next: one economy building per two military ones, going through the menu in
    /// turn and saving up for the one whose turn it is (so the expensive buildings get built too).
    /// Returns null while saving.
    /// </summary>
    private BuildingDef? Choose(Match match)
    {
        var player = match.Players[Me];
        if (_target != null && match.Tick - _targetSince > 120 * SimTime.TicksPerSecond) _target = null; // waited too long
        if (_target == null)
        {
            int military = 0, other = 0;
            var produces = false;
            foreach (var b in match.Buildings)
            {
                if (b.Player != Me || b.Def.Category == BuildingCategory.Castle) continue;
                if (b.Def.Category == BuildingCategory.Military) military++;
                else other++;
                if (b.Def.Produces != null) produces = true;
            }
            var wantMilitary = military < 2 || other * 2 >= military;
            var candidates = new List<BuildingDef>();
            // A chain that has been started is finished first (Farm, then Mill, then Bakery): half a chain is worth nothing.
            if (military >= 2)
                foreach (var b in match.Buildings)
                    if (b.Player == Me && b.IsAlive && Supply.Next(match.Data, b.Def) is { Placeable: true } link && player.GetOwnedCount(link) == 0
                        && _game.Hud.BuildMenu.ButtonOf(link) != null) { candidates.Add(link); break; }
            if (candidates.Count == 0)
            foreach (var def in player.Race.BuildMenu)
            {
                if ((def.Category == BuildingCategory.Military) != wantMilitary) continue;
                if (def.SpecialCost > player.Special && !produces) continue;
                if (def.Link != null)
                {
                    var supplied = false;
                    foreach (var b in match.Buildings)
                        if (b.Player == Me && b.Def == def.Link.Requires) supplied = true;
                    if (!supplied) continue;
                }
                candidates.Add(def);
            }
            if (candidates.Count == 0) return null;
            _target = candidates[_cycle++ % candidates.Count];
            _targetSince = match.Tick;
        }
        if (!Affordable(_target)) return null;
        var chosen = _target;
        _target = null;
        return chosen;
    }

    private void Finish()
    {
        var verify = _game.VerifyRuns > 0 ? $", state compared with a replay {_game.VerifyRuns} times ({_game.VerifyFailures} different)" : "";
        GD.Print($"[bot] done: {_checks} checks, {_failed} failed; {_placed} buildings and {_upgrades} upgrades ordered through the input path{verify}");
        if (_disturbances.Count > 0)
            GD.Print($"[bot] from outside the bot: {_foreign} input events; first notes: {string.Join("; ", _disturbances)}");
        if (!_main.Args.Has("stay")) _main.Quit(_failed > 0 || _game.VerifyFailures > 0 ? 1 : 0);
    }
}
