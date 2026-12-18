using Godot;
using LaneWars.World;

namespace LaneWars.Ui;

public enum IconKind
{
    Gold,
    Income,
    Stone,
    Sap,
    Castle,
    Round,
    RoundWon,
}

/// <summary>
/// Small vector icons drawn in code, so the HUD needs no textures yet. When the UI artist
/// delivers icon textures, replace the drawing in <see cref="_Draw"/> per kind (or swap the
/// control for a TextureRect); callers only know <see cref="IconKind"/>.
/// </summary>
public sealed partial class Icon : Control
{
    private IconKind _kind;
    private Color _tint = Colors.White;

    public IconKind Kind
    {
        get => _kind;
        set { _kind = value; QueueRedraw(); }
    }

    /// <summary>Used by kinds that take a colour (castle, round pips).</summary>
    public Color Tint
    {
        get => _tint;
        set { _tint = value; QueueRedraw(); }
    }

    public Icon()
    {
        CustomMinimumSize = new Vector2(28, 28);
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public Icon(IconKind kind, float size = 28f, Color? tint = null) : this()
    {
        _kind = kind;
        _tint = tint ?? Colors.White;
        CustomMinimumSize = new Vector2(size, size);
    }

    public override void _Draw()
    {
        var s = Mathf.Min(Size.X, Size.Y);
        var c = Size / 2f;
        var r = s * 0.5f;
        var dark = new Color(0, 0, 0, 0.45f);
        switch (_kind)
        {
            case IconKind.Gold:
            case IconKind.Income:
                DrawCircle(c + new Vector2(0, r * 0.08f), r * 0.86f, dark, antialiased: true);
                DrawCircle(c, r * 0.82f, Palette.Gold.Darkened(0.25f), antialiased: true);
                DrawCircle(c, r * 0.64f, Palette.Gold, antialiased: true);
                DrawCircle(c + new Vector2(-r * 0.18f, -r * 0.2f), r * 0.22f, Palette.Gold.Lightened(0.45f), antialiased: true);
                if (_kind == IconKind.Income)
                {
                    var up = new[] { c + new Vector2(r * 0.25f, -r * 0.95f), c + new Vector2(r * 0.95f, -r * 0.1f), c + new Vector2(-r * 0.45f, -r * 0.1f) };
                    DrawColoredPolygon(up, Palette.Good);
                }
                break;
            case IconKind.Stone:
            {
                var pts = new[]
                {
                    c + new Vector2(-r * 0.85f, r * 0.55f), c + new Vector2(-r * 0.6f, -r * 0.35f), c + new Vector2(-r * 0.05f, -r * 0.8f),
                    c + new Vector2(r * 0.7f, -r * 0.45f), c + new Vector2(r * 0.9f, r * 0.55f),
                };
                DrawColoredPolygon(pts, Palette.Stone.Darkened(0.2f));
                var top = new[] { pts[1], pts[2], pts[3], c + new Vector2(r * 0.1f, -r * 0.05f) };
                DrawColoredPolygon(top, Palette.Stone.Lightened(0.25f));
                break;
            }
            case IconKind.Sap:
            {
                var drop = new[]
                {
                    c + new Vector2(0, -r * 0.9f), c + new Vector2(r * 0.6f, r * 0.15f), c + new Vector2(r * 0.42f, r * 0.7f),
                    c + new Vector2(0, r * 0.9f), c + new Vector2(-r * 0.42f, r * 0.7f), c + new Vector2(-r * 0.6f, r * 0.15f),
                };
                DrawColoredPolygon(drop, new Color("e0a13a"));
                DrawCircle(c + new Vector2(-r * 0.15f, r * 0.2f), r * 0.16f, new Color("ffe2a0"), antialiased: true);
                break;
            }
            case IconKind.Castle:
            {
                var body = new Rect2(c.X - r * 0.7f, c.Y - r * 0.25f, r * 1.4f, r * 1.05f);
                DrawRect(body, _tint.Darkened(0.15f));
                for (var i = 0; i < 3; i++)
                    DrawRect(new Rect2(c.X - r * 0.7f + i * r * 0.525f, c.Y - r * 0.7f, r * 0.35f, r * 0.5f), _tint);
                DrawRect(new Rect2(c.X - r * 0.18f, c.Y + r * 0.25f, r * 0.36f, r * 0.55f), new Color(0, 0, 0, 0.5f));
                break;
            }
            case IconKind.Round:
                DrawCircle(c, r * 0.62f, new Color(0, 0, 0, 0.5f), antialiased: true);
                DrawArc(c, r * 0.62f, 0, Mathf.Tau, 24, UiTheme.PanelEdgeDim, 2f, antialiased: true);
                break;
            case IconKind.RoundWon:
                DrawCircle(c, r * 0.66f, _tint, antialiased: true);
                DrawArc(c, r * 0.66f, 0, Mathf.Tau, 24, _tint.Lightened(0.4f), 2f, antialiased: true);
                break;
        }
    }
}
