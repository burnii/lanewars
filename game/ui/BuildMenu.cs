using System;
using System.Collections.Generic;
using Godot;
using LaneWars.Sim;
using LaneWars.World;

namespace LaneWars.Ui;

/// <summary>
/// A card with details that appears next to whatever the mouse rests on (build buttons, upgrade
/// buttons). Filled from <see cref="Describe"/>.
/// </summary>
public sealed partial class HoverCard : PanelContainer
{
    private Label _title = null!;
    private HBoxContainer _costRow = null!;
    private Label _gold = null!;
    private Icon _specialIcon = null!;
    private Label _special = null!;
    private VBoxContainer _lines = null!;
    private Label _reason = null!;
    private object? _shownFor;

    public override void _Ready()
    {
        Name = "HoverCard";
        Visible = false;
        MouseFilter = MouseFilterEnum.Ignore;
        ThemeTypeVariation = "TooltipPanel";
        AddThemeStyleboxOverride("panel", UiTheme.Panel(new Color(Palette.Ink, 0.96f), UiTheme.PanelEdge, 1, 8, 14, shadow: true));
        CustomMinimumSize = new Vector2(380, 0);
        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", 3);
        AddChild(column);

        var head = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        _title = new Label { ThemeTypeVariation = "TitleLabel", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _title.AddThemeFontSizeOverride("font_size", 22);
        head.AddChild(_title);
        _costRow = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        _costRow.AddThemeConstantOverride("separation", 4);
        _costRow.AddChild(new Icon(IconKind.Gold, 22f) { SizeFlagsVertical = SizeFlags.ShrinkCenter });
        _gold = new Label { ThemeTypeVariation = "ValueLabel" };
        _gold.AddThemeFontSizeOverride("font_size", 22);
        _costRow.AddChild(_gold);
        _specialIcon = new Icon(IconKind.Stone, 22f) { SizeFlagsVertical = SizeFlags.ShrinkCenter };
        _special = new Label { ThemeTypeVariation = "ValueLabel" };
        _special.AddThemeFontSizeOverride("font_size", 22);
        _costRow.AddChild(_specialIcon);
        _costRow.AddChild(_special);
        head.AddChild(_costRow);
        column.AddChild(head);

        _lines = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        _lines.AddThemeConstantOverride("separation", 1);
        column.AddChild(_lines);
        _reason = new Label { Visible = false };
        _reason.AddThemeColorOverride("font_color", Palette.Danger);
        _reason.AddThemeFontOverride("font", UiTheme.BodyBold);
        column.AddChild(_reason);
    }

    public object? ShownFor => Visible ? _shownFor : null;

    /// <param name="anchor">The control the card belongs to; the card sits above it, or with <paramref name="beside"/> to its right.</param>
    public void ShowCard(object key, string title, int gold, int special, IconKind specialIcon,
        List<(string Text, LineKind Kind)> lines, string reason, Rect2 anchor, bool beside = false)
    {
        _shownFor = key;
        _title.Text = title;
        _costRow.Visible = gold > 0 || special > 0;
        _gold.Text = gold.ToString();
        _specialIcon.Visible = _special.Visible = special > 0;
        _specialIcon.Kind = specialIcon;
        _special.Text = special.ToString();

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
                label = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(360, 0), MouseFilter = MouseFilterEnum.Ignore };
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
        _reason.Text = reason;
        _reason.Visible = reason.Length > 0;

        Visible = true;
        ResetSize();
        var size = GetCombinedMinimumSize();
        var view = GetViewportRect().Size;
        var x = Mathf.Clamp(anchor.GetCenter().X - size.X / 2f, 10f, Mathf.Max(10f, view.X - size.X - 10f));
        var y = anchor.Position.Y - size.Y - 12f;
        if (y < 10f) y = Mathf.Min(anchor.End.Y + 12f, view.Y - size.Y - 10f);
        if (beside)
        {
            x = Mathf.Min(anchor.End.X + 12f, Mathf.Max(10f, view.X - size.X - 10f));
            y = Mathf.Clamp(anchor.End.Y - size.Y, 10f, Mathf.Max(10f, view.Y - size.Y - 10f));
        }
        Position = new Vector2(x, y);
    }

    public void HideCard(object? key = null)
    {
        if (key != null && !ReferenceEquals(key, _shownFor)) return;
        Visible = false;
        _shownFor = null;
    }
}

/// <summary>
/// The row of building buttons at the bottom of the screen: name, cost, hotkey. A building the
/// player cannot pay for is dimmed and says why in its hover card; clicking it reports the
/// reason instead of doing nothing.
/// </summary>
public sealed partial class BuildMenu : PanelContainer
{
    private sealed class Entry
    {
        public BuildingDef Def = null!;
        public Button Button = null!;
        public Label Gold = null!;
        public Label Special = null!;
        public Icon SpecialIcon = null!;
        public ColorRect Stripe = null!;
        public bool Affordable = true;
    }

    private readonly List<Entry> _entries = new();
    private HBoxContainer _row = null!;
    private RaceDef? _race;

    public event Action<BuildingDef>? Chosen;
    /// <summary>The mouse rests on a building's button (null: it left).</summary>
    public event Action<BuildingDef?>? Hovered;

    public IconKind SpecialIcon { get; private set; } = IconKind.Stone;

    public override void _Ready()
    {
        Name = "BuildMenu";
        SetAnchorsAndOffsetsPreset(LayoutPreset.CenterBottom);
        GrowHorizontal = GrowDirection.Both;
        GrowVertical = GrowDirection.Begin;
        OffsetBottom = -14;
        _row = new HBoxContainer();
        _row.AddThemeConstantOverride("separation", 8);
        AddChild(_row);
    }

    public static IconKind IconOfSpecial(RaceDef race) => race.SpecialResourceId == "sap" ? IconKind.Sap : IconKind.Stone;

    private static Color CategoryColor(BuildingCategory category) => category switch
    {
        BuildingCategory.Military => new Color("c8584a"),
        BuildingCategory.Economy => new Color("e0b84e"),
        BuildingCategory.Support => new Color("7fb86a"),
        _ => new Color("8a8f99"),
    };

    public void SetRace(RaceDef race, Func<int, string> hotkeyLabel)
    {
        _race = race;
        SpecialIcon = IconOfSpecial(race);
        foreach (var e in _entries) e.Button.QueueFree();
        _entries.Clear();
        for (var i = 0; i < race.BuildMenu.Count; i++)
        {
            var def = race.BuildMenu[i];
            var entry = new Entry { Def = def };
            var button = new Button { Name = def.Id, CustomMinimumSize = new Vector2(124, 96), ToggleMode = true, FocusMode = FocusModeEnum.None, ClipContents = true };
            entry.Button = button;

            entry.Stripe = new ColorRect { Color = CategoryColor(def.Category), MouseFilter = MouseFilterEnum.Ignore };
            entry.Stripe.SetAnchorsAndOffsetsPreset(LayoutPreset.TopWide);
            entry.Stripe.OffsetLeft = 6; entry.Stripe.OffsetRight = -6; entry.Stripe.OffsetTop = 4; entry.Stripe.OffsetBottom = 8;
            button.AddChild(entry.Stripe);

            var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            column.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            column.OffsetLeft = 6; column.OffsetRight = -6; column.OffsetTop = 9; column.OffsetBottom = -5;
            column.AddThemeConstantOverride("separation", 0);
            button.AddChild(column);

            var top = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            var key = new Label { Text = hotkeyLabel(i), ThemeTypeVariation = "DimLabel", SizeFlagsHorizontal = SizeFlags.ExpandFill };
            key.AddThemeFontSizeOverride("font_size", 15);
            var tier = new Label { Text = new string('I', Mathf.Clamp(def.Tier, 1, 3)), ThemeTypeVariation = "DimLabel" };
            tier.AddThemeFontSizeOverride("font_size", 15);
            top.AddChild(key);
            top.AddChild(tier);
            column.AddChild(top);

            var name = new Label
            {
                Text = def.Name, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                AutowrapMode = TextServer.AutowrapMode.WordSmart, SizeFlagsVertical = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore,
            };
            name.AddThemeFontOverride("font", UiTheme.BodyBold);
            name.AddThemeFontSizeOverride("font_size", 17);
            name.AddThemeConstantOverride("line_spacing", -4);
            column.AddChild(name);

            var cost = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.Center };
            cost.AddThemeConstantOverride("separation", 3);
            cost.AddChild(new Icon(IconKind.Gold, 17f) { SizeFlagsVertical = SizeFlags.ShrinkCenter });
            entry.Gold = new Label { ThemeTypeVariation = "SmallLabel" };
            cost.AddChild(entry.Gold);
            entry.SpecialIcon = new Icon(SpecialIcon, 17f) { SizeFlagsVertical = SizeFlags.ShrinkCenter, Visible = def.SpecialCost > 0 };
            entry.Special = new Label { ThemeTypeVariation = "SmallLabel", Text = def.SpecialCost.ToString(), Visible = def.SpecialCost > 0 };
            cost.AddChild(entry.SpecialIcon);
            cost.AddChild(entry.Special);
            column.AddChild(cost);

            button.Pressed += () => Chosen?.Invoke(def);
            button.MouseEntered += () => Hovered?.Invoke(def);
            button.MouseExited += () => Hovered?.Invoke(null);
            _row.AddChild(button);
            _entries.Add(entry);
        }
        Visible = _entries.Count > 0;
    }

    /// <summary>Updates prices, the dimming of what cannot be paid, and which button is "in hand".</summary>
    public void Refresh(PlayerState player, BuildingDef? placing, bool roundRunning)
    {
        foreach (var e in _entries)
        {
            var gold = player.GetGoldCost(e.Def);
            e.Gold.Text = gold.ToString();
            var enoughGold = player.Gold >= gold;
            var enoughSpecial = player.Special >= e.Def.SpecialCost;
            e.Affordable = enoughGold && enoughSpecial && roundRunning;
            e.Gold.AddThemeColorOverride("font_color", enoughGold ? UiTheme.Text : Palette.Danger.Lightened(0.15f));
            e.Special.AddThemeColorOverride("font_color", enoughSpecial ? UiTheme.Text : Palette.Danger.Lightened(0.15f));
            e.Button.Modulate = e.Affordable ? Colors.White : new Color(0.74f, 0.74f, 0.8f, 1f);
            e.Button.SetPressedNoSignal(placing == e.Def);
        }
    }

    public int Count => _entries.Count;
    public BuildingDef? DefAt(int index) => index >= 0 && index < _entries.Count ? _entries[index].Def : null;

    /// <summary>The button of a building (for the hover card's position and for the playtest bot's clicks).</summary>
    public Control? ButtonOf(BuildingDef def)
    {
        foreach (var e in _entries)
            if (e.Def == def) return e.Button;
        return null;
    }
}
