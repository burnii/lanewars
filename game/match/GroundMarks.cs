using Godot;

namespace LaneWars.Game;

/// <summary>
/// Flat marks on the ground for placement and selection: range rings, link lines, footprint
/// frames. Rebuilt whenever they change: <see cref="Begin"/>, the shapes, <see cref="End"/>.
/// </summary>
public sealed partial class GroundMarks : MeshInstance3D
{
    private const float Lift = 0.07f; // above the ground plane, below everything that stands on it
    private ImmediateMesh _mesh = null!;
    private bool _any;

    public override void _Ready()
    {
        Name = "GroundMarks";
        _mesh = new ImmediateMesh();
        Mesh = _mesh;
        CastShadow = ShadowCastingSetting.Off;
        MaterialOverride = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            VertexColorUseAsAlbedo = true,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            NoDepthTest = true,
            RenderPriority = 5,
        };
    }

    public void Begin()
    {
        _mesh.ClearSurfaces();
        _any = false;
    }

    private void Open()
    {
        if (_any) return;
        _mesh.SurfaceBegin(Mesh.PrimitiveType.Triangles);
        _any = true;
    }

    public void End()
    {
        if (_any) _mesh.SurfaceEnd();
    }

    private void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color color)
    {
        Open();
        _mesh.SurfaceSetColor(color); _mesh.SurfaceAddVertex(a);
        _mesh.SurfaceSetColor(color); _mesh.SurfaceAddVertex(b);
        _mesh.SurfaceSetColor(color); _mesh.SurfaceAddVertex(c);
        _mesh.SurfaceSetColor(color); _mesh.SurfaceAddVertex(a);
        _mesh.SurfaceSetColor(color); _mesh.SurfaceAddVertex(c);
        _mesh.SurfaceSetColor(color); _mesh.SurfaceAddVertex(d);
    }

    private static Vector3 P(float x, float z) => new(x, Lift, z);

    /// <summary>A circle line around a point; <paramref name="fill"/> adds a faint disc inside.</summary>
    public void Ring(Vector3 centre, float radius, Color color, float width = 0.16f, bool fill = true)
    {
        const int segments = 72;
        var inner = radius - width;
        var faint = new Color(color, color.A * 0.10f);
        for (var i = 0; i < segments; i++)
        {
            var a0 = Mathf.Tau * i / segments;
            var a1 = Mathf.Tau * (i + 1) / segments;
            var d0 = new Vector2(Mathf.Cos(a0), Mathf.Sin(a0));
            var d1 = new Vector2(Mathf.Cos(a1), Mathf.Sin(a1));
            Quad(P(centre.X + d0.X * inner, centre.Z + d0.Y * inner), P(centre.X + d0.X * radius, centre.Z + d0.Y * radius),
                P(centre.X + d1.X * radius, centre.Z + d1.Y * radius), P(centre.X + d1.X * inner, centre.Z + d1.Y * inner), color);
            if (!fill) continue;
            Open();
            _mesh.SurfaceSetColor(faint); _mesh.SurfaceAddVertex(P(centre.X, centre.Z));
            _mesh.SurfaceSetColor(faint); _mesh.SurfaceAddVertex(P(centre.X + d0.X * inner, centre.Z + d0.Y * inner));
            _mesh.SurfaceSetColor(faint); _mesh.SurfaceAddVertex(P(centre.X + d1.X * inner, centre.Z + d1.Y * inner));
        }
    }

    /// <summary>A straight band between two points; dashed when <paramref name="dash"/> is above 0 (metres).</summary>
    public void Line(Vector3 from, Vector3 to, Color color, float width = 0.22f, float dash = 0f)
    {
        var dir = new Vector2(to.X - from.X, to.Z - from.Z);
        var length = dir.Length();
        if (length < 0.01f) return;
        dir /= length;
        var side = new Vector2(-dir.Y, dir.X) * width * 0.5f;
        var step = dash > 0f ? dash * 2f : length;
        for (var s = 0f; s < length; s += step)
        {
            var e = Mathf.Min(s + (dash > 0f ? dash : length), length);
            var a = new Vector2(from.X, from.Z) + dir * s;
            var b = new Vector2(from.X, from.Z) + dir * e;
            Quad(P(a.X - side.X, a.Y - side.Y), P(a.X + side.X, a.Y + side.Y), P(b.X + side.X, b.Y + side.Y), P(b.X - side.X, b.Y - side.Y), color);
        }
    }

    /// <summary>The outline of a rectangle on the ground (centre and size in metres).</summary>
    public void Frame(Vector3 centre, Vector2 size, Color color, float width = 0.16f, bool fill = false)
    {
        var h = size / 2f;
        var x0 = centre.X - h.X; var x1 = centre.X + h.X; var z0 = centre.Z - h.Y; var z1 = centre.Z + h.Y;
        Quad(P(x0, z0), P(x1, z0), P(x1, z0 + width), P(x0, z0 + width), color);
        Quad(P(x0, z1 - width), P(x1, z1 - width), P(x1, z1), P(x0, z1), color);
        Quad(P(x0, z0 + width), P(x0 + width, z0 + width), P(x0 + width, z1 - width), P(x0, z1 - width), color);
        Quad(P(x1 - width, z0 + width), P(x1, z0 + width), P(x1, z1 - width), P(x1 - width, z1 - width), color);
        if (fill) Quad(P(x0, z0), P(x1, z0), P(x1, z1), P(x0, z1), new Color(color, color.A * 0.22f));
    }
}
