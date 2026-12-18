using System;
using Godot;
using LaneWars.Render;

namespace LaneWars.World;

/// <summary>
/// Stand-ins for models that do not exist yet. They are plain clay-coloured blockouts with a
/// team-coloured part and a floating "placeholder" label, so nobody mistakes them for art.
/// As soon as the matching .glb is in game/assets/models, <see cref="Render.ModelLibrary"/>
/// returns the real model and these are no longer used.
/// </summary>
public static class Placeholders
{
    /// <summary>Group of all placeholder labels (toggled with F3 / --labels=0).</summary>
    public const string LabelGroup = "placeholder_labels";

    private static readonly Color Clay = new("c9c1b0");
    private static readonly Color ClayDark = new("a69d8c");
    private static readonly Color ClayLight = new("ddd6c6");

    private static ShaderMaterial? _clayMaterial;

    private static ShaderMaterial ClayMaterial
    {
        get
        {
            if (_clayMaterial != null) return _clayMaterial;
            _clayMaterial = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/prop.gdshader") };
            return _clayMaterial;
        }
    }

    public static void Clear() => _clayMaterial = null;

    /// <summary>Castle blockout. Highmark: square keep with corner towers. Verdant: stacked hexagonal mound.</summary>
    public static Node3D Castle(string race, Team team, Vector2 footprint)
    {
        var root = new Node3D { Name = $"Placeholder_{race}_castle" };
        var body = new MeshBuilder();
        var teamPart = new MeshBuilder();
        float hx = footprint.X / 2f, hz = footprint.Y / 2f;

        if (race == "verdant")
        {
            var r = Mathf.Min(hx, hz);
            body.Prism(6, 0f, r, 2.6f, r * 0.86f, ClayDark, capTop: true, topColor: Clay);
            body.Prism(6, 2.6f, r * 0.72f, 5.6f, r * 0.58f, Clay, capTop: true, topColor: ClayLight, twist: 0.5f);
            body.Prism(6, 5.6f, r * 0.44f, 8.6f, r * 0.30f, Clay, capTop: true, topColor: ClayLight);
            var rng = new Random(11);
            body.Blob(new Vector3(0, 10.2f, 0), new Vector3(r * 0.62f, 1.9f, r * 0.62f), ClayLight, rng, 0.12f, 1, shade: 0.25f);
            for (var i = 0; i < 6; i++)
            {
                var a = Mathf.Tau * i / 6f + 0.26f;
                teamPart.Xf = new Transform3D(new Basis(Vector3.Up, a), Vector3.Zero);
                teamPart.Box(new Vector3(0, 3.6f, r * 0.74f), new Vector3(0.9f, 1.6f, 0.12f), Colors.White);
            }
            teamPart.Xf = Transform3D.Identity;
        }
        else
        {
            body.Box(new Vector3(0, 0.3f, 0), new Vector3(hx * 2f, 0.6f, hz * 2f), ClayDark);
            body.Box(new Vector3(0, 3.0f, 0), new Vector3(hx * 1.5f, 5.4f, hz * 1.5f), Clay, 0.94f, ClayLight);
            body.Box(new Vector3(0, 7.0f, 0), new Vector3(hx * 0.9f, 3.0f, hz * 0.9f), Clay, 0.94f, ClayLight);
            foreach (var sx in new[] { -1f, 1f })
            foreach (var sz in new[] { -1f, 1f })
            {
                body.Xf = new Transform3D(Basis.Identity, new Vector3(sx * hx * 0.82f, 0, sz * hz * 0.82f));
                body.Prism(8, 0f, 1.15f, 7.2f, 1.0f, Clay, capTop: true, topColor: ClayLight);
                body.Prism(8, 7.2f, 1.3f, 8.0f, 1.3f, ClayDark, capTop: true, capBottom: true, topColor: Clay);
                teamPart.Xf = body.Xf;
                teamPart.Prism(8, 8.0f, 1.25f, 10.2f, 0f, Colors.White);
            }
            body.Xf = Transform3D.Identity;
            teamPart.Xf = Transform3D.Identity;
            // Banner on the front (+Z) and gate hint.
            teamPart.Box(new Vector3(0, 6.6f, hz * 0.46f + 0.08f), new Vector3(1.6f, 2.4f, 0.1f), Colors.White);
            teamPart.Prism(4, 8.5f, hx * 0.66f, 10.4f, 0f, Colors.White, twist: Mathf.Pi / 4f);
            body.Box(new Vector3(0, 1.4f, hz * 0.75f + 0.05f), new Vector3(1.8f, 2.4f, 0.12f), ClayDark.Darkened(0.25f));
        }

        root.AddChild(new MeshInstance3D { Name = "Body", Mesh = body.Build(ClayMaterial) });
        var teamMesh = new MeshInstance3D { Name = "Team", Mesh = teamPart.Build() };
        teamMesh.MaterialOverride = TeamColors.Material(team);
        root.AddChild(teamMesh);
        root.AddChild(Label($"placeholder\n{race}_castle", 12.6f));
        return root;
    }

    /// <summary>Generic building blockout: a box with a pitched roof in the team colour, sized to its footprint in metres.</summary>
    public static Node3D Building(string id, Team team, Vector2 footprint, float height = 3.2f)
    {
        var root = new Node3D { Name = $"Placeholder_{id}" };
        var body = new MeshBuilder();
        var roof = new MeshBuilder();
        float sx = footprint.X * 0.86f, sz = footprint.Y * 0.86f;
        body.Box(new Vector3(0, 0.12f, 0), new Vector3(footprint.X * 0.96f, 0.24f, footprint.Y * 0.96f), ClayDark);
        body.Box(new Vector3(0, height / 2f, 0), new Vector3(sx, height, sz), Clay, 0.96f, ClayLight);
        body.Box(new Vector3(0, 0.9f, sz / 2f + 0.03f), new Vector3(0.9f, 1.8f, 0.08f), ClayDark.Darkened(0.25f));
        // Gabled roof along X.
        float rx = sx / 2f + 0.25f, rz = sz / 2f + 0.25f, y0 = height, y1 = height + Mathf.Min(sx, sz) * 0.45f;
        Vector3 a = new(-rx, y0, rz), b = new(rx, y0, rz), c = new(rx, y0, -rz), d = new(-rx, y0, -rz), e = new(-rx, y1, 0), f = new(rx, y1, 0);
        roof.Quad(a, b, f, e, Colors.White);
        roof.Quad(c, d, e, f, Colors.White);
        roof.Tri(d, a, e, new Color(0.85f, 0.85f, 0.85f));
        roof.Tri(b, c, f, new Color(0.85f, 0.85f, 0.85f));
        root.AddChild(new MeshInstance3D { Name = "Body", Mesh = body.Build(ClayMaterial) });
        var roofMesh = new MeshInstance3D { Name = "Team", Mesh = roof.Build() };
        roofMesh.MaterialOverride = TeamColors.Material(team);
        root.AddChild(roofMesh);
        root.AddChild(Label($"placeholder\n{id}", y1 + 1.0f));
        return root;
    }

    /// <summary>Changes the team of a placeholder made by this class.</summary>
    public static void SetTeam(Node3D placeholder, Team team)
    {
        if (placeholder.GetNodeOrNull<MeshInstance3D>("Team") is { } mesh) mesh.MaterialOverride = TeamColors.Material(team);
    }

    public static Label3D Label(string text, float height)
    {
        var label = new Label3D
        {
            Name = "PlaceholderLabel",
            Text = text,
            Position = new Vector3(0, height, 0),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            // World-sized, so the labels shrink with the zoom instead of covering the overview.
            FixedSize = false,
            PixelSize = 0.0075f,
            FontSize = 64,
            OutlineSize = 16,
            Modulate = new Color(1f, 0.93f, 0.75f, 0.95f),
            OutlineModulate = new Color(0.06f, 0.08f, 0.14f, 0.9f),
            NoDepthTest = true,
            Shaded = false,
            DoubleSided = false,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmaps,
        };
        label.AddToGroup(LabelGroup);
        return label;
    }
}
