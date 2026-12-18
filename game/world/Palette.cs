using Godot;

namespace LaneWars.World;

/// <summary>
/// Colours shared by the client. The first block is the design palette from GAME_DESIGN.md §4;
/// the rest are client-side additions (red team, Verdant provisional tones, UI neutrals).
/// When docs/ART_BIBLE.md fixes a palette, change the values here and nowhere else.
/// </summary>
public static class Palette
{
    // Design palette (GAME_DESIGN.md, Highmark art direction).
    public static readonly Color NightBlue = new("1a2238");
    public static readonly Color RoyalBlue = new("3f6fd8");
    public static readonly Color Gold = new("e7c27a");
    public static readonly Color Stone = new("8a8f99");
    public static readonly Color Wood = new("6b4a32");
    public static readonly Color Grass = new("3d5f36");

    // Team colours. The red has the same relative luminance (0.176 vs 0.174) and HSV value
    // (0.83 vs 0.85) as the royal blue, so neither side reads brighter than the other.
    public static readonly Color TeamBlue = RoyalBlue;
    public static readonly Color TeamRed = new("d43d3a");
    public static readonly Color TeamNeutral = new("b9b4a6");

    // Provisional Verdant Choir tones (until the art bible defines them).
    public static readonly Color VerdantMoss = new("2f5a45");
    public static readonly Color VerdantLeaf = new("4f8a52");
    public static readonly Color VerdantBloom = new("c9a6e8");
    public static readonly Color VerdantGlow = new("9be8c4");

    // UI neutrals derived from the design palette.
    public static readonly Color Parchment = new("f2e6c9");
    public static readonly Color Ink = new("0f1524");
    public static readonly Color PanelFill = new("1a2238");
    public static readonly Color PanelEdge = new("e7c27a");
    public static readonly Color Danger = new("e0584f");
    public static readonly Color Good = new("7fc86a");
}
