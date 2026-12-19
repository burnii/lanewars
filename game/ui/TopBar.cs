using Godot;
using LaneWars.Render;
using LaneWars.World;

namespace LaneWars.Ui;

/// <summary>
/// The top edge of the HUD: the resource plaque (gold, income, next gold tick, special resource)
/// on the left and the "versus" plaque (both castle health bars, unit counts, round score, round
/// time) in the middle. It shows only what it is told through the Set* methods; the game mode
/// feeds it from the simulation state every frame.
/// </summary>
public sealed partial class TopBar : Control
{
    private Label _gold = null!;
    private Label _income = null!;
    private ProgressBar _tick = null!;
    private Icon _specialIcon = null!;
    private Label _special = null!;
    private readonly ProgressBar[] _castleBars = new ProgressBar[2];
    private readonly Label[] _castleNames = new Label[2];
    private readonly Icon[][] _pips = { new Icon[2], new Icon[2] };
    private Label _round = null!;
    private Label _time = null!;
    private readonly Label[] _units = new Label[2];
    private Control _goldBox = null!;
    private Control _specialBox = null!;
    private int _shownGold = int.MinValue, _shownIncome = int.MinValue, _shownSeconds = int.MinValue;

    public override void _Ready()
    {
        Name = "TopBar";
        SetAnchorsAndOffsetsPreset(LayoutPreset.TopWide);
        OffsetLeft = 18; OffsetRight = -18; OffsetTop = 14;
        MouseFilter = MouseFilterEnum.Ignore;

        BuildResources();
        BuildVersus();

        SetGold(0, 0);
        SetTickProgress(0f);
        SetSpecial(IconKind.Stone, "", 0, 0);
        SetCastle(0, "", 0, 0);
        SetCastle(1, "", 0, 0);
        SetUnits(0, 0);
        SetScore(0, 0, 1);
        SetMatchTime(0);
    }

    private void BuildResources()
    {
        // Panels stop the mouse: a click on the HUD must not select what stands behind it.
        var panel = new PanelContainer { Name = "Resources", MouseFilter = MouseFilterEnum.Stop };
        panel.SetAnchorsAndOffsetsPreset(LayoutPreset.TopLeft);
        AddChild(panel);

        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 18);
        panel.AddChild(row);

        // Gold and income.
        var goldBox = new HBoxContainer { MouseFilter = MouseFilterEnum.Stop };
        _goldBox = goldBox;
        goldBox.AddChild(new Icon(IconKind.Gold, 34f) { SizeFlagsVertical = SizeFlags.ShrinkCenter });
        var goldColumn = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        goldColumn.AddThemeConstantOverride("separation", -2);
        _gold = new Label { ThemeTypeVariation = "ValueLabel", CustomMinimumSize = new Vector2(78, 0) };
        _income = new Label { ThemeTypeVariation = "DimLabel", CustomMinimumSize = new Vector2(112, 0) };
        goldColumn.AddChild(_gold);
        goldColumn.AddChild(_income);
        goldBox.AddChild(goldColumn);
        row.AddChild(goldBox);

        // Next gold tick.
        var tickColumn = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsVertical = SizeFlags.ShrinkCenter };
        tickColumn.AddChild(new Label { Text = Loc.T("hud.next.income"), ThemeTypeVariation = "DimLabel" });
        _tick = new ProgressBar
        {
            MinValue = 0, MaxValue = 1, Step = 0, ShowPercentage = false,
            CustomMinimumSize = new Vector2(120, 10), MouseFilter = MouseFilterEnum.Ignore,
        };
        tickColumn.AddChild(_tick);
        row.AddChild(tickColumn);

        row.AddChild(new VSeparator { MouseFilter = MouseFilterEnum.Ignore, Modulate = new Color(1, 1, 1, 0.35f) });

        // Special resource of the race.
        var specialBox = new HBoxContainer { MouseFilter = MouseFilterEnum.Stop };
        _specialBox = specialBox;
        _specialIcon = new Icon(IconKind.Stone, 30f) { SizeFlagsVertical = SizeFlags.ShrinkCenter };
        _special = new Label { ThemeTypeVariation = "ValueLabel", SizeFlagsVertical = SizeFlags.ShrinkCenter };
        specialBox.AddChild(_specialIcon);
        specialBox.AddChild(_special);
        row.AddChild(specialBox);
    }

    private void BuildVersus()
    {
        var panel = new PanelContainer { Name = "Versus", MouseFilter = MouseFilterEnum.Stop };
        panel.SetAnchorsAndOffsetsPreset(LayoutPreset.CenterTop);
        panel.GrowHorizontal = GrowDirection.Both;
        AddChild(panel);

        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 16);
        panel.AddChild(row);

        row.AddChild(CastleColumn(0));

        var middle = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.Center };
        middle.AddThemeConstantOverride("separation", 0);
        var pipRow = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.Center };
        pipRow.AddThemeConstantOverride("separation", 4);
        for (var i = 0; i < 2; i++) pipRow.AddChild(_pips[0][i] = new Icon(IconKind.Round, 18f));
        _round = new Label { ThemeTypeVariation = "TitleLabel", HorizontalAlignment = HorizontalAlignment.Center, CustomMinimumSize = new Vector2(120, 0) };
        pipRow.AddChild(_round);
        for (var i = 0; i < 2; i++) pipRow.AddChild(_pips[1][i] = new Icon(IconKind.Round, 18f));
        middle.AddChild(pipRow);
        _time = new Label { ThemeTypeVariation = "DimLabel", HorizontalAlignment = HorizontalAlignment.Center };
        middle.AddChild(_time);
        row.AddChild(middle);

        row.AddChild(CastleColumn(1));
    }

    private Control CastleColumn(int player)
    {
        var team = TeamColors.Of(TeamColors.OfPlayer(player));
        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", 2);

        var header = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Alignment = player == 0 ? BoxContainer.AlignmentMode.Begin : BoxContainer.AlignmentMode.End };
        var icon = new Icon(IconKind.Castle, 22f, team.Lightened(0.15f)) { SizeFlagsVertical = SizeFlags.ShrinkCenter };
        _castleNames[player] = new Label { ThemeTypeVariation = "SmallLabel" };
        _units[player] = new Label
        {
            ThemeTypeVariation = "DimLabel", SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Stop,
            HorizontalAlignment = player == 0 ? HorizontalAlignment.Right : HorizontalAlignment.Left, TooltipText = Loc.T("hud.units.tip"),
        };
        if (player == 0) { header.AddChild(icon); header.AddChild(_castleNames[player]); header.AddChild(_units[player]); }
        else { header.AddChild(_units[player]); header.AddChild(_castleNames[player]); header.AddChild(icon); }
        column.AddChild(header);

        var bar = new ProgressBar
        {
            MinValue = 0, MaxValue = 1, Step = 0, ShowPercentage = false,
            CustomMinimumSize = new Vector2(300, 22), MouseFilter = MouseFilterEnum.Ignore,
            FillMode = (int)(player == 0 ? ProgressBar.FillModeEnum.BeginToEnd : ProgressBar.FillModeEnum.EndToBegin),
        };
        bar.AddThemeStyleboxOverride("fill", UiTheme.Bar(team, team.Lightened(0.35f), 1));
        var text = new Label
        {
            Name = "Text", ThemeTypeVariation = "SmallLabel", HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center, MouseFilter = MouseFilterEnum.Ignore,
        };
        text.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        text.AddThemeFontOverride("font", UiTheme.BodyBold);
        bar.AddChild(text);
        _castleBars[player] = bar;
        column.AddChild(bar);
        return column;
    }

    // ------------------------------------------------------------------ API

    public void SetGold(int gold, int incomePerTick)
    {
        _gold.Text = gold.ToString();
        _income.Text = "+" + incomePerTick;
    }

    /// <summary>Gold, income and the countdown to the next income tick.</summary>
    public void SetGold(int gold, int incomePerTick, double secondsToTick, double tickSeconds)
    {
        var seconds = (int)System.Math.Ceiling(secondsToTick);
        if (gold != _shownGold) _gold.Text = gold.ToString();
        if (incomePerTick != _shownIncome || seconds != _shownSeconds)
        {
            _income.Text = Loc.T("hud.income", incomePerTick, Loc.Time(seconds));
            _goldBox.TooltipText = Loc.T("hud.income.tip", gold, incomePerTick, Loc.Time(tickSeconds));
        }
        _shownGold = gold;
        _shownIncome = incomePerTick;
        _shownSeconds = seconds;
        SetTickProgress(tickSeconds > 0 ? (float)(1.0 - secondsToTick / tickSeconds) : 0f);
    }

    /// <summary>0 = a gold tick just happened, 1 = the next one is due.</summary>
    public void SetTickProgress(float progress) => _tick.Value = Mathf.Clamp(progress, 0f, 1f);

    public void SetSpecial(IconKind icon, string name, int amount, int cap)
    {
        _specialIcon.Kind = icon;
        _special.Text = cap > 0 ? $"{amount} / {cap}" : amount.ToString();
        _specialBox.TooltipText = name.Length == 0 ? "" : cap > 0 ? Loc.T("hud.special.tip", name, amount, cap) : Loc.T("hud.special.tip.none", name);
    }

    public void SetCastle(int player, string name, int hp, int maxHp)
    {
        _castleNames[player].Text = name;
        _castleBars[player].Value = maxHp > 0 ? (double)hp / maxHp : 0;
        _castleBars[player].GetNode<Label>("Text").Text = maxHp > 0 ? $"{Mathf.Max(hp, 0)} / {maxHp}" : "";
    }

    /// <summary>Living units of player 0 and player 1.</summary>
    public void SetUnits(int units0, int units1)
    {
        _units[0].Text = Loc.T("hud.units", units0);
        _units[1].Text = Loc.T("hud.units", units1);
    }

    /// <summary>Rounds won per player (best of three) and the current round number.</summary>
    public void SetScore(int wins0, int wins1, int round)
    {
        for (var i = 0; i < 2; i++)
        {
            // Player 0 fills its pips from the centre outwards (right to left), player 1 left to right.
            var won0 = (1 - i) < wins0;
            _pips[0][i].Kind = won0 ? IconKind.RoundWon : IconKind.Round;
            _pips[0][i].Tint = Palette.TeamBlue.Lightened(0.15f);
            var won1 = i < wins1;
            _pips[1][i].Kind = won1 ? IconKind.RoundWon : IconKind.Round;
            _pips[1][i].Tint = Palette.TeamRed.Lightened(0.1f);
        }
        _round.Text = Loc.T("hud.round", round);
    }

    /// <summary>Round time; with a limit, the last minute counts down in the warning colour.</summary>
    public void SetMatchTime(double seconds, double limitSeconds = 0)
    {
        var left = limitSeconds - seconds;
        if (limitSeconds > 0 && left <= 60)
        {
            _time.Text = Loc.T("hud.time.left", Loc.Time(System.Math.Max(left, 0)));
            _time.AddThemeColorOverride("font_color", Palette.Danger.Lightened(0.2f));
            return;
        }
        var s = (int)seconds;
        _time.Text = $"{s / 60}:{s % 60:00}";
        _time.RemoveThemeColorOverride("font_color");
    }
}
