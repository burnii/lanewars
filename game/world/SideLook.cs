using Godot;

namespace LaneWars.World;

/// <summary>
/// How one half of the battlefield looks: ground colours for the shader and the colours and
/// mix of the provisional dressing. One entry per race; add a race by adding a case to
/// <see cref="For"/>. All colours are sRGB.
/// </summary>
public sealed record SideLook
{
    public string Race { get; init; } = "";

    // Ground shader.
    public Color GrassLight { get; init; }
    public Color GrassDark { get; init; }
    public Color DirtLight { get; init; }
    public Color DirtDark { get; init; }
    public Color Yard { get; init; }
    public Color Accent { get; init; }

    // Dressing.
    public Color[] Foliage { get; init; } = System.Array.Empty<Color>();
    public Color FoliageHighlight { get; init; }
    public Color Trunk { get; init; }
    public Color Rock { get; init; }
    public Color RockTop { get; init; }
    public Color[] Flowers { get; init; } = System.Array.Empty<Color>();
    public Color Tuft { get; init; }
    /// <summary>0 = only broadleaf trees, 1 = only conifers.</summary>
    public float ConiferShare { get; init; }
    public float TreeScale { get; init; } = 1f;
    /// <summary>Tidy farmland props (fences, hay, wheat) versus wild forest props (mushrooms, bloom trees).</summary>
    public bool Cultivated { get; init; }

    public static SideLook For(string race) => race switch
    {
        "verdant" => new SideLook
        {
            Race = race,
            GrassLight = new Color("5a9a62"),
            GrassDark = new Color("33705a"),
            DirtLight = new Color("9c8f6c"),
            DirtDark = new Color("6f6850"),
            Yard = new Color("4d7a5c"),
            Accent = new Color("d2b4f0"),
            Foliage = new[] { new Color("2f7a62"), new Color("3d8f6a"), new Color("2a6a66"), new Color("4a9a70") },
            FoliageHighlight = new Color("7fd0a0"),
            Trunk = new Color("4a3d3a"),
            Rock = new Color("6f7a80"),
            RockTop = new Color("4f8a5c"),
            Flowers = new[] { new Color("c9a6e8"), new Color("9be8c4"), new Color("f0d8ff"), new Color("e58fd0") },
            Tuft = new Color("4f9a6a"),
            ConiferShare = 0.15f,
            TreeScale = 1.2f,
            Cultivated = false,
        },
        _ => new SideLook // "highmark" and any race without its own look yet
        {
            Race = race,
            GrassLight = new Color("86a84a"),
            GrassDark = new Color("5b8a3c"),
            DirtLight = new Color("d0ae7c"),
            DirtDark = new Color("a8845a"),
            Yard = new Color("c4ae8a"),
            Accent = new Color("f5e9a8"),
            Foliage = new[] { new Color("4f8a3a"), new Color("5f9a40"), new Color("3f7a3a"), new Color("73a646") },
            FoliageHighlight = new Color("a8c85a"),
            Trunk = new Color("6b4a32"),
            Rock = new Color("8a8f99"),
            RockTop = new Color("a3a8b0"),
            Flowers = new[] { new Color("fff4d6"), new Color("f2c94c"), new Color("e9785e"), new Color("ffffff") },
            Tuft = new Color("7fa648"),
            ConiferShare = 0.45f,
            TreeScale = 1.0f,
            Cultivated = true,
        },
    };
}
