using Godot;
using LaneWars.World;

namespace LaneWars.Ui;

/// <summary>
/// The UI theme, built in code: fonts, colours from the design palette and the panel, button
/// and bar styles. Every HUD or menu element uses this theme (it is set once on the UI root and
/// inherited), so the style is changed here and nowhere else.
///
/// Fonts (both SIL Open Font License, licence files next to them in assets/fonts):
///  - Cinzel for titles and names: carved, heraldic capitals.
///  - Alegreya Sans for everything that must be read fast: numbers, labels, tooltips.
///
/// Type variations to use on Labels: "TitleLabel", "ValueLabel", "DimLabel", "SmallLabel".
/// Panels: plain PanelContainer = dark panel with gold edge; "PlaquePanel" = lighter inset.
/// </summary>
public static class UiTheme
{
    public const int BaseFontSize = 20;

    public static readonly Color Text = Palette.Parchment;
    public static readonly Color TextDim = new("a9b0c4");
    public static readonly Color Accent = Palette.Gold;
    public static readonly Color PanelFill = new(Palette.NightBlue, 0.90f);
    public static readonly Color PanelFillLight = new("27325a");
    public static readonly Color PanelEdge = new("c9a55e");
    public static readonly Color PanelEdgeDim = new("5c5a52");

    public static Font Body { get; private set; } = null!;
    public static Font BodyBold { get; private set; } = null!;
    public static Font Title { get; private set; } = null!;

    private static Theme? _theme;

    public static Theme Theme => _theme ??= Build();

    public static void Clear() => _theme = null;

    private static FontFile LoadFont(string path)
    {
        if (ResourceLoader.Exists(path)) return GD.Load<FontFile>(path);
        var font = new FontFile();
        var err = font.LoadDynamicFont(path);
        if (err != Error.Ok) GD.PushWarning($"[ui] font {path} could not be loaded ({err}); using the engine default");
        return font;
    }

    private static Theme Build()
    {
        var medium = LoadFont("res://assets/fonts/alegreya_sans/AlegreyaSans-Medium.ttf");
        var bold = LoadFont("res://assets/fonts/alegreya_sans/AlegreyaSans-Bold.ttf");
        var cinzel = LoadFont("res://assets/fonts/cinzel/Cinzel-Variable.ttf");
        foreach (var f in new[] { medium, bold, cinzel })
        {
            f.Antialiasing = TextServer.FontAntialiasing.Gray;
            f.Hinting = TextServer.Hinting.Light;
            f.SubpixelPositioning = TextServer.SubpixelPositioning.Auto;
            f.MultichannelSignedDistanceField = false;
        }
        Body = medium;
        BodyBold = bold;
        Title = new FontVariation
        {
            BaseFont = cinzel,
            VariationOpentype = new Godot.Collections.Dictionary { { "wght", 700 } },
            SpacingGlyph = 1,
        };

        var theme = new Theme { DefaultFont = Body, DefaultFontSize = BaseFontSize };

        // ---- Labels
        theme.SetColor("font_color", "Label", Text);
        theme.SetColor("font_shadow_color", "Label", new Color(0, 0, 0, 0.55f));
        theme.SetConstant("shadow_offset_x", "Label", 0);
        theme.SetConstant("shadow_offset_y", "Label", 2);
        theme.SetConstant("shadow_outline_size", "Label", 2);

        theme.SetTypeVariation("TitleLabel", "Label");
        theme.SetFont("font", "TitleLabel", Title);
        theme.SetFontSize("font_size", "TitleLabel", 24);
        theme.SetColor("font_color", "TitleLabel", Accent);

        theme.SetTypeVariation("ValueLabel", "Label");
        theme.SetFont("font", "ValueLabel", BodyBold);
        theme.SetFontSize("font_size", "ValueLabel", 26);
        theme.SetColor("font_color", "ValueLabel", Text);

        theme.SetTypeVariation("DimLabel", "Label");
        theme.SetColor("font_color", "DimLabel", TextDim);
        theme.SetFontSize("font_size", "DimLabel", 17);

        theme.SetTypeVariation("SmallLabel", "Label");
        theme.SetFontSize("font_size", "SmallLabel", 16);

        // ---- Panels
        theme.SetStylebox("panel", "PanelContainer", Panel(PanelFill, PanelEdge, 2, 10, 14, shadow: true));
        theme.SetStylebox("panel", "Panel", Panel(PanelFill, PanelEdge, 2, 10, 14, shadow: true));
        theme.SetTypeVariation("PlaquePanel", "PanelContainer");
        theme.SetStylebox("panel", "PlaquePanel", Panel(new Color(PanelFillLight, 0.85f), PanelEdgeDim, 1, 6, 8, shadow: false));
        theme.SetStylebox("panel", "TooltipPanel", Panel(new Color(Palette.Ink, 0.95f), PanelEdge, 1, 6, 10, shadow: true));
        theme.SetColor("font_color", "TooltipLabel", Text);

        // ---- Buttons
        theme.SetStylebox("normal", "Button", Panel(PanelFillLight, PanelEdgeDim, 2, 8, 12, shadow: false));
        theme.SetStylebox("hover", "Button", Panel(PanelFillLight.Lightened(0.12f), PanelEdge, 2, 8, 12, shadow: false));
        theme.SetStylebox("pressed", "Button", Panel(Palette.NightBlue.Darkened(0.2f), Accent, 2, 8, 12, shadow: false));
        theme.SetStylebox("hover_pressed", "Button", Panel(Palette.NightBlue.Darkened(0.05f), Accent.Lightened(0.2f), 2, 8, 12, shadow: false));
        theme.SetColor("font_hover_pressed_color", "Button", Accent.Lightened(0.2f));
        theme.SetStylebox("disabled", "Button", Panel(new Color(PanelFillLight.Darkened(0.3f), 0.7f), PanelEdgeDim.Darkened(0.3f), 2, 8, 12, shadow: false));
        theme.SetStylebox("focus", "Button", new StyleBoxEmpty());
        theme.SetFont("font", "Button", BodyBold);
        theme.SetColor("font_color", "Button", Text);
        theme.SetColor("font_hover_color", "Button", Colors.White);
        theme.SetColor("font_pressed_color", "Button", Accent);
        theme.SetColor("font_disabled_color", "Button", TextDim.Darkened(0.3f));

        // ---- Bars (health, progress)
        theme.SetStylebox("background", "ProgressBar", Bar(new Color(Palette.Ink, 0.85f), new Color("3a4160"), 1));
        theme.SetStylebox("fill", "ProgressBar", Bar(Accent, Accent.Lightened(0.25f), 0));
        theme.SetFont("font", "ProgressBar", BodyBold);
        theme.SetFontSize("font_size", "ProgressBar", 16);
        theme.SetColor("font_color", "ProgressBar", Text);
        theme.SetColor("font_outline_color", "ProgressBar", new Color(0, 0, 0, 0.8f));
        theme.SetConstant("outline_size", "ProgressBar", 4);

        theme.SetConstant("separation", "HBoxContainer", 10);
        theme.SetConstant("separation", "VBoxContainer", 6);
        return theme;
    }

    public static StyleBoxFlat Panel(Color fill, Color edge, int border, int radius, int padding, bool shadow)
    {
        var box = new StyleBoxFlat
        {
            BgColor = fill,
            BorderColor = edge,
            CornerDetail = 6,
            AntiAliasing = true,
            ContentMarginLeft = padding,
            ContentMarginRight = padding,
            ContentMarginTop = padding * 0.6f,
            ContentMarginBottom = padding * 0.6f,
        };
        box.SetBorderWidthAll(border);
        box.SetCornerRadiusAll(radius);
        if (shadow)
        {
            box.ShadowColor = new Color(0, 0, 0, 0.35f);
            box.ShadowSize = 8;
            box.ShadowOffset = new Vector2(0, 3);
        }
        return box;
    }

    /// <summary>Bar style; pass the team colour for health bars.</summary>
    public static StyleBoxFlat Bar(Color fill, Color edge, int border)
    {
        var box = new StyleBoxFlat { BgColor = fill, BorderColor = edge, AntiAliasing = true, CornerDetail = 4 };
        box.SetBorderWidthAll(border);
        box.SetCornerRadiusAll(5);
        return box;
    }
}
