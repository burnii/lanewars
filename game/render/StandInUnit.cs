using System;
using System.Collections.Generic;
using Godot;
using LaneWars.World;

namespace LaneWars.Render;

/// <summary>
/// A rigged, animated stand-in soldier built in code. It is used
///  - wherever a unit model is missing (so the game runs before all art exists), and
///  - by the stress test when no hero unit exists yet.
/// It follows the unit asset contract (ARCHITECTURE.md §6) and sits at the budget limits on
/// purpose (24 bones, about 1,450 triangles, 2 materials), so measurements made with it are
/// representative: origin at the feet, faces +Z, one Skeleton3D, animations idle / walk /
/// attack / death / cast, a material named "TeamColor".
/// </summary>
public static class StandInUnit
{
    public const string Id = "standin";

    private sealed record BoneDef(string Name, string? Parent, Vector3 Origin);

    // Joint positions in model space (metres), a relaxed standing pose facing +Z.
    private static readonly BoneDef[] Bones =
    {
        new("root", null, new Vector3(0, 0, 0)),
        new("hips", "root", new Vector3(0, 0.92f, 0)),
        new("spine", "hips", new Vector3(0, 1.08f, 0)),
        new("chest", "spine", new Vector3(0, 1.26f, 0)),
        new("neck", "chest", new Vector3(0, 1.50f, 0)),
        new("head", "neck", new Vector3(0, 1.58f, 0)),
        new("crest", "head", new Vector3(0, 1.84f, 0)),
        new("shoulder_l", "chest", new Vector3(0.24f, 1.44f, 0)),
        new("upper_arm_l", "shoulder_l", new Vector3(0.30f, 1.42f, 0)),
        new("lower_arm_l", "upper_arm_l", new Vector3(0.32f, 1.14f, 0)),
        new("hand_l", "lower_arm_l", new Vector3(0.33f, 0.88f, 0.02f)),
        new("shield", "hand_l", new Vector3(0.40f, 1.02f, 0.10f)),
        new("shoulder_r", "chest", new Vector3(-0.24f, 1.44f, 0)),
        new("upper_arm_r", "shoulder_r", new Vector3(-0.30f, 1.42f, 0)),
        new("lower_arm_r", "upper_arm_r", new Vector3(-0.32f, 1.14f, 0)),
        new("hand_r", "lower_arm_r", new Vector3(-0.33f, 0.88f, 0.02f)),
        new("weapon", "hand_r", new Vector3(-0.33f, 0.88f, 0.06f)),
        new("upper_leg_l", "hips", new Vector3(0.12f, 0.90f, 0)),
        new("lower_leg_l", "upper_leg_l", new Vector3(0.12f, 0.50f, 0)),
        new("foot_l", "lower_leg_l", new Vector3(0.12f, 0.10f, 0)),
        new("upper_leg_r", "hips", new Vector3(-0.12f, 0.90f, 0)),
        new("lower_leg_r", "upper_leg_r", new Vector3(-0.12f, 0.50f, 0)),
        new("foot_r", "lower_leg_r", new Vector3(-0.12f, 0.10f, 0)),
        new("cloak", "chest", new Vector3(0, 1.44f, -0.14f)),
    };

    private static PackedScene? _scene;

    public static void Clear() => _scene = null;

    public static Node3D Instantiate()
    {
        if (_scene == null)
        {
            var template = BuildTemplate();
            foreach (var child in template.GetChildren()) SetOwner(child, template);
            _scene = new PackedScene();
            _scene.Pack(template);
            template.Free();
        }
        return _scene.Instantiate<Node3D>();
    }

    private static void SetOwner(Node node, Node owner)
    {
        node.Owner = owner;
        foreach (var child in node.GetChildren()) SetOwner(child, owner);
    }

    private static Node3D BuildTemplate()
    {
        var root = new Node3D { Name = "StandIn" };
        var skeleton = new Skeleton3D { Name = "Skeleton" };
        root.AddChild(skeleton);

        var index = new Dictionary<string, int>();
        foreach (var def in Bones)
        {
            var i = skeleton.AddBone(def.Name);
            index[def.Name] = i;
            var parentOrigin = Vector3.Zero;
            if (def.Parent != null)
            {
                skeleton.SetBoneParent(i, index[def.Parent]);
                parentOrigin = Array.Find(Bones, b => b.Name == def.Parent)!.Origin;
            }
            var rest = new Transform3D(Basis.Identity, def.Origin - parentOrigin);
            skeleton.SetBoneRest(i, rest);
            skeleton.SetBonePosePosition(i, rest.Origin);
        }

        var mesh = BuildMesh(index);
        var body = new MeshInstance3D { Name = "Body", Mesh = mesh, Skin = skeleton.CreateSkinFromRestTransforms() };
        skeleton.AddChild(body);
        body.Skeleton = new NodePath("..");

        var player = new AnimationPlayer { Name = "AnimationPlayer" };
        root.AddChild(player);
        var library = new AnimationLibrary();
        library.AddAnimation("idle", Idle());
        library.AddAnimation("walk", Walk());
        library.AddAnimation("attack", Attack());
        library.AddAnimation("death", Death());
        library.AddAnimation("cast", Cast());
        player.AddAnimationLibrary("", library);
        return root;
    }

    // ------------------------------------------------------------------ mesh

    private static ArrayMesh BuildMesh(Dictionary<string, int> bone)
    {
        var clay = new Color("cfc7b6");
        var clayDark = new Color("a39a88");
        var clayLight = new Color("e4ddcd");
        var metal = new Color("8a8f99");
        var wood = Palette.Wood;
        var rng = new Random(7);

        var b = new MeshBuilder();   // body surface
        var t = new MeshBuilder();   // TeamColor surface

        Vector3 O(string name) => Array.Find(Bones, d => d.Name == name)!.Origin;

        b.Bone = bone["hips"];
        b.Prism(12, 0.84f, 0.17f, 1.08f, 0.16f, clayDark, capTop: true, capBottom: true);
        b.Bone = bone["spine"];
        b.Prism(12, 1.06f, 0.16f, 1.28f, 0.19f, clay, capTop: true, capBottom: true);
        t.Bone = bone["chest"];
        t.Blob(new Vector3(0, 1.36f, 0.02f), new Vector3(0.23f, 0.17f, 0.15f), Colors.White, rng, 0.04f, 1);
        // Tabard: front and back flaps in team colour.
        t.Bone = bone["spine"];
        t.Box(new Vector3(0, 1.02f, 0.165f), new Vector3(0.22f, 0.46f, 0.03f), Colors.White, 1.0f, new Color(0.8f, 0.8f, 0.8f));
        t.Bone = bone["cloak"];
        t.Box(new Vector3(0, 1.10f, -0.17f), new Vector3(0.30f, 0.66f, 0.03f), new Color(0.85f, 0.85f, 0.85f), 0.8f);

        b.Bone = bone["neck"];
        b.Prism(8, 1.48f, 0.07f, 1.60f, 0.065f, clayDark, capTop: false);
        b.Bone = bone["head"];
        b.Blob(new Vector3(0, 1.70f, 0.01f), new Vector3(0.14f, 0.15f, 0.145f), clayLight, rng, 0.03f, 2);
        b.Box(new Vector3(0, 1.69f, 0.135f), new Vector3(0.13f, 0.035f, 0.03f), clayDark.Darkened(0.4f));   // visor: shows the facing
        t.Bone = bone["crest"];
        t.Box(new Vector3(0, 1.88f, -0.02f), new Vector3(0.035f, 0.10f, 0.24f), Colors.White, 0.7f);

        foreach (var (side, sx) in new[] { ("l", 1f), ("r", -1f) })
        {
            b.Bone = bone[$"shoulder_{side}"];
            b.Blob(O($"upper_arm_{side}") + new Vector3(0, 0.02f, 0), new Vector3(0.10f, 0.09f, 0.10f), metal, rng, 0.04f, 1);
            b.Bone = bone[$"upper_arm_{side}"];
            b.Xf = new Transform3D(Basis.Identity, new Vector3(O($"upper_arm_{side}").X + 0.01f * sx, 0, 0));
            b.Prism(12, 1.12f, 0.058f, 1.40f, 0.07f, clay, capTop: true, capBottom: true);
            b.Bone = bone[$"lower_arm_{side}"];
            b.Xf = new Transform3D(Basis.Identity, new Vector3(O($"lower_arm_{side}").X, 0, 0.01f));
            b.Prism(12, 0.88f, 0.05f, 1.15f, 0.06f, clayDark, capTop: true, capBottom: true);
            b.Xf = Transform3D.Identity;
            b.Bone = bone[$"hand_{side}"];
            b.Blob(O($"hand_{side}") + new Vector3(0, -0.04f, 0.01f), new Vector3(0.055f, 0.065f, 0.055f), clayLight, rng, 0.04f, 1);

            b.Bone = bone[$"upper_leg_{side}"];
            b.Xf = new Transform3D(Basis.Identity, new Vector3(0.12f * sx, 0, 0));
            b.Prism(12, 0.50f, 0.075f, 0.90f, 0.095f, clay, capTop: true, capBottom: true);
            b.Bone = bone[$"lower_leg_{side}"];
            b.Prism(12, 0.10f, 0.06f, 0.52f, 0.075f, clayDark, capTop: true, capBottom: true);
            b.Xf = Transform3D.Identity;
            b.Bone = bone[$"foot_{side}"];
            b.Box(new Vector3(0.12f * sx, 0.05f, 0.05f), new Vector3(0.11f, 0.10f, 0.25f), wood.Darkened(0.2f), 0.85f);
        }

        // Spear in the right hand, pointing up and slightly forward.
        b.Bone = bone["weapon"];
        b.Xf = new Transform3D(new Basis(Vector3.Right, 0.18f), O("weapon"));
        b.Prism(6, -0.55f, 0.018f, 1.15f, 0.018f, wood, capTop: false, capBottom: true);
        b.Prism(6, 1.15f, 0.045f, 1.42f, 0f, metal.Lightened(0.2f), capBottom: true);
        b.Xf = Transform3D.Identity;

        // Round shield on the left arm, facing forward.
        t.Bone = bone["shield"];
        t.Xf = new Transform3D(new Basis(Vector3.Right, Mathf.Pi / 2f), O("shield") + new Vector3(0, 0, 0.02f));
        t.Prism(12, 0f, 0.22f, 0.035f, 0.20f, Colors.White, capTop: true, capBottom: true, topColor: new Color(0.9f, 0.9f, 0.9f));
        t.Xf = Transform3D.Identity;
        b.Bone = bone["shield"];
        b.Xf = new Transform3D(new Basis(Vector3.Right, Mathf.Pi / 2f), O("shield") + new Vector3(0, 0, 0.055f));
        b.Prism(8, 0f, 0.06f, 0.03f, 0.03f, metal.Lightened(0.15f), capTop: true);
        b.Xf = Transform3D.Identity;

        var bodyMat = new StandardMaterial3D
        {
            ResourceName = "StandInBody",
            VertexColorUseAsAlbedo = true,
            VertexColorIsSrgb = true,
            Roughness = 0.85f,
            MetallicSpecular = 0.3f,
        };
        var teamMat = new StandardMaterial3D
        {
            ResourceName = TeamColors.MaterialName,
            AlbedoColor = Palette.TeamNeutral,
            VertexColorUseAsAlbedo = true,
            VertexColorIsSrgb = true,
            Roughness = 0.75f,
        };
        var mesh = new ArrayMesh();
        b.AddTo(mesh, bodyMat, skinned: true, surfaceName: "Body");
        t.AddTo(mesh, teamMat, skinned: true, surfaceName: TeamColors.MaterialName);
        return mesh;
    }

    // ------------------------------------------------------------------ animations

    private static int RotTrack(Animation anim, string bone)
    {
        var track = anim.AddTrack(Animation.TrackType.Rotation3D);
        anim.TrackSetPath(track, new NodePath($"Skeleton:{bone}"));
        anim.TrackSetInterpolationType(track, Animation.InterpolationType.Linear);
        return track;
    }

    /// <summary>Keys are (time, degrees around X, Y, Z).</summary>
    private static void Rot(Animation anim, string bone, params (float T, float X, float Y, float Z)[] keys)
    {
        var track = RotTrack(anim, bone);
        foreach (var k in keys)
        {
            var q = Quaternion.FromEuler(new Vector3(Mathf.DegToRad(k.X), Mathf.DegToRad(k.Y), Mathf.DegToRad(k.Z)));
            anim.RotationTrackInsertKey(track, k.T, q);
        }
    }

    private static void Pos(Animation anim, string bone, params (float T, float X, float Y, float Z)[] keys)
    {
        var def = Array.Find(Bones, b => b.Name == bone)!;
        var parent = def.Parent == null ? Vector3.Zero : Array.Find(Bones, b => b.Name == def.Parent)!.Origin;
        var rest = def.Origin - parent;
        var track = anim.AddTrack(Animation.TrackType.Position3D);
        anim.TrackSetPath(track, new NodePath($"Skeleton:{bone}"));
        foreach (var k in keys) anim.PositionTrackInsertKey(track, k.T, rest + new Vector3(k.X, k.Y, k.Z));
    }

    private static Animation Idle()
    {
        var a = new Animation { Length = 2.0f, LoopMode = Animation.LoopModeEnum.Linear };
        Rot(a, "chest", (0, 0, 0, 0), (1.0f, 3, 0, 0), (2.0f, 0, 0, 0));
        Rot(a, "head", (0, 0, -6, 0), (1.0f, -2, 6, 0), (2.0f, 0, -6, 0));
        Rot(a, "upper_arm_l", (0, 0, 0, 6), (1.0f, -4, 0, 9), (2.0f, 0, 0, 6));
        Rot(a, "upper_arm_r", (0, -10, 0, -6), (1.0f, -14, 0, -9), (2.0f, -10, 0, -6));
        Rot(a, "lower_arm_l", (0, -50, 0, 0), (2.0f, -50, 0, 0));
        Pos(a, "hips", (0, 0, 0, 0), (1.0f, 0, -0.012f, 0), (2.0f, 0, 0, 0));
        return a;
    }

    private static Animation Walk()
    {
        var a = new Animation { Length = 0.8f, LoopMode = Animation.LoopModeEnum.Linear };
        Rot(a, "upper_leg_l", (0, -32, 0, 0), (0.4f, 28, 0, 0), (0.8f, -32, 0, 0));
        Rot(a, "upper_leg_r", (0, 28, 0, 0), (0.4f, -32, 0, 0), (0.8f, 28, 0, 0));
        Rot(a, "lower_leg_l", (0, 6, 0, 0), (0.2f, 8, 0, 0), (0.4f, 12, 0, 0), (0.6f, 55, 0, 0), (0.8f, 6, 0, 0));
        Rot(a, "lower_leg_r", (0, 12, 0, 0), (0.2f, 55, 0, 0), (0.4f, 6, 0, 0), (0.6f, 8, 0, 0), (0.8f, 12, 0, 0));
        Rot(a, "upper_arm_l", (0, 18, 0, 6), (0.4f, -22, 0, 6), (0.8f, 18, 0, 6));
        Rot(a, "lower_arm_l", (0, -60, 0, 0), (0.8f, -60, 0, 0));
        Rot(a, "upper_arm_r", (0, -24, 0, -6), (0.4f, 8, 0, -6), (0.8f, -24, 0, -6));
        Rot(a, "chest", (0, 4, 7, 0), (0.4f, 4, -7, 0), (0.8f, 4, 7, 0));
        Rot(a, "cloak", (0, -10, 0, 0), (0.2f, -20, 0, 0), (0.4f, -10, 0, 0), (0.6f, -20, 0, 0), (0.8f, -10, 0, 0));
        Pos(a, "hips", (0, 0, 0, 0), (0.2f, 0, 0.035f, 0), (0.4f, 0, 0, 0), (0.6f, 0, 0.035f, 0), (0.8f, 0, 0, 0));
        return a;
    }

    private static Animation Attack()
    {
        var a = new Animation { Length = 1.0f, LoopMode = Animation.LoopModeEnum.None };
        Rot(a, "chest", (0, 0, 0, 0), (0.28f, -4, -28, 0), (0.42f, 12, 22, 0), (0.7f, 4, 6, 0), (1.0f, 0, 0, 0));
        // The spear rests pointing up; to thrust forward it has to turn against the arm's swing.
        Rot(a, "upper_arm_r", (0, -10, 0, -6), (0.28f, 40, 0, -20), (0.42f, -50, 0, -8), (0.7f, -40, 0, -6), (1.0f, -10, 0, -6));
        Rot(a, "lower_arm_r", (0, 0, 0, 0), (0.28f, -70, 0, 0), (0.42f, -30, 0, 0), (0.7f, -20, 0, 0), (1.0f, 0, 0, 0));
        Rot(a, "weapon", (0, 0, 0, 0), (0.28f, 60, 0, 0), (0.42f, 170, 0, 0), (0.7f, 120, 0, 0), (1.0f, 0, 0, 0));
        Rot(a, "upper_arm_l", (0, 0, 0, 6), (0.3f, -40, 0, 10), (0.7f, -30, 0, 8), (1.0f, 0, 0, 6));
        Rot(a, "lower_arm_l", (0, -50, 0, 0), (1.0f, -50, 0, 0));
        Rot(a, "upper_leg_l", (0, 0, 0, 0), (0.42f, -30, 0, 0), (1.0f, 0, 0, 0));
        Rot(a, "lower_leg_l", (0, 0, 0, 0), (0.42f, 25, 0, 0), (1.0f, 0, 0, 0));
        Rot(a, "upper_leg_r", (0, 0, 0, 0), (0.42f, 18, 0, 0), (1.0f, 0, 0, 0));
        Pos(a, "hips", (0, 0, 0, 0), (0.42f, 0, -0.06f, 0.16f), (1.0f, 0, 0, 0));
        return a;
    }

    private static Animation Death()
    {
        var a = new Animation { Length = 1.2f, LoopMode = Animation.LoopModeEnum.None };
        Rot(a, "root", (0, 0, 0, 0), (0.25f, 10, 0, 4), (0.75f, -84, 0, 8), (0.9f, -80, 0, 8), (1.2f, -86, 0, 8));
        Pos(a, "root", (0, 0, 0, 0), (0.25f, 0, 0, -0.05f), (0.75f, 0, 0.14f, -0.5f), (1.2f, 0, 0.14f, -0.5f));
        Rot(a, "upper_arm_l", (0, 0, 0, 6), (0.75f, -30, 0, 75), (1.2f, -30, 0, 80));
        Rot(a, "upper_arm_r", (0, -10, 0, -6), (0.75f, -20, 0, -70), (1.2f, -20, 0, -76));
        Rot(a, "upper_leg_l", (0, 0, 0, 0), (0.4f, -30, 0, 0), (0.75f, -6, 0, 10), (1.2f, -6, 0, 10));
        Rot(a, "lower_leg_l", (0, 0, 0, 0), (0.4f, 50, 0, 0), (0.75f, 14, 0, 0), (1.2f, 14, 0, 0));
        Rot(a, "head", (0, 0, 0, 0), (0.75f, -20, 14, 0), (1.2f, -20, 14, 0));
        Rot(a, "weapon", (0, 0, 0, 0), (0.75f, 30, 0, -50), (1.2f, 30, 0, -50));
        return a;
    }

    private static Animation Cast()
    {
        var a = new Animation { Length = 1.2f, LoopMode = Animation.LoopModeEnum.None };
        Rot(a, "upper_arm_l", (0, 0, 0, 6), (0.4f, -150, 0, 20), (0.8f, -160, 0, 28), (1.2f, 0, 0, 6));
        Rot(a, "upper_arm_r", (0, -10, 0, -6), (0.4f, -150, 0, -20), (0.8f, -160, 0, -28), (1.2f, -10, 0, -6));
        Rot(a, "chest", (0, 0, 0, 0), (0.4f, -12, 0, 0), (0.8f, -14, 0, 0), (1.2f, 0, 0, 0));
        Rot(a, "head", (0, 0, 0, 0), (0.4f, -18, 0, 0), (0.8f, -20, 0, 0), (1.2f, 0, 0, 0));
        Pos(a, "hips", (0, 0, 0, 0), (0.6f, 0, 0.05f, 0), (1.2f, 0, 0, 0));
        return a;
    }
}
