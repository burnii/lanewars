using Godot;

namespace LaneWars.Ui;

/// <summary>
/// Root of all 2D UI: a CanvasLayer with one full-screen Control that carries the theme.
/// HUD panels are children of <see cref="Hud"/>; they inherit the theme. The root ignores the
/// mouse, so clicks on empty areas reach the camera and (later) the placement code; panels that
/// need the mouse set their own MouseFilter to Stop.
///
/// The window uses stretch mode "canvas_items" with a 1920×1080 base, so sizes given in pixels
/// scale with the window (a 4K screen gets a 2× HUD); the 3D view always renders at native
/// resolution.
/// </summary>
public sealed partial class UiRoot : CanvasLayer
{
    public Control Hud { get; private set; } = null!;
    public TopBar TopBar { get; private set; } = null!;

    private PanelContainer _captionPanel = null!;
    private Label _caption = null!;

    public override void _Ready()
    {
        Name = "Ui";
        Layer = 10;

        Hud = new Control { Name = "Hud", Theme = UiTheme.Theme, MouseFilter = Control.MouseFilterEnum.Ignore };
        Hud.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        AddChild(Hud);

        TopBar = new TopBar();
        Hud.AddChild(TopBar);

        // Caption: one line of text at the bottom left, used by the automated modes to label
        // screenshots and available to the game for hints.
        _captionPanel = new PanelContainer { Name = "Caption", Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore, Theme = UiTheme.Theme };
        _captionPanel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.BottomLeft);
        _captionPanel.GrowVertical = Control.GrowDirection.Begin;
        _captionPanel.OffsetLeft = 18;
        _captionPanel.OffsetBottom = -16;
        _caption = new Label();
        _captionPanel.AddChild(_caption);
        AddChild(_captionPanel);
    }

    /// <summary>
    /// Shows a caption (also while the HUD is hidden). Empty text hides it. By default it sits at
    /// the bottom left; <paramref name="bottomLeft"/> places its lower left corner elsewhere
    /// (UI coordinates, 1920x1080 base).
    /// </summary>
    public void SetCaption(string text, int fontSize = 0, Vector2? bottomLeft = null)
    {
        _caption.Text = text;
        if (fontSize > 0) _caption.AddThemeFontSizeOverride("font_size", fontSize);
        else _caption.RemoveThemeFontSizeOverride("font_size");
        _captionPanel.Visible = text.Length > 0;
        _captionPanel.ResetSize();
        if (bottomLeft is { } p)
        {
            _captionPanel.SetAnchorsPreset(Control.LayoutPreset.TopLeft);
            _captionPanel.Position = new Vector2(p.X, p.Y - _captionPanel.GetCombinedMinimumSize().Y);
        }
        else
        {
            _captionPanel.SetAnchorsPreset(Control.LayoutPreset.BottomLeft);
            var h = _captionPanel.GetCombinedMinimumSize().Y;
            _captionPanel.OffsetLeft = 18;
            _captionPanel.OffsetBottom = -16;
            _captionPanel.OffsetTop = -16 - h;
            _captionPanel.OffsetRight = 18 + _captionPanel.GetCombinedMinimumSize().X;
        }
    }

    /// <summary>Shows or hides the HUD panels; the caption is independent.</summary>
    public bool HudVisible
    {
        get => Hud.Visible;
        set => Hud.Visible = value;
    }
}
