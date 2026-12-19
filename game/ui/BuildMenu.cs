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
        public Label Key = null!;
        public Icon SpecialIcon = null!;
        public ColorRect Stripe = null!;
        public bool Affordable = true;
        public string Category = "";
    }

    private readonly List<Entry> _entries = new();
    private readonly List<string> _categories = new();
    private readonly Dictionary<string, Button> _tabButtons = new();
    private HBoxContainer _tabs = null!;
    private HBoxContainer _row = null!;
    private RaceDef? _race;
    private Func<int, string> _hotkeyLabel = _ => "";

    /// <summary>
    /// A race with more buildings than fit one row gets one tab per category (config/client.json
    /// "build_menu"); the number keys then belong to the buttons of the open tab and Tab goes to
    /// the next one. Switch --menu-tabs=N forces the limit, to try the tabs with a small menu.
    /// </summary>
    public bool Tabbed { get; private set; }
    /// <summary>The category whose buttons are shown (tabbed menu only).</summary>
    public string Category { get; private set; } = "";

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
        OffsetBottom = -BottomGap;
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 6);
        AddChild(column);
        _tabs = new HBoxContainer { Visible = false };
        _tabs.AddThemeConstantOverride("separation", 6);
        column.AddChild(_tabs);
        _row = new HBoxContainer();
        _row.AddThemeConstantOverride("separation", 8);
        column.AddChild(_row);
    }

    private static string CategoryId(BuildingDef def) => def.Category.ToString().ToLowerInvariant();

    private static Color CategoryColor(string category)
    {
        var colors = App.ClientConfig.Section("build_menu");
        if (colors.ValueKind == System.Text.Json.JsonValueKind.Object && colors.TryGetProperty("category_colors", out var map)
            && map.ValueKind == System.Text.Json.JsonValueKind.Object && map.TryGetProperty(category, out var hex) && hex.GetString() is { } text)
            return new Color(text);
        return new Color("8a8f99");
    }

    public static IconKind IconOfSpecial(RaceDef race) => race.SpecialResourceId == "sap" ? IconKind.Sap : IconKind.Stone;

    public void SetRace(RaceDef race, Func<int, string> hotkeyLabel)
    {
        _race = race;
        _hotkeyLabel = hotkeyLabel;
        SpecialIcon = IconOfSpecial(race);
        foreach (var e in _entries) e.Button.QueueFree();
        _entries.Clear();
        foreach (var tab in _tabs.GetChildren()) tab.QueueFree();
        _tabButtons.Clear();
        _categories.Clear();
        for (var i = 0; i < race.BuildMenu.Count; i++)
        {
            var def = race.BuildMenu[i];
            var entry = new Entry { Def = def, Category = CategoryId(def) };
            var button = new Button { Name = def.Id, CustomMinimumSize = new Vector2(124, 96), ToggleMode = true, FocusMode = FocusModeEnum.None, ClipContents = true };
            entry.Button = button;

            entry.Stripe = new ColorRect { Color = CategoryColor(entry.Category), MouseFilter = MouseFilterEnum.Ignore };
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
            entry.Key = key;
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

        // Categories in the configured order, then whatever else the data brings, in menu order.
        var settings = App.ClientConfig.Section("build_menu");
        if (settings.ValueKind == System.Text.Json.JsonValueKind.Object && settings.TryGetProperty("category_order", out var order)
            && order.ValueKind == System.Text.Json.JsonValueKind.Array)
            foreach (var item in order.EnumerateArray())
                if (item.GetString() is { } id && !_categories.Contains(id) && _entries.Exists(e => e.Category == id)) _categories.Add(id);
        foreach (var e in _entries)
            if (!_categories.Contains(e.Category)) _categories.Add(e.Category);

        var limit = 10;
        if (settings.ValueKind == System.Text.Json.JsonValueKind.Object && settings.TryGetProperty("tabs_above", out var above) && above.TryGetInt32(out var n)) limit = n;
        limit = App.Main.Instance.Args.GetInt("menu-tabs", limit);
        Tabbed = _entries.Count > limit && _categories.Count > 1;
        _tabs.Visible = Tabbed;
        if (Tabbed)
        {
            foreach (var category in _categories)
            {
                var tab = new Button
                {
                    Name = "tab_" + category, Text = Loc.Named("category", category), ToggleMode = true, FocusMode = FocusModeEnum.None,
                    CustomMinimumSize = new Vector2(132, 34),
                };
                tab.AddThemeFontSizeOverride("font_size", 17);
                var stripe = new ColorRect { Color = CategoryColor(category), MouseFilter = MouseFilterEnum.Ignore };
                stripe.SetAnchorsAndOffsetsPreset(LayoutPreset.BottomWide);
                stripe.OffsetLeft = 8; stripe.OffsetRight = -8; stripe.OffsetTop = -5; stripe.OffsetBottom = -2;
                tab.AddChild(stripe);
                tab.Pressed += () => ShowCategory(category);
                _tabs.AddChild(tab);
                _tabButtons[category] = tab;
            }
            var hint = new Label { Text = Loc.T("menu.tab.hint"), ThemeTypeVariation = "DimLabel", SizeFlagsVertical = SizeFlags.ShrinkCenter };
            hint.AddThemeFontSizeOverride("font_size", 15);
            _tabs.AddChild(hint);
        }
        ShowCategory(_categories.Count > 0 ? _categories[0] : "");
    }

    /// <summary>Opens a category's tab (no effect on a menu without tabs, where everything is shown).</summary>
    public void ShowCategory(string category)
    {
        Category = category;
        var position = 0;
        foreach (var e in _entries)
        {
            var shown = !Tabbed || e.Category == category;
            e.Button.Visible = shown;
            if (shown) e.Key.Text = _hotkeyLabel(position++);
        }
        foreach (var (id, tab) in _tabButtons) tab.SetPressedNoSignal(id == category);
        Reanchor();
    }

    /// <summary>Keeps the panel centred on the bottom edge when the number of buttons shown changes.</summary>
    private void Reanchor()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.CenterBottom, LayoutPresetMode.Minsize);
        OffsetTop -= BottomGap;
        OffsetBottom -= BottomGap;
    }

    private const float BottomGap = 14f;

    /// <summary>The next (or previous) tab, round and round.</summary>
    public void NextCategory(int step = 1)
    {
        if (!Tabbed || _categories.Count == 0) return;
        var index = (_categories.IndexOf(Category) + step + _categories.Count) % _categories.Count;
        ShowCategory(_categories[index]);
    }

    public override void _UnhandledKeyInput(InputEvent e)
    {
        if (!Tabbed || !IsVisibleInTree() || e is not InputEventKey { Pressed: true, Echo: false, PhysicalKeycode: Godot.Key.Tab } key) return;
        NextCategory(key.ShiftPressed ? -1 : 1);
        GetViewport().SetInputAsHandled();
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

    /// <summary>The building on the button at this place among the buttons that are shown (what a number key means).</summary>
    public BuildingDef? DefAt(int index)
    {
        foreach (var e in _entries)
        {
            if (Tabbed && e.Category != Category) continue;
            if (index-- == 0) return e.Def;
        }
        return null;
    }

    /// <summary>Whether a building's button is on the open tab.</summary>
    public bool IsShown(BuildingDef def) => !Tabbed || CategoryId(def) == Category;

    /// <summary>The tab that holds a building's button; null when the menu has no tabs.</summary>
    public Control? TabOf(BuildingDef def) => Tabbed && _tabButtons.TryGetValue(CategoryId(def), out var tab) ? tab : null;

    /// <summary>The button of a building (for the hover card's position and for the playtest bot's clicks).</summary>
    public Control? ButtonOf(BuildingDef def)
    {
        foreach (var e in _entries)
            if (e.Def == def) return e.Button;
        return null;
    }
}
