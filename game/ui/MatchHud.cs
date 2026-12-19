using System;
using Godot;
using LaneWars.Game;
using LaneWars.Sim;

namespace LaneWars.Ui;

/// <summary>
/// The HUD of a running match: feeds the top bar, build menu, info panel, hover card, message
/// line, banner and speed buttons from the simulation state, and turns clicks on them into calls
/// on the <see cref="PlacementController"/> (the same calls the mouse in the world makes).
/// It holds no game state of its own.
/// </summary>
public sealed partial class MatchHud : Control
{
    private MatchRunner? _runner;
    private MatchView? _view;
    private PlacementController? _placement;
    private TopBar _top = null!;
    private BuildingDef? _hoverBuilding;
    private UpgradeDef? _hoverUpgrade;
    private double _cardRefresh;

    public BuildMenu BuildMenu { get; private set; } = null!;
    public InfoPanel Info { get; private set; } = null!;
    public HoverCard Card { get; private set; } = null!;
    public PowerButton Power { get; private set; } = null!;
    public Minimap Map { get; private set; } = null!;
    public MessageLine Message { get; private set; } = null!;
    public Banner Banner { get; private set; } = null!;
    public SpeedBar SpeedBar { get; private set; } = null!;

    /// <summary>Text of the last refusal shown (for the playtest bot's checks).</summary>
    public string LastRefusal { get; private set; } = "";

    public void Setup(TopBar top)
    {
        Name = "MatchHud";
        _top = top;
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        BuildMenu = new BuildMenu();
        AddChild(BuildMenu);
        Info = new InfoPanel();
        AddChild(Info);
        SpeedBar = new SpeedBar();
        AddChild(SpeedBar);
        Message = new MessageLine();
        AddChild(Message);
        Banner = new Banner();
        AddChild(Banner);
        Power = new PowerButton();
        AddChild(Power);
        Map = new Minimap();
        AddChild(Map);
        Card = new HoverCard();
        AddChild(Card);
        Power.Pressed += () => _placement?.BeginTargeting();
        Info.DemolishConfirmed += id =>
        {
            if (_runner is not { Running: true } || _view == null || _placement == null) return;
            var result = SimPowers.Demolish(_runner, _placement.Player, id);
            if (result == CommandResult.Ok) PlacementController.Sfx("purchase");
            else OnRefused(result);
        };
        Info.DemolishRefused += key => Say(Loc.T(key));

        BuildMenu.Chosen += OnBuildChosen;
        BuildMenu.Hovered += def =>
        {
            _hoverBuilding = def;
            _cardRefresh = 0;
            if (def == null) Card.HideCard();
            else PlacementController.Sfx("button_hover");
        };
        Info.UpgradeChosen += upgrade => _placement?.BuyUpgrade(upgrade);
        Info.UpgradeHovered += upgrade =>
        {
            _hoverUpgrade = upgrade;
            _cardRefresh = 0;
            if (upgrade == null) Card.HideCard();
        };
        Visible = false;
    }

    /// <summary>Connects the HUD to a match that is about to start.</summary>
    public void Bind(MatchRunner runner, MatchView view, PlacementController placement, RaceDef race)
    {
        _runner = runner;
        _view = view;
        _placement = placement;
        BuildMenu.SetRace(race, placement.HotkeyLabel);
        placement.Refused += OnRefused;
        placement.HotkeyPressed += index =>
        {
            if (BuildMenu.DefAt(index) is { } def) OnBuildChosen(def);
        };
        placement.PlacingChanged += def =>
        {
            // The hint stays as long as a building is in hand.
            if (def != null) Message.Hold(Loc.T("build.hint.place"));
            else Message.Release();
        };
        placement.PlacementNoteChanged += () =>
        {
            // While a building is in hand the line says what this spot would mean for it (supply, bread), else the key hint.
            if (placement.Placing == null) return;
            if (placement.PlacementNote.Length > 0) Message.Hold(placement.PlacementNote + "\n" + Loc.T("build.hint.place"), placement.PlacementNoteBad);
            else Message.Hold(Loc.T("build.hint.place"));
        };
        view.CommandRejected += reason => OnRefused(reason);
        placement.DemolishPressed += Info.PressDemolish;
        placement.PowerPressed += () => placement.BeginTargeting();
        placement.PowerRefused += key => Say(Loc.T(key));
        placement.TargetingChanged += aiming =>
        {
            if (aiming) Message.Hold(Loc.T("power.hint"));
            else Message.Release();
        };
        Info.DemolishKey = placement.DemolishKeyLabel;
        Map.Bind(runner, App.Main.Instance.Rig);
        _hoverBuilding = null;
        _hoverUpgrade = null;
        Card.HideCard();
        Banner.HideBanner();
        Message.Release();
        Visible = true;
        _top.Visible = true;
    }

    public void Unbind()
    {
        _runner = null;
        _view = null;
        _placement = null;
        Map.Unbind();
        Visible = false;
        _top.Visible = false;
        Card.HideCard();
        Banner.HideBanner();
    }

    /// <summary>A build button or its hotkey: take the building in hand, or put it back.</summary>
    public void OnBuildChosen(BuildingDef def)
    {
        if (_placement == null || !_placement.Enabled) return;
        if (_placement.Placing == def)
        {
            _placement.Cancel();
            PlacementController.Sfx("panel_close");
        }
        else if (_placement.BeginPlacement(def) == CommandResult.Ok) PlacementController.Sfx("button_click");
    }

    /// <summary>A refusal in words, with the error sound.</summary>
    private void Say(string text)
    {
        LastRefusal = text;
        Message.Say(text);
        PlacementController.Sfx("placement_invalid");
    }

    private void OnRefused(CommandResult reason)
    {
        var race = _runner is { Running: true } && _placement != null ? _runner.Match.Players[_placement.Player].Race : null;
        LastRefusal = Loc.T("reason." + reason, race?.SpecialResourceName ?? "");
        Message.Say(LastRefusal);
        PlacementController.Sfx(reason is CommandResult.NotEnoughGold or CommandResult.NotEnoughSpecialResource ? "not_enough_gold" : "placement_invalid");
    }

    /// <summary>Shows the hover card of a build button (also used by the screenshot tour).</summary>
    public void ShowBuildCard(BuildingDef def)
    {
        if (_runner is not { Running: true } || _placement == null) return;
        var match = _runner.Match;
        var player = match.Players[_placement.Player];
        var cost = player.GetGoldCost(def);
        var reason = "";
        if (_placement.Enabled)
        {
            var afford = _placement.CanAfford(def);
            if (afford != CommandResult.Ok) reason = Loc.T("reason." + afford, player.Race.SpecialResourceName);
        }
        var anchor = BuildMenu.ButtonOf(def)?.GetGlobalRect() ?? new Rect2(GetViewportRect().Size / 2f, Vector2.Zero);
        Card.ShowCard(def, def.Name, cost, def.SpecialCost, BuildMenu.SpecialIcon, Describe.Building(match.Data, def, player.Race, cost), reason, anchor);
    }

    public void ShowUpgradeCard(UpgradeDef upgrade)
    {
        if (_runner is not { Running: true } || _placement == null) return;
        var match = _runner.Match;
        var player = match.Players[_placement.Player];
        var check = match.CanUpgrade(_placement.Player, _placement.SelectedId, upgrade.Id);
        var reason = check == CommandResult.Ok ? "" : Loc.T("reason." + check, player.Race.SpecialResourceName);
        // Beside the panel, so the card does not cover what it explains.
        var anchor = Info.GetGlobalRect();
        if (Info.ButtonOf(upgrade) is { } button)
            anchor = new Rect2(anchor.Position.X, button.GetGlobalRect().Position.Y, anchor.Size.X, button.GetGlobalRect().Size.Y);
        Card.ShowCard(upgrade, upgrade.Name, upgrade.GoldCost, upgrade.SpecialCost, BuildMenu.SpecialIcon, Describe.Upgrade(upgrade), reason, anchor, beside: true);
    }

    public override void _Process(double delta)
    {
        if (_runner is not { Running: true } || _view == null || _placement == null) return;
        var match = _runner.Match;
        var me = _view.ViewPlayer;
        var player = match.Players[me];
        var race = player.Race;
        const double tick = MatchRunner.TickSeconds;

        _top.SetGold(player.Gold, player.Income, match.TicksToNextGoldTick * tick, match.Data.Economy.GoldTickInterval * tick);
        _top.SetSpecial(BuildMenu.IconOfSpecial(race), race.SpecialResourceName, player.Special, player.SpecialCap);
        for (var p = 0; p < 2; p++)
        {
            var castle = match.Players[p].Castle;
            _top.SetCastle(p, match.Players[p].Race.Name, castle?.Hp ?? 0, castle?.MaxHp ?? 0);
        }
        _top.SetUnits(_view.UnitCount[0], _view.UnitCount[1]);
        _top.SetScore(match.Players[0].RoundsWon, match.Players[1].RoundsWon, match.Round);
        _top.SetMatchTime(match.RoundTick * tick, match.Data.Map.RoundTimeLimitTicks * tick);

        var playing = match.Phase == MatchPhase.Playing;
        BuildMenu.Visible = _placement.Enabled && BuildMenu.Count > 0;
        if (BuildMenu.Visible) BuildMenu.Refresh(player, _placement.Placing, playing);
        Info.Refresh(match, _placement.Enabled ? _placement.SelectedId : 0, me);
        SpeedBar.SetState(_runner.Paused, _runner.Speed);
        // The message line sits just above the build menu, however tall that is (tabs or not).
        if (BuildMenu.Visible) Message.OffsetBottom = Message.OffsetTop = BuildMenu.Position.Y - GetViewportRect().Size.Y - 12f;
        Power.Visible = _placement.Enabled && SimPowers.MaxCharges(match) > 0;
        if (Power.Visible)
            Power.Refresh(SimPowers.Name(race), _placement.PowerKeyLabel, SimPowers.Charges(match, me), SimPowers.MaxCharges(match),
                SimPowers.CooldownTicksLeft(match, me) * tick, SimPowers.CooldownTicks(match) * tick, SimPowers.Usable && playing, _placement.Targeting);

        // The card follows prices and "not enough gold" while the mouse rests on a button.
        _cardRefresh -= delta;
        if (_cardRefresh <= 0)
        {
            _cardRefresh = 0.25;
            if (_hoverBuilding != null) ShowBuildCard(_hoverBuilding);
            else if (_hoverUpgrade != null && Info.Visible) ShowUpgradeCard(_hoverUpgrade);
            else if (_hoverUpgrade != null) { _hoverUpgrade = null; Card.HideCard(); }
        }
    }
}

/// <summary>
/// The Last Resort button: apart from the build menu, in the bottom right corner. Shows the
/// power's name for the race, the charges left as pips, the key, and the cooldown running down.
/// </summary>
public sealed partial class PowerButton : PanelContainer
{
    public Button Button { get; private set; } = null!;
    private Label _name = null!, _pips = null!, _key = null!, _state = null!;
    private ProgressBar _cooldown = null!;

    public event Action? Pressed;

    public override void _Ready()
    {
        Name = "PowerButton";
        SetAnchorsAndOffsetsPreset(LayoutPreset.BottomRight);
        GrowHorizontal = GrowDirection.Begin;
        GrowVertical = GrowDirection.Begin;
        OffsetRight = -18;
        OffsetBottom = -14;

        Button = new Button { Name = "LastResort", CustomMinimumSize = new Vector2(196, 96), ToggleMode = true, FocusMode = FocusModeEnum.None, ClipContents = true };
        AddChild(Button);
        var stripe = new ColorRect { Color = new Color("e8843a"), MouseFilter = MouseFilterEnum.Ignore };
        stripe.SetAnchorsAndOffsetsPreset(LayoutPreset.TopWide);
        stripe.OffsetLeft = 6; stripe.OffsetRight = -6; stripe.OffsetTop = 4; stripe.OffsetBottom = 8;
        Button.AddChild(stripe);

        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        column.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        column.OffsetLeft = 8; column.OffsetRight = -8; column.OffsetTop = 9; column.OffsetBottom = -6;
        column.AddThemeConstantOverride("separation", 0);
        Button.AddChild(column);

        var top = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        _key = new Label { ThemeTypeVariation = "DimLabel", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _key.AddThemeFontSizeOverride("font_size", 15);
        _pips = new Label();
        _pips.AddThemeFontSizeOverride("font_size", 18);
        _pips.AddThemeColorOverride("font_color", new Color("ffb057"));
        top.AddChild(_key);
        top.AddChild(_pips);
        column.AddChild(top);

        _name = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, SizeFlagsVertical = SizeFlags.ExpandFill,
            AutowrapMode = TextServer.AutowrapMode.WordSmart, MouseFilter = MouseFilterEnum.Ignore,
        };
        _name.AddThemeFontOverride("font", UiTheme.BodyBold);
        _name.AddThemeFontSizeOverride("font_size", 17);
        _name.AddThemeConstantOverride("line_spacing", -4);
        column.AddChild(_name);

        _state = new Label { ThemeTypeVariation = "SmallLabel", HorizontalAlignment = HorizontalAlignment.Center, MouseFilter = MouseFilterEnum.Ignore };
        column.AddChild(_state);
        _cooldown = new ProgressBar { MinValue = 0, MaxValue = 1, Step = 0, ShowPercentage = false, CustomMinimumSize = new Vector2(0, 6), MouseFilter = MouseFilterEnum.Ignore };
        column.AddChild(_cooldown);

        Button.Pressed += () => Pressed?.Invoke();
    }

    public void Refresh(string name, string key, int charges, int max, double cooldownLeft, double cooldownTotal, bool usable, bool aiming)
    {
        _name.Text = name;
        _key.Text = key;
        _pips.Text = new string('\u25CF', Math.Max(charges, 0)) + new string('\u25CB', Math.Max(max - charges, 0));
        var cooling = cooldownLeft > 0.01;
        _cooldown.Visible = cooling;
        _cooldown.Value = cooldownTotal > 0 ? cooldownLeft / cooldownTotal : 0;
        _state.Text = !usable ? Loc.T("power.state.unavailable") : charges <= 0 ? Loc.T("power.state.used") : cooling ? Loc.T("power.state.cooling", Loc.Time(cooldownLeft)) : Loc.T("power.state.ready");
        var ready = usable && charges > 0 && !cooling;
        Button.Modulate = ready ? Colors.White : new Color(0.74f, 0.74f, 0.8f, 1f);
        Button.SetPressedNoSignal(aiming);
        Button.TooltipText = Loc.T(usable ? "power.tip" : "power.unavailable");
    }
}
