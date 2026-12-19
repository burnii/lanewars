using System;
using System.Collections.Generic;
using Godot;
using LaneWars.World;

namespace LaneWars.Ui;

/// <summary>One short line near the bottom of the screen that fades by itself ("Not enough gold").</summary>
public sealed partial class MessageLine : PanelContainer
{
    private Label _label = null!;
    private float _left;

    public override void _Ready()
    {
        Name = "Message";
        Visible = false;
        MouseFilter = MouseFilterEnum.Ignore;
        ThemeTypeVariation = "PlaquePanel";
        SetAnchorsAndOffsetsPreset(LayoutPreset.CenterBottom);
        GrowHorizontal = GrowDirection.Both;
        GrowVertical = GrowDirection.Begin;
        OffsetBottom = -150;
        _label = new Label { HorizontalAlignment = HorizontalAlignment.Center };
        _label.AddThemeFontOverride("font", UiTheme.BodyBold);
        AddChild(_label);
    }

    public string Current => Visible ? _label.Text : "";

    public void Say(string text, bool bad = true, float seconds = 2.2f)
    {
        if (text.Length == 0) return;
        _held = false;
        _label.Text = text;
        _label.AddThemeColorOverride("font_color", bad ? Palette.Danger.Lightened(0.25f) : UiTheme.Text);
        _left = seconds;
        Modulate = Colors.White;
        Visible = true;
        ResetSize();
    }

    /// <summary>Shows a line that stays until <see cref="Release"/> (the "Paused" notice).</summary>
    public void Hold(string text, bool bad = false)
    {
        Say(text, bad, seconds: 1f);
        _held = true;
    }

    public void Release()
    {
        if (!_held) return;
        _held = false;
        Visible = false;
    }

    private bool _held;

    public override void _Process(double delta)
    {
        if (!Visible || _held) return;
        _left -= (float)delta;
        if (_left < 0.4f) Modulate = new Color(1, 1, 1, Mathf.Max(_left / 0.4f, 0f));
        if (_left <= 0f) Visible = false;
    }
}

/// <summary>Large words across the middle of the screen: round start, round result, the countdown between rounds.</summary>
public sealed partial class Banner : Control
{
    private Label _title = null!;
    private Label _sub = null!;
    private PanelContainer _panel = null!;
    private float _left;
    private bool _sticky;

    public override void _Ready()
    {
        Name = "Banner";
        Visible = false;
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _panel = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
        _panel.AddThemeStyleboxOverride("panel", UiTheme.Panel(new Color(Palette.Ink, 0.72f), UiTheme.PanelEdge, 2, 12, 26, shadow: true));
        _panel.SetAnchorsAndOffsetsPreset(LayoutPreset.Center);
        _panel.GrowHorizontal = GrowDirection.Both;
        _panel.GrowVertical = GrowDirection.Both;
        _panel.OffsetTop = -230; _panel.OffsetBottom = -230;
        AddChild(_panel);
        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", 2);
        _panel.AddChild(column);
        _title = new Label { ThemeTypeVariation = "TitleLabel", HorizontalAlignment = HorizontalAlignment.Center };
        _title.AddThemeFontSizeOverride("font_size", 54);
        _sub = new Label { HorizontalAlignment = HorizontalAlignment.Center, CustomMinimumSize = new Vector2(520, 0) };
        column.AddChild(_title);
        column.AddChild(_sub);
    }

    public string Title => Visible ? _title.Text : "";

    /// <param name="seconds">How long it stays; 0 = until <see cref="HideBanner"/> or the next call.</param>
    public void ShowBanner(string title, string sub, Color? color = null, float seconds = 3f)
    {
        _title.Text = title;
        _title.AddThemeColorOverride("font_color", color ?? UiTheme.Accent);
        _sub.Text = sub;
        _sub.Visible = sub.Length > 0;
        _sticky = seconds <= 0f;
        _left = seconds;
        Modulate = Colors.White;
        Visible = true;
        _panel.ResetSize();
    }

    public void SetSub(string sub)
    {
        _sub.Text = sub;
        _sub.Visible = sub.Length > 0;
    }

    public void HideBanner() => Visible = false;

    public override void _Process(double delta)
    {
        if (!Visible || _sticky) return;
        _left -= (float)delta;
        if (_left < 0.5f) Modulate = new Color(1, 1, 1, Mathf.Max(_left / 0.5f, 0f));
        if (_left <= 0f) Visible = false;
    }
}

/// <summary>Pause, speed and menu buttons at the top right.</summary>
public sealed partial class SpeedBar : PanelContainer
{
    private Button _pause = null!;
    private readonly List<(float Speed, Button Button)> _speeds = new();

    public event Action? PauseToggled;
    public event Action<float>? SpeedChosen;
    public event Action? MenuPressed;

    /// <summary>The speeds on offer, slowest first (config/client.json "match" → "speeds").</summary>
    public float[] Speeds { get; private set; } = { 1f, 2f, 4f };

    public override void _Ready()
    {
        Name = "SpeedBar";
        SetAnchorsAndOffsetsPreset(LayoutPreset.TopRight);
        GrowHorizontal = GrowDirection.Begin;
        OffsetRight = -18;
        OffsetTop = 14;
        var config = App.ClientConfig.Section("match");
        if (config.ValueKind == System.Text.Json.JsonValueKind.Object && config.TryGetProperty("speeds", out var speeds) && speeds.ValueKind == System.Text.Json.JsonValueKind.Array)
        {
            var list = new List<float>();
            foreach (var s in speeds.EnumerateArray())
                if (s.ValueKind == System.Text.Json.JsonValueKind.Number && s.GetSingle() > 0f) list.Add(s.GetSingle());
            if (list.Count > 0) Speeds = list.ToArray();
        }

        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 6);
        AddChild(row);
        _pause = Small("II", Loc.T("hud.speed.pause"));
        _pause.ToggleMode = true;
        _pause.Pressed += () => PauseToggled?.Invoke();
        row.AddChild(_pause);
        foreach (var speed in Speeds)
        {
            var text = speed.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + "x";
            var button = Small(text, Loc.T("hud.speed.tip", speed.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)));
            button.ToggleMode = true;
            var chosen = speed;
            button.Pressed += () => SpeedChosen?.Invoke(chosen);
            row.AddChild(button);
            _speeds.Add((speed, button));
        }
        var menu = Small(Loc.T("hud.menu"), Loc.T("hud.menu.tip"));
        menu.CustomMinimumSize = new Vector2(76, 40);
        menu.Pressed += () => MenuPressed?.Invoke();
        row.AddChild(menu);
    }

    private static Button Small(string text, string tip)
    {
        var b = new Button { Text = text, TooltipText = tip, CustomMinimumSize = new Vector2(46, 40), FocusMode = FocusModeEnum.None };
        b.AddThemeFontSizeOverride("font_size", 18);
        return b;
    }

    public void SetState(bool paused, float speed)
    {
        _pause.SetPressedNoSignal(paused);
        foreach (var (s, button) in _speeds) button.SetPressedNoSignal(!paused && Mathf.IsEqualApprox(s, speed));
    }
}

/// <summary>A dimmed screen with a centred panel of buttons; the base of the pause menu, start screen and end screen.</summary>
public partial class Modal : Control
{
    protected VBoxContainer Column = null!;
    protected PanelContainer Box = null!;
    private ColorRect _shade = null!;

    protected virtual float ShadeAlpha => 0.55f;

    public override void _Ready()
    {
        Visible = false;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
        _shade = new ColorRect { Color = new Color(Palette.Ink, ShadeAlpha), MouseFilter = MouseFilterEnum.Ignore };
        _shade.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(_shade);
        Box = new PanelContainer();
        Box.AddThemeStyleboxOverride("panel", UiTheme.Panel(UiTheme.PanelFill, UiTheme.PanelEdge, 2, 12, 28, shadow: true));
        Box.SetAnchorsAndOffsetsPreset(LayoutPreset.Center);
        Box.GrowHorizontal = GrowDirection.Both;
        Box.GrowVertical = GrowDirection.Both;
        AddChild(Box);
        Column = new VBoxContainer();
        Column.AddThemeConstantOverride("separation", 10);
        Box.AddChild(Column);
    }

    protected Label Heading(string text, int size = 40)
    {
        var label = new Label { Text = text, ThemeTypeVariation = "TitleLabel", HorizontalAlignment = HorizontalAlignment.Center };
        label.AddThemeFontSizeOverride("font_size", size);
        Column.AddChild(label);
        return label;
    }

    protected Button Add(string name, string text, Action pressed, Container? into = null)
    {
        var button = new Button { Name = name, Text = text, CustomMinimumSize = new Vector2(300, 48), FocusMode = FocusModeEnum.None };
        button.Pressed += () =>
        {
            Game.PlacementController.Sfx("button_click");
            pressed();
        };
        (into ?? Column).AddChild(button);
        return button;
    }

    public Button? Find(string name) => FindChild(name, true, false) as Button;

    public void Open()
    {
        Visible = true;
        Box.ResetSize();
    }

    public void Close() => Visible = false;
}

public sealed partial class PauseMenu : Modal
{
    private Button _numbers = null!;
    private Button _music = null!;

    public event Action? Resume;
    public event Action? Restart;
    public event Action? Back;
    public event Action? Quit;
    public event Action? ToggleNumbers;
    public event Action? ToggleMusic;
    public event Action? ToggleShake;
    private Button _shake = null!;

    public override void _Ready()
    {
        base._Ready();
        Name = "PauseMenu";
        Heading(Loc.T("pause.title"));
        Add("Resume", Loc.T("pause.resume"), () => Resume?.Invoke());
        _numbers = Add("Numbers", "", () => ToggleNumbers?.Invoke());
        _music = Add("Music", "", () => ToggleMusic?.Invoke());
        _shake = Add("Shake", "", () => ToggleShake?.Invoke());
        Add("Restart", Loc.T("pause.restart"), () => Restart?.Invoke());
        Add("Back", Loc.T("pause.back"), () => Back?.Invoke());
        Add("Quit", Loc.T("pause.quit"), () => Quit?.Invoke());
    }

    public void SetOptions(bool numbers, bool music)
    {
        _shake.Text = Loc.T(Cameras.StrategyCamera.ShakeEnabled ? "pause.shake.on" : "pause.shake.off");
        _numbers.Text = Loc.T(numbers ? "pause.numbers.on" : "pause.numbers.off");
        _music.Text = Loc.T(music ? "pause.music.on" : "pause.music.off");
    }
}

/// <summary>The first screen: who plays whom, then start.</summary>
public sealed partial class StartScreen : Modal
{
    private readonly Dictionary<string, List<(string Id, Button Button)>> _groups = new();
    private readonly Dictionary<string, string> _chosen = new();

    public event Action? Start;
    public event Action? Quit;

    protected override float ShadeAlpha => 0.35f;

    public override void _Ready()
    {
        base._Ready();
        Name = "StartScreen";
        Heading(Loc.T("start.title"), 64);
        var sub = new Label { Text = Loc.T("start.subtitle"), HorizontalAlignment = HorizontalAlignment.Center, ThemeTypeVariation = "DimLabel" };
        sub.AddThemeFontSizeOverride("font_size", 20);
        Column.AddChild(sub);
        Column.AddChild(new Control { CustomMinimumSize = new Vector2(0, 8) });
    }

    /// <summary>Adds a row of choices; the first entry (or <paramref name="initial"/>) starts selected.</summary>
    public void AddChoice(string group, string label, IReadOnlyList<(string Id, string Name)> options, string initial = "")
    {
        var row = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        row.AddThemeConstantOverride("separation", 8);
        var caption = new Label { Text = label, CustomMinimumSize = new Vector2(170, 0), HorizontalAlignment = HorizontalAlignment.Right, ThemeTypeVariation = "DimLabel", SizeFlagsVertical = SizeFlags.ShrinkCenter };
        caption.AddThemeFontSizeOverride("font_size", 20);
        row.AddChild(caption);
        var list = new List<(string, Button)>();
        foreach (var (id, name) in options)
        {
            var button = new Button { Name = $"{group}_{id}", Text = name, ToggleMode = true, CustomMinimumSize = new Vector2(170, 46), FocusMode = FocusModeEnum.None };
            var chosen = id;
            button.Pressed += () =>
            {
                Game.PlacementController.Sfx("button_click");
                Choose(group, chosen);
            };
            row.AddChild(button);
            list.Add((id, button));
        }
        _groups[group] = list;
        Column.AddChild(row);
        if (options.Count > 0) Choose(group, initial.Length > 0 && Contains(options, initial) ? initial : options[0].Id);
    }

    private static bool Contains(IReadOnlyList<(string Id, string Name)> options, string id)
    {
        foreach (var o in options)
            if (o.Id == id) return true;
        return false;
    }

    public void Choose(string group, string id)
    {
        if (!_groups.TryGetValue(group, out var list)) return;
        _chosen[group] = id;
        foreach (var (optionId, button) in list) button.SetPressedNoSignal(optionId == id);
    }

    public string Chosen(string group) => _chosen.GetValueOrDefault(group, "");

    /// <summary>Call after the choices: the help text and the buttons.</summary>
    public void Finish()
    {
        Column.AddChild(new Control { CustomMinimumSize = new Vector2(0, 6) });
        foreach (var key in new[] { "start.help", "start.keys" })
        {
            var help = new Label { Text = Loc.T(key), HorizontalAlignment = HorizontalAlignment.Center, AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(760, 0) };
            help.AddThemeFontSizeOverride("font_size", 18);
            if (key == "start.keys") help.AddThemeColorOverride("font_color", UiTheme.TextDim);
            Column.AddChild(help);
        }
        Column.AddChild(new Control { CustomMinimumSize = new Vector2(0, 6) });
        var row = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        row.AddThemeConstantOverride("separation", 14);
        Column.AddChild(row);
        var go = Add("Start", Loc.T("start.go"), () => Start?.Invoke(), row);
        go.CustomMinimumSize = new Vector2(320, 56);
        go.AddThemeFontSizeOverride("font_size", 24);
        var quit = Add("Quit", Loc.T("start.quit"), () => Quit?.Invoke(), row);
        quit.CustomMinimumSize = new Vector2(140, 56);
    }
}

/// <summary>Victory or defeat, the score, a few numbers of the last round, and what to do next.</summary>
public sealed partial class EndScreen : Modal
{
    private Label _title = null!;
    private Label _score = null!;
    private GridContainer _stats = null!;

    public event Action? Rematch;
    public event Action? Back;
    public event Action? Quit;

    public override void _Ready()
    {
        base._Ready();
        Name = "EndScreen";
        _title = Heading("", 60);
        _score = new Label { HorizontalAlignment = HorizontalAlignment.Center, ThemeTypeVariation = "ValueLabel" };
        _score.AddThemeFontSizeOverride("font_size", 34);
        Column.AddChild(_score);
        _stats = new GridContainer { Columns = 3, SizeFlagsHorizontal = SizeFlags.ShrinkCenter };
        _stats.AddThemeConstantOverride("h_separation", 36);
        _stats.AddThemeConstantOverride("v_separation", 2);
        Column.AddChild(_stats);
        Column.AddChild(new Control { CustomMinimumSize = new Vector2(0, 8) });
        var row = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        row.AddThemeConstantOverride("separation", 12);
        Column.AddChild(row);
        Add("Rematch", Loc.T("end.rematch"), () => Rematch?.Invoke(), row).CustomMinimumSize = new Vector2(220, 52);
        Add("Back", Loc.T("end.back"), () => Back?.Invoke(), row).CustomMinimumSize = new Vector2(220, 52);
        Add("Quit", Loc.T("end.quit"), () => Quit?.Invoke(), row).CustomMinimumSize = new Vector2(140, 52);
    }

    /// <param name="rows">Label, value of the left column, value of the right column.</param>
    public void Show(string title, Color color, string score, string leftHead, string rightHead, IReadOnlyList<(string Label, string Left, string Right)> rows)
    {
        _title.Text = title;
        _title.AddThemeColorOverride("font_color", color);
        _score.Text = score;
        foreach (var child in _stats.GetChildren()) child.QueueFree();
        Cell(Loc.T("end.last.round"), UiTheme.TextDim, HorizontalAlignment.Left);
        Cell(leftHead, Palette.TeamBlue.Lightened(0.3f), HorizontalAlignment.Right);
        Cell(rightHead, Palette.TeamRed.Lightened(0.3f), HorizontalAlignment.Right);
        foreach (var (label, left, right) in rows)
        {
            Cell(label, UiTheme.Text, HorizontalAlignment.Left);
            Cell(left, UiTheme.Text, HorizontalAlignment.Right);
            Cell(right, UiTheme.Text, HorizontalAlignment.Right);
        }
        Open();
    }

    private void Cell(string text, Color color, HorizontalAlignment align)
    {
        var label = new Label { Text = text, HorizontalAlignment = align, CustomMinimumSize = new Vector2(align == HorizontalAlignment.Left ? 240 : 110, 0) };
        label.AddThemeColorOverride("font_color", color);
        _stats.AddChild(label);
    }

    public string Title => _title.Text;
}
