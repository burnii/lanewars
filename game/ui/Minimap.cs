using Godot;
using LaneWars.Cameras;
using LaneWars.Game;
using LaneWars.Sim;

namespace LaneWars.Ui;

/// <summary>
/// The whole field in one small picture, bottom left: both yards, every building and unit in
/// its side's colour, and the part the camera shows. A click or a drag on it moves the camera
/// there. Everything is read from the match and the map data, so it follows any field size.
/// </summary>
public sealed partial class Minimap : Control
{
    private MatchRunner? _runner;
    private StrategyCamera _rig = null!;
    private Rect2 _field;
    private double _redraw;
    private const float MaxWidth = 400f, MaxHeight = 130f, Pad = 5f;
    private static readonly Vector2[] Corners = { new(0f, 0f), new(1f, 0f), new(1f, 1f), new(0f, 1f) };

    public override void _Ready()
    {
        Name = "Minimap";
        MouseFilter = MouseFilterEnum.Stop;
        Visible = false;
    }

    public void Bind(MatchRunner runner, StrategyCamera rig)
    {
        _runner = runner;
        _rig = rig;
    }

    public void Unbind()
    {
        _runner = null;
        Visible = false;
    }

    private Match? Match => _runner is { Running: true } ? _runner.Match : null;

    public override void _Process(double delta)
    {
        var match = Match;
        Visible = match != null;
        if (match == null) return;
        _field = SimPowers.ZoneRect(match, 0).Merge(SimPowers.ZoneRect(match, 1));
        // As large as fits the corner, in the field's own proportions.
        var scale = Mathf.Min((MaxWidth - 2f * Pad) / _field.Size.X, (MaxHeight - 2f * Pad) / _field.Size.Y);
        var size = _field.Size * scale + new Vector2(Pad, Pad) * 2f;
        if (!Size.IsEqualApprox(size))
        {
            SetAnchorsAndOffsetsPreset(LayoutPreset.BottomLeft);
            OffsetLeft = 18f; OffsetRight = 18f + size.X; OffsetBottom = -14f; OffsetTop = -14f - size.Y;
        }
        _redraw -= delta;
        if (_redraw > 0) return;
        _redraw = 0.066;
        QueueRedraw();
    }

    private Vector2 ToMap(float x, float z)
    {
        var scale = (Size.X - 2f * Pad) / _field.Size.X;
        return new Vector2(Pad + (x - _field.Position.X) * scale, Pad + (z - _field.Position.Y) * scale);
    }

    private Vector3 ToWorld(Vector2 p)
    {
        var scale = (Size.X - 2f * Pad) / _field.Size.X;
        return new Vector3(_field.Position.X + (p.X - Pad) / scale, 0f, _field.Position.Y + (p.Y - Pad) / scale);
    }

    public override void _Draw()
    {
        var match = Match;
        if (match == null) return;
        DrawRect(new Rect2(Vector2.Zero, Size), new Color(World.Palette.Ink, 0.88f));
        DrawRect(new Rect2(Vector2.Zero, Size), UiTheme.Accent, false, 1.5f);
        var scale = (Size.X - 2f * Pad) / _field.Size.X;
        for (var p = 0; p < 2; p++)
        {
            var zone = SimPowers.ZoneRect(match, p);
            var team = Render.TeamColors.Of(Render.TeamColors.OfPlayer(p));
            DrawRect(new Rect2(ToMap(zone.Position.X, zone.Position.Y), zone.Size * scale), new Color(team, 0.22f));
        }
        foreach (var b in match.Buildings)
        {
            var team = Render.TeamColors.Of(Render.TeamColors.OfPlayer(b.Player));
            var half = new Vector2(b.HalfWidth, b.HalfHeight) * 0.001f;
            var centre = MatchView.W(b.X, b.Y);
            var rect = new Rect2(ToMap(centre.X - half.X, centre.Z - half.Y), half * 2f * scale).Grow(0.5f);
            DrawRect(rect, b.Def.Category == BuildingCategory.Castle ? team.Lightened(0.35f) : team.Darkened(0.15f));
        }
        foreach (var u in match.Units)
        {
            var team = Render.TeamColors.Of(Render.TeamColors.OfPlayer(u.Player));
            DrawRect(new Rect2(ToMap(u.X * 0.001f, u.Y * 0.001f) - Vector2.One, new Vector2(2f, 2f)), team.Lightened(0.3f));
        }
        // What the camera shows: the ground under the four corners of the window.
        var view = GetViewportRect().Size;
        var outline = new Vector2[5];
        for (var i = 0; i < 4; i++)
        {
            if (!_rig.GroundUnder(Corners[i] * view, out var ground)) return;
            var p = ToMap(ground.X, ground.Z);
            outline[i] = new Vector2(Mathf.Clamp(p.X, 1f, Size.X - 1f), Mathf.Clamp(p.Y, 1f, Size.Y - 1f));
        }
        outline[4] = outline[0];
        DrawPolyline(outline, new Color(1f, 1f, 1f, 0.9f), 1.5f);
    }

    public override void _GuiInput(InputEvent e)
    {
        if (Match == null) return;
        var go = e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }
                 || e is InputEventMouseMotion motion && (motion.ButtonMask & MouseButtonMask.Left) != 0;
        if (!go) return;
        JumpTo(((InputEventMouse)e).Position);
        AcceptEvent();
    }

    /// <summary>Moves the camera to the place a point of the minimap stands for (local coordinates).</summary>
    public void JumpTo(Vector2 local) => _rig.JumpTo(ToWorld(local));

    /// <summary>Where a place of the field is on the minimap, in the minimap's own coordinates (for the playtest bot).</summary>
    public Vector2 PointOf(Vector3 world) => ToMap(world.X, world.Z);
}
