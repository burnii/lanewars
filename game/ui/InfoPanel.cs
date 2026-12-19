using System;
using System.Collections.Generic;
using Godot;
using LaneWars.Sim;
using LaneWars.World;

namespace LaneWars.Ui;

/// <summary>
/// What the selected building is and does right now, and the upgrades it offers. Sits at the
/// bottom left. Refreshed every frame from the simulation's state; the upgrade buttons are
/// rebuilt only when the selection or the building's type changes.
/// </summary>
public sealed partial class InfoPanel : PanelContainer
{
    private sealed class UpgradeEntry
    {
        public UpgradeDef Def = null!;
        public Button Button = null!;
        public Label State = null!;
        public Label Gold = null!;
        public Label Special = null!;
    }

    private Label _title = null!;
    private Label _owner = null!;
    private ProgressBar _hp = null!;
    private Label _hpText = null!;
    private VBoxContainer _lines = null!;
    private Label _upgradesHead = null!;
    private VBoxContainer _upgrades = null!;
    private readonly List<UpgradeEntry> _entries = new();
    private readonly List<(string Text, LineKind Kind)> _scratch = new();
    private int _shownId;
    private string _shownDef = "";
    private IconKind _specialIcon = IconKind.Stone;

    private Button _demolish = null!;
    private int _armedId;
    private ulong _armedUntil;
    private const ulong ArmedMs = 2500;

    /// <summary>The demolish button was pressed twice (or the key): take this building down.</summary>
    public event Action<int>? DemolishConfirmed;
    /// <summary>Demolishing is not possible; the text key of the reason.</summary>
    public event Action<string>? DemolishRefused;
    /// <summary>True between the first press and the confirming one.</summary>
    public bool DemolishArmed => _armedId != 0 && _armedId == _shownId && Time.GetTicksMsec() < _armedUntil;
    public Control DemolishButton => _demolish;
    /// <summary>Label of the demolish key, set by the HUD.</summary>
    public string DemolishKey = "Delete";

    public event Action<UpgradeDef>? UpgradeChosen;
    public event Action<UpgradeDef?>? UpgradeHovered;

    public override void _Ready()
    {
        Name = "InfoPanel";
        Visible = false;
        SetAnchorsAndOffsetsPreset(LayoutPreset.BottomLeft);
        GrowVertical = GrowDirection.Begin;
        OffsetLeft = 18;
        // Above the build menu, which takes the bottom edge.
        OffsetBottom = -152;
        CustomMinimumSize = new Vector2(350, 0);

        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 4);
        AddChild(column);

        var head = new HBoxContainer();
        _title = new Label { ThemeTypeVariation = "TitleLabel", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _title.AddThemeFontSizeOverride("font_size", 22);
        _owner = new Label { ThemeTypeVariation = "DimLabel", SizeFlagsVertical = SizeFlags.ShrinkCenter };
        head.AddChild(_title);
        head.AddChild(_owner);
        column.AddChild(head);

        _hp = new ProgressBar { MinValue = 0, MaxValue = 1, Step = 0, ShowPercentage = false, CustomMinimumSize = new Vector2(320, 20), MouseFilter = MouseFilterEnum.Ignore };
        _hpText = new Label { ThemeTypeVariation = "SmallLabel", HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, MouseFilter = MouseFilterEnum.Ignore };
        _hpText.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _hpText.AddThemeFontOverride("font", UiTheme.BodyBold);
        _hp.AddChild(_hpText);
        column.AddChild(_hp);

        _lines = new VBoxContainer();
        _lines.AddThemeConstantOverride("separation", 0);
        column.AddChild(_lines);

        _upgradesHead = new Label { Text = Loc.T("info.upgrades"), ThemeTypeVariation = "DimLabel" };
        column.AddChild(_upgradesHead);
        _upgrades = new VBoxContainer();
        _upgrades.AddThemeConstantOverride("separation", 5);
        column.AddChild(_upgrades);

        _demolish = new Button { Name = "Demolish", CustomMinimumSize = new Vector2(320, 36), FocusMode = FocusModeEnum.None };
        _demolish.AddThemeFontSizeOverride("font_size", 17);
        _demolish.Pressed += PressDemolish;
        column.AddChild(_demolish);
    }

    /// <summary>
    /// The demolish button or its key. The first press arms it and shows the question, a second
    /// one within a moment does it; this is the guard against a slip of the finger.
    /// </summary>
    public void PressDemolish()
    {
        if (!Visible || _shownId == 0 || !_demolish.Visible) return;
        if (!Game.SimPowers.Usable)
        {
            DemolishRefused?.Invoke("power.unavailable");
            return;
        }
        if (DemolishArmed)
        {
            _armedId = 0;
            DemolishConfirmed?.Invoke(_shownId);
            return;
        }
        _armedId = _shownId;
        _armedUntil = Time.GetTicksMsec() + ArmedMs;
    }

    public Control? ButtonOf(UpgradeDef def)
    {
        foreach (var e in _entries)
            if (e.Def == def) return e.Button;
        return null;
    }

    private static double Seconds(int ticks) => ticks / (double)SimTime.TicksPerSecond;

    /// <summary>Shows the building with this id from the given player's point of view; id 0 hides the panel.</summary>
    public void Refresh(Match match, int buildingId, int viewPlayer)
    {
        if (buildingId == 0 || !match.Buildings.TryGet(buildingId, out var b))
        {
            Visible = false;
            _shownId = 0;
            return;
        }
        var own = b.Player == viewPlayer;
        var race = match.Players[b.Player].Race;
        if (_shownId != b.Id || _shownDef != b.Def.Id)
        {
            _shownId = b.Id;
            _shownDef = b.Def.Id;
            _specialIcon = BuildMenu.IconOfSpecial(race);
            RebuildUpgrades(own ? b.Def.Upgrades : Array.Empty<UpgradeDef>());
        }
        Visible = true;
        _title.Text = b.Def.Name;
        _owner.Text = Loc.T(own ? "info.owner.you" : "info.owner.enemy");
        var team = Render.TeamColors.Of(Render.TeamColors.OfPlayer(b.Player));
        _hp.AddThemeStyleboxOverride("fill", UiTheme.Bar(team, team.Lightened(0.35f), 1));
        _hp.Value = b.MaxHp > 0 ? (double)b.Hp / b.MaxHp : 0;
        _hpText.Text = Loc.T("info.hp", b.Hp, b.MaxHp);

        var lines = _scratch;
        lines.Clear();
        var player = match.Players[b.Player];
        if (!b.IsComplete)
            lines.Add((Loc.T("info.constructing", b.BuildTicks > 0 ? b.BuildProgressTicks * 100 / b.BuildTicks : 100), LineKind.Head));
        else
        {
            if (b.Def.Category == BuildingCategory.Castle) lines.Add((Loc.T("info.castle"), LineKind.Dim));
            if (b.Def.Income > 0) lines.Add((Loc.T("info.income", b.Def.Income), LineKind.Good));
            if (b.Def.Spawns != null)
            {
                var ticks = b.TicksToNextSpawn;
                lines.Add(ticks >= 0
                    ? (Loc.T("info.spawn", b.Def.Spawns.Name, Loc.Time(Seconds(ticks))), LineKind.Normal)
                    : (Loc.T("info.spawn.paused"), LineKind.Bad));
                if (b.IsBoosted && b.SpawnSpeedPct > 100) lines.Add((Loc.T("info.spawn.boost", b.SpawnSpeedPct - 100), LineKind.Good));
                if (race.Growth != null && !b.IsMature) lines.Add((Loc.T("info.sapling"), LineKind.Dim));
            }
            if (b.Def.Link != null)
            {
                if (b.IsLinked) lines.Add((Loc.T("info.linked", b.Def.Link.Requires.Name), LineKind.Good));
                else if (Game.Supply.Supplier(match, b.Player, b.Def.Link, b.X, b.Y, out var near, b.Id) is { IsComplete: true } beside && near)
                    lines.Add((Loc.T("info.chain.unsupplied", beside.Def.Name), LineKind.Bad));
                else lines.Add((Loc.T("info.unlinked", b.Def.Link.Requires.Name, b.Def.Link.RangeMm / 1000), LineKind.Bad));
            }
            if (b.Def.Aura != null && b.IsWorking)
            {
                var covered = Game.Supply.Covered(match, b.Player, b.Def.Aura, b.X, b.Y);
                lines.Add(covered > 0
                    ? (Loc.T("info.aura.count", covered, b.Def.Aura.SpawnSpeedPct - 100), LineKind.Good)
                    : (Loc.T("info.aura.empty", b.Def.Aura.RadiusMm / 1000), LineKind.Bad));
            }
            else if (b.IsWorking && Game.Supply.Next(match.Data, b.Def) is { } next)
            {
                var consumers = Game.Supply.Consumers(match, b);
                lines.Add(consumers > 0
                    ? (Loc.T("info.chain.feeds", consumers == 1 ? next.Name : consumers + " x " + next.Name), LineKind.Good)
                    : (Loc.T("info.chain.unused", next.Name, next.Link!.RangeMm / 1000), LineKind.Bad));
            }
            if (b.Def.Produces != null)
            {
                if (player.Special >= player.SpecialCap && player.SpecialCap > 0)
                    lines.Add((Loc.T("info.production.full", player.Special, player.SpecialCap), LineKind.Dim));
                else
                {
                    var left = b.Def.Produces.IntervalTicks * (1000 - b.ProductionProgressPermille) / 1000;
                    lines.Add((Loc.T("info.production", race.SpecialResourceName, Loc.Time(Seconds(left))), LineKind.Normal));
                }
            }
            if (b.ActiveUpgrade != null)
                lines.Add((Loc.T("info.upgrading", b.ActiveUpgrade.Name, b.ActiveUpgrade.Ticks > 0 ? b.UpgradeProgressTicks * 100 / b.ActiveUpgrade.Ticks : 100), LineKind.Head));
        }
        // What the building is for comes last and dim: the state above changes, this does not.
        if (own && b.Def.Category != BuildingCategory.Castle)
            foreach (var line in Describe.Purpose(match.Data, b.Def, race, b.PlacedAs.GoldCost)) lines.Add((line, LineKind.Dim));
        ShowLines(lines);

        _demolish.Visible = own && Game.SimPowers.DemolishOffered(b);
        if (_demolish.Visible)
        {
            _demolish.Text = DemolishArmed
                ? Loc.T("info.demolish.confirm", DemolishKey)
                : Loc.T("info.demolish", DemolishKey, Game.SimPowers.DemolishRefund(match, b));
            _demolish.Modulate = !Game.SimPowers.Usable ? new Color(0.74f, 0.74f, 0.8f, 1f) : DemolishArmed ? new Color(1f, 0.75f, 0.7f) : Colors.White;
            _demolish.TooltipText = Game.SimPowers.Usable ? Loc.T("info.demolish.tip") : Loc.T("power.unavailable");
        }

        _upgradesHead.Visible = _upgrades.Visible = _entries.Count > 0;
        foreach (var e in _entries)
        {
            var level = player.GetUpgradeLevel(e.Def);
            var check = match.CanUpgrade(viewPlayer, b.Id, e.Def.Id);
            var maxed = check == CommandResult.UpgradeAtMaxLevel;
            e.State.Text = e.Def.Kind == UpgradeKind.Research
                ? maxed ? Loc.T("info.maxed") : Loc.T("info.level", level, e.Def.MaxLevel)
                : "";
            e.Gold.AddThemeColorOverride("font_color", player.Gold >= e.Def.GoldCost ? UiTheme.Text : Palette.Danger.Lightened(0.15f));
            e.Special.AddThemeColorOverride("font_color", player.Special >= e.Def.SpecialCost ? UiTheme.Text : Palette.Danger.Lightened(0.15f));
            e.Button.Modulate = check == CommandResult.Ok ? Colors.White : new Color(0.74f, 0.74f, 0.8f, 1f);
        }
    }

    private void ShowLines(List<(string Text, LineKind Kind)> lines)
    {
        while (_lines.GetChildCount() > lines.Count)
        {
            var last = _lines.GetChild(_lines.GetChildCount() - 1);
            _lines.RemoveChild(last);
            last.QueueFree();
        }
        for (var i = 0; i < lines.Count; i++)
        {
            Label label;
            if (i < _lines.GetChildCount()) label = (Label)_lines.GetChild(i);
            else
            {
                label = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(320, 0) };
                label.AddThemeFontSizeOverride("font_size", 17);
                _lines.AddChild(label);
            }
            label.Text = lines[i].Text;
            label.AddThemeColorOverride("font_color", lines[i].Kind switch
            {
                LineKind.Dim => UiTheme.TextDim,
                LineKind.Good => Palette.Good.Lightened(0.15f),
                LineKind.Bad => Palette.Danger.Lightened(0.2f),
                LineKind.Head => UiTheme.Accent,
                _ => UiTheme.Text,
            });
        }
    }

    private void RebuildUpgrades(IReadOnlyList<UpgradeDef> upgrades)
    {
        foreach (var e in _entries) e.Button.QueueFree();
        _entries.Clear();
        foreach (var def in upgrades)
        {
            var entry = new UpgradeEntry { Def = def };
            var button = new Button { Name = def.Id, CustomMinimumSize = new Vector2(320, 44), FocusMode = FocusModeEnum.None };
            entry.Button = button;
            var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            row.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            row.OffsetLeft = 12; row.OffsetRight = -12;
            row.AddThemeConstantOverride("separation", 6);
            var name = new Label { Text = def.Name, SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
            name.AddThemeFontOverride("font", UiTheme.BodyBold);
            entry.State = new Label { ThemeTypeVariation = "DimLabel", MouseFilter = MouseFilterEnum.Ignore };
            row.AddChild(name);
            row.AddChild(entry.State);
            row.AddChild(new Icon(IconKind.Gold, 18f) { SizeFlagsVertical = SizeFlags.ShrinkCenter });
            entry.Gold = new Label { Text = def.GoldCost.ToString(), ThemeTypeVariation = "SmallLabel", MouseFilter = MouseFilterEnum.Ignore };
            row.AddChild(entry.Gold);
            var icon = new Icon(_specialIcon, 18f) { SizeFlagsVertical = SizeFlags.ShrinkCenter, Visible = def.SpecialCost > 0 };
            entry.Special = new Label { Text = def.SpecialCost.ToString(), ThemeTypeVariation = "SmallLabel", Visible = def.SpecialCost > 0, MouseFilter = MouseFilterEnum.Ignore };
            row.AddChild(icon);
            row.AddChild(entry.Special);
            button.AddChild(row);
            button.Pressed += () => UpgradeChosen?.Invoke(def);
            button.MouseEntered += () => UpgradeHovered?.Invoke(def);
            button.MouseExited += () => UpgradeHovered?.Invoke(null);
            _upgrades.AddChild(button);
            _entries.Add(entry);
        }
    }
}
