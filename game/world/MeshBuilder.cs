using System;
using System.Collections.Generic;
using Godot;

namespace LaneWars.World;

/// <summary>
/// Small flat-shaded, vertex-coloured mesh builder for code-made geometry (placeholders,
/// provisional dressing, the stand-in unit). Every face gets its own vertices and a face
/// normal, which is the low-poly look the Blender assets use as well.
/// Colours are given in sRGB (as in the palette); materials decode them.
/// </summary>
public sealed class MeshBuilder
{
    private readonly List<Vector3> _verts = new();
    private readonly List<Vector3> _normals = new();
    private readonly List<Color> _colors = new();

    // Optional skinning: one bone per vertex is enough for the blocky stand-ins.
    private readonly List<int> _bones = new();
    private bool _skinned;

    /// <summary>Transform applied to everything added from now on.</summary>
    public Transform3D Xf = Transform3D.Identity;

    /// <summary>Bone index given to everything added from now on (only used by <see cref="BuildSkinned"/>).</summary>
    public int Bone
    {
        get => _bone;
        set { _bone = value; _skinned = true; }
    }
    private int _bone;

    public int TriangleCount => _verts.Count / 3;

    public void Tri(Vector3 a, Vector3 b, Vector3 c, Color color)
    {
        a = Xf * a; b = Xf * b; c = Xf * c;
        // Godot front faces are clockwise; callers pass counter-clockwise (as seen from outside).
        var n = (b - a).Cross(c - a).Normalized();
        _verts.Add(a); _verts.Add(c); _verts.Add(b);
        for (var i = 0; i < 3; i++) { _normals.Add(n); _colors.Add(color); _bones.Add(_bone); }
    }

    public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color color)
    {
        Tri(a, b, c, color);
        Tri(a, c, d, color);
    }

    /// <summary>Axis-aligned box (before <see cref="Xf"/>), optionally tapered towards the top.</summary>
    public void Box(Vector3 centre, Vector3 size, Color color, float topScale = 1f, Color? topColor = null)
    {
        var h = size / 2f;
        float bx = h.X, bz = h.Z, tx = h.X * topScale, tz = h.Z * topScale;
        float y0 = centre.Y - h.Y, y1 = centre.Y + h.Y;
        Vector3 P(float x, float y, float z) => new(centre.X + x, y, centre.Z + z);
        Vector3 b0 = P(-bx, y0, -bz), b1 = P(bx, y0, -bz), b2 = P(bx, y0, bz), b3 = P(-bx, y0, bz);
        Vector3 t0 = P(-tx, y1, -tz), t1 = P(tx, y1, -tz), t2 = P(tx, y1, tz), t3 = P(-tx, y1, tz);
        Quad(t3, t2, t1, t0, topColor ?? color);       // top
        Quad(b0, b1, b2, b3, color);                   // bottom
        Quad(b3, b2, t2, t3, color);                   // +Z
        Quad(b1, b0, t0, t1, color);                   // -Z
        Quad(b2, b1, t1, t2, color);                   // +X
        Quad(b0, b3, t3, t0, color);                   // -X
    }

    /// <summary>N-sided frustum around the Y axis from y0 (radius r0) to y1 (radius r1). r1 = 0 gives a cone.</summary>
    public void Prism(int sides, float y0, float r0, float y1, float r1, Color color, bool capTop = true, bool capBottom = false,
        float twist = 0f, Color? topColor = null)
    {
        for (var i = 0; i < sides; i++)
        {
            float a0 = Mathf.Tau * i / sides, a1 = Mathf.Tau * (i + 1) / sides;
            Vector3 B(float a) => new(Mathf.Sin(a) * r0, y0, Mathf.Cos(a) * r0);
            Vector3 T(float a) => new(Mathf.Sin(a + twist) * r1, y1, Mathf.Cos(a + twist) * r1);
            if (r1 > 1e-4f)
            {
                Quad(B(a0), B(a1), T(a1), T(a0), color);
                if (capTop) Tri(new Vector3(0, y1, 0), T(a0), T(a1), topColor ?? color);
            }
            else
            {
                Tri(B(a0), B(a1), new Vector3(0, y1, 0), color);
            }
            if (capBottom) Tri(new Vector3(0, y0, 0), B(a1), B(a0), color);
        }
    }

    /// <summary>
    /// Faceted blob: an icosahedron (optionally subdivided once) with per-vertex jitter and
    /// non-uniform scale. Used for foliage and rocks. <paramref name="shade"/> darkens faces
    /// that point down, which fakes soft self-shadowing on canopies.
    /// </summary>
    public void Blob(Vector3 centre, Vector3 radius, Color color, Random rng, float jitter = 0.15f, int subdivisions = 1,
        float shade = 0.0f, Color? topColor = null)
    {
        const float t = 1.618034f;
        var v = new List<Vector3>
        {
            new(-1, t, 0), new(1, t, 0), new(-1, -t, 0), new(1, -t, 0),
            new(0, -1, t), new(0, 1, t), new(0, -1, -t), new(0, 1, -t),
            new(t, 0, -1), new(t, 0, 1), new(-t, 0, -1), new(-t, 0, 1),
        };
        for (var i = 0; i < v.Count; i++) v[i] = v[i].Normalized();
        var f = new List<(int, int, int)>
        {
            (0, 11, 5), (0, 5, 1), (0, 1, 7), (0, 7, 10), (0, 10, 11),
            (1, 5, 9), (5, 11, 4), (11, 10, 2), (10, 7, 6), (7, 1, 8),
            (3, 9, 4), (3, 4, 2), (3, 2, 6), (3, 6, 8), (3, 8, 9),
            (4, 9, 5), (2, 4, 11), (6, 2, 10), (8, 6, 7), (9, 8, 1),
        };
        for (var s = 0; s < subdivisions; s++)
        {
            var cache = new Dictionary<long, int>();
            int Mid(int a, int b)
            {
                long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                if (cache.TryGetValue(key, out var idx)) return idx;
                v.Add(((v[a] + v[b]) / 2f).Normalized());
                cache[key] = v.Count - 1;
                return v.Count - 1;
            }
            var nf = new List<(int, int, int)>(f.Count * 4);
            foreach (var (a, b, c) in f)
            {
                int ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
                nf.Add((a, ab, ca)); nf.Add((b, bc, ab)); nf.Add((c, ca, bc)); nf.Add((ab, bc, ca));
            }
            f = nf;
        }
        var p = new Vector3[v.Count];
        for (var i = 0; i < v.Count; i++)
        {
            var j = 1f + ((float)rng.NextDouble() * 2f - 1f) * jitter;
            p[i] = centre + v[i] * radius * j;
        }
        foreach (var (a, b, c) in f)
        {
            var col = color;
            var n = (p[b] - p[a]).Cross(p[c] - p[a]).Normalized();
            if (topColor.HasValue) col = color.Lerp(topColor.Value, Mathf.Clamp(n.Y * 0.5f + 0.5f, 0f, 1f));
            if (shade > 0f) col = col.Darkened(shade * Mathf.Clamp(-n.Y * 0.5f + 0.5f, 0f, 1f));
            Tri(p[a], p[b], p[c], col);
        }
    }

    private Godot.Collections.Array Arrays()
    {
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = _verts.ToArray();
        arrays[(int)Mesh.ArrayType.Normal] = _normals.ToArray();
        arrays[(int)Mesh.ArrayType.Color] = _colors.ToArray();
        return arrays;
    }

    /// <summary>Builds a static mesh with one surface.</summary>
    public ArrayMesh Build(Material? material = null)
    {
        var mesh = new ArrayMesh();
        AddTo(mesh, material);
        return mesh;
    }

    /// <summary>
    /// Adds what was built as one more surface of <paramref name="mesh"/>. With
    /// <paramref name="skinned"/> the surface gets bone indices and weights (one bone per vertex,
    /// chosen through <see cref="Bone"/> while adding geometry).
    /// </summary>
    public void AddTo(ArrayMesh mesh, Material? material = null, bool skinned = false, string? surfaceName = null)
    {
        if (_verts.Count == 0) return;
        var arrays = Arrays();
        if (skinned)
        {
            if (!_skinned) throw new InvalidOperationException("A skinned surface needs Bone to be set while adding geometry.");
            var bones = new int[_verts.Count * 4];
            var weights = new float[_verts.Count * 4];
            for (var i = 0; i < _verts.Count; i++)
            {
                bones[i * 4] = _bones[i];
                weights[i * 4] = 1f;
            }
            arrays[(int)Mesh.ArrayType.Bones] = bones;
            arrays[(int)Mesh.ArrayType.Weights] = weights;
        }
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        var index = mesh.GetSurfaceCount() - 1;
        if (material != null) mesh.SurfaceSetMaterial(index, material);
        if (surfaceName != null) mesh.SurfaceSetName(index, surfaceName);
    }
}
