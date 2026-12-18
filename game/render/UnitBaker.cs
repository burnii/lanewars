using System;
using System.Collections.Generic;
using Godot;

namespace LaneWars.Render;

/// <summary>
/// Turns a rigged unit scene into data for GPU-instanced drawing.
///
/// Idea: instead of one skeleton per unit on the CPU, every animation is sampled once at
/// <see cref="Fps"/> and the resulting bone matrices are written into a float texture
/// (one row per frame, three texels per matrix). All meshes of the model are merged into a
/// single surface whose vertices carry, in custom channels, their bone indices, weights,
/// flat colour and material values. The vertex shader then skins each instance by reading the
/// row for that instance's current animation time. The texture is filtered linearly along the
/// frame axis, which interpolates between frames for free.
///
/// Mesh channels written here (read by shaders/unit_instanced.gdshader):
///   CUSTOM0 = 4 palette indices            CUSTOM1 = 4 weights
///   CUSTOM2 = team mask, roughness, metallic, emission strength
///   CUSTOM3 = albedo (sRGB, 8 bit)
/// The palette has one entry per skin bind, plus one per rigid (unskinned) mesh node.
/// </summary>
public static class UnitBaker
{
    public const float Fps = 30f;

    private static Shader? _shader;

    public static void Clear() => _shader = null;

    private sealed class PaletteEntry
    {
        public Skeleton3D? Skeleton;
        public int Bone = -1;
        public Transform3D Bind = Transform3D.Identity;
        public Node3D Node = null!; // skinned: the mesh instance; rigid: the mesh instance itself
    }

    public static UnitArchetype Bake(string id, Func<Node3D> make, Node host)
    {
        var instance = make();
        instance.Visible = false;
        host.AddChild(instance);
        try
        {
            return BakeInstance(id, make, instance);
        }
        finally
        {
            host.RemoveChild(instance);
            instance.Free();
        }
    }

    private static UnitArchetype BakeInstance(string id, Func<Node3D> make, Node3D root)
    {
        var arch = new UnitArchetype { Id = id, Instantiate = make };
        var meshes = TeamColors.FindMeshes(root);
        var player = ModelLibrary.FindAnimationPlayer(root);
        var rootInverse = root.GlobalTransform.AffineInverse();

        // ---- palette and merged mesh
        var palette = new List<PaletteEntry>();
        var verts = new List<Vector3>();
        var normals = new List<Vector3>();
        var custom0 = new List<float>();
        var custom1 = new List<float>();
        var custom2 = new List<float>();
        var custom3 = new List<byte>();
        var indices = new List<int>();
        var skeletons = new HashSet<Skeleton3D>();
        var bestBone = new int[4];
        var bestWeight = new float[4];

        foreach (var mi in meshes)
        {
            var mesh = mi.Mesh;
            if (mesh == null) continue;
            var skeleton = mi.Skin != null || !mi.Skeleton.IsEmpty ? mi.GetNodeOrNull<Skeleton3D>(mi.Skeleton) : null;
            var skin = mi.Skin;
            if (skeleton != null && skin == null) skin = skeleton.CreateSkinFromRestTransforms();

            var paletteOffset = palette.Count;
            var skinned = false;
            if (skeleton != null && skin != null)
            {
                skeletons.Add(skeleton);
                for (var b = 0; b < skin.GetBindCount(); b++)
                {
                    var bone = skin.GetBindBone(b);
                    if (bone < 0) bone = skeleton.FindBone(skin.GetBindName(b));
                    palette.Add(new PaletteEntry { Skeleton = skeleton, Bone = bone, Bind = skin.GetBindPose(b), Node = mi });
                }
                skinned = true;
            }
            var rigidEntry = -1;

            for (var s = 0; s < mesh.GetSurfaceCount(); s++)
            {
                var arrays = mesh.SurfaceGetArrays(s);
                var v = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                if (v.Length == 0) continue;
                var n = arrays[(int)Mesh.ArrayType.Normal].VariantType == Variant.Type.Nil
                    ? Array.Empty<Vector3>() : arrays[(int)Mesh.ArrayType.Normal].AsVector3Array();
                var c = arrays[(int)Mesh.ArrayType.Color].VariantType == Variant.Type.Nil
                    ? Array.Empty<Color>() : arrays[(int)Mesh.ArrayType.Color].AsColorArray();
                var bi = arrays[(int)Mesh.ArrayType.Bones].VariantType == Variant.Type.Nil
                    ? Array.Empty<int>() : arrays[(int)Mesh.ArrayType.Bones].AsInt32Array();
                var bw = arrays[(int)Mesh.ArrayType.Weights].VariantType == Variant.Type.Nil
                    ? Array.Empty<float>() : arrays[(int)Mesh.ArrayType.Weights].AsFloat32Array();
                var idx = arrays[(int)Mesh.ArrayType.Index].VariantType == Variant.Type.Nil
                    ? Array.Empty<int>() : arrays[(int)Mesh.ArrayType.Index].AsInt32Array();

                var perVertex = bi.Length / v.Length; // 4 or 8 (or 0)
                var surfaceSkinned = skinned && perVertex >= 4 && bw.Length == bi.Length;
                if (!surfaceSkinned && rigidEntry < 0)
                {
                    rigidEntry = palette.Count;
                    palette.Add(new PaletteEntry { Node = mi });
                }

                // Material → flat per-vertex values.
                var mat = mi.GetSurfaceOverrideMaterial(s) ?? mesh.SurfaceGetMaterial(s);
                var isTeam = mesh.SurfaceGetMaterial(s)?.ResourceName == TeamColors.MaterialName;
                var albedo = Colors.White;
                var useVertexColor = c.Length == v.Length;
                var vertexColorIsSrgb = false;
                float roughness = 0.85f, metallic = 0f, emission = 0f;
                var emissionColor = Colors.Black;
                if (mat is BaseMaterial3D bm)
                {
                    albedo = bm.AlbedoColor;
                    useVertexColor = useVertexColor && bm.VertexColorUseAsAlbedo;
                    vertexColorIsSrgb = bm.VertexColorIsSrgb;
                    roughness = bm.Roughness;
                    metallic = bm.Metallic;
                    if (bm.EmissionEnabled && bm.Emission.Luminance > 0.001f)
                    {
                        emission = bm.EmissionEnergyMultiplier;
                        emissionColor = bm.Emission;
                    }
                }
                if (isTeam) arch.HasTeamColor = true;
                arch.SurfaceCount++;

                var baseVertex = verts.Count;
                for (var i = 0; i < v.Length; i++)
                {
                    verts.Add(v[i]);
                    normals.Add(i < n.Length ? n[i] : Vector3.Up);

                    if (surfaceSkinned)
                    {
                        // Keep the four strongest influences and renormalise.
                        Array.Clear(bestBone);
                        Array.Clear(bestWeight);
                        for (var k = 0; k < perVertex; k++)
                        {
                            var w = bw[i * perVertex + k];
                            var bIndex = bi[i * perVertex + k];
                            for (var slot = 0; slot < 4; slot++)
                            {
                                if (w <= bestWeight[slot]) continue;
                                for (var m = 3; m > slot; m--) { bestWeight[m] = bestWeight[m - 1]; bestBone[m] = bestBone[m - 1]; }
                                bestWeight[slot] = w;
                                bestBone[slot] = bIndex;
                                break;
                            }
                        }
                        var sum = bestWeight[0] + bestWeight[1] + bestWeight[2] + bestWeight[3];
                        if (sum <= 1e-6f) { bestWeight[0] = 1f; sum = 1f; }
                        for (var k = 0; k < 4; k++)
                        {
                            custom0.Add(paletteOffset + bestBone[k]);
                            custom1.Add(bestWeight[k] / sum);
                        }
                    }
                    else
                    {
                        custom0.Add(rigidEntry); custom0.Add(0); custom0.Add(0); custom0.Add(0);
                        custom1.Add(1f); custom1.Add(0); custom1.Add(0); custom1.Add(0);
                    }

                    custom2.Add(isTeam ? 1f : 0f);
                    custom2.Add(roughness);
                    custom2.Add(metallic);
                    custom2.Add(emission);

                    // Final flat colour, kept in sRGB so 8 bits per channel are enough.
                    Color col;
                    if (isTeam)
                    {
                        // Team surfaces: only the painted brightness matters (see team_color.gdshader,
                        // which reads the raw vertex colour); the material's own colour is replaced.
                        col = c.Length == v.Length ? c[i].LinearToSrgb() : Colors.White;
                    }
                    else if (emission > 0f)
                    {
                        // Glow surfaces: the shader emits this colour x energy (see unit_instanced.gdshader).
                        col = emissionColor;
                    }
                    else if (useVertexColor)
                    {
                        var vc = c[i];
                        if (vertexColorIsSrgb) vc = vc.SrgbToLinear();
                        col = (albedo.SrgbToLinear() * vc).LinearToSrgb();
                    }
                    else
                    {
                        col = albedo;
                    }
                    custom3.Add((byte)Mathf.Clamp(Mathf.RoundToInt(col.R * 255f), 0, 255));
                    custom3.Add((byte)Mathf.Clamp(Mathf.RoundToInt(col.G * 255f), 0, 255));
                    custom3.Add((byte)Mathf.Clamp(Mathf.RoundToInt(col.B * 255f), 0, 255));
                    custom3.Add(255);
                }
                if (idx.Length > 0)
                {
                    foreach (var i in idx) indices.Add(baseVertex + i);
                }
                else
                {
                    for (var i = 0; i < v.Length; i++) indices.Add(baseVertex + i);
                }
            }
        }

        if (verts.Count == 0 || palette.Count == 0)
            throw new InvalidOperationException($"Unit '{id}' has no mesh to bake.");

        arch.PaletteSize = palette.Count;
        arch.Vertices = verts.Count;
        arch.Triangles = indices.Count / 3;
        foreach (var sk in skeletons) arch.Bones += sk.GetBoneCount();

        // ---- animation sampling
        var clipNames = new List<string>();
        if (player != null)
        {
            var available = new List<string>(player.GetAnimationList());
            foreach (var wanted in UnitAnim.Order)
                if (available.Contains(wanted)) clipNames.Add(wanted);
            foreach (var other in available)
                if (!clipNames.Contains(other) && other != "RESET") clipNames.Add(other);
        }

        var clips = new List<UnitClip>();
        var rows = 0;
        foreach (var name in clipNames)
        {
            var anim = player!.GetAnimation(name);
            var loop = anim.LoopMode != Animation.LoopModeEnum.None;
            var length = (float)anim.Length;
            var frames = Mathf.Max(1, loop ? Mathf.RoundToInt(length * Fps) : Mathf.CeilToInt(length * Fps));
            clips.Add(new UnitClip
            {
                Name = ModelLibrary.BaseName(name), StartRow = rows, Frames = frames, Length = length,
                Fps = frames / Mathf.Max(length, 1e-4f), Loop = loop,
            });
            rows += frames + 1;
        }
        var hasClips = clips.Count > 0;
        if (!hasClips)
        {
            // No animation: one row with the rest pose, exposed as a one-frame "idle".
            clips.Add(new UnitClip { Name = UnitAnim.Idle, StartRow = 0, Frames = 1, Length = 1f, Fps = 1f, Loop = true });
            rows = 2;
        }

        var width = palette.Count * 3;
        var data = new float[width * rows * 4];

        void WriteRow(int row)
        {
            for (var e = 0; e < palette.Count; e++)
            {
                var entry = palette[e];
                Transform3D m;
                if (entry.Skeleton != null)
                {
                    var pose = entry.Bone >= 0 ? entry.Skeleton.GetBoneGlobalPose(entry.Bone) : Transform3D.Identity;
                    m = rootInverse * entry.Node.GlobalTransform * pose * entry.Bind;
                }
                else
                {
                    m = rootInverse * RigidTransform(entry.Node);
                }
                var o = (row * width + e * 3) * 4;
                data[o + 0] = m.Basis.X.X; data[o + 1] = m.Basis.Y.X; data[o + 2] = m.Basis.Z.X; data[o + 3] = m.Origin.X;
                data[o + 4] = m.Basis.X.Y; data[o + 5] = m.Basis.Y.Y; data[o + 6] = m.Basis.Z.Y; data[o + 7] = m.Origin.Y;
                data[o + 8] = m.Basis.X.Z; data[o + 9] = m.Basis.Y.Z; data[o + 10] = m.Basis.Z.Z; data[o + 11] = m.Origin.Z;
            }
        }

        if (hasClips)
        {
            for (var ci = 0; ci < clips.Count; ci++)
            {
                var clip = clips[ci];
                // Bones a clip does not key must be at rest, not where the previous clip left them.
                foreach (var sk in skeletons) sk.ResetBonePoses();
                player!.Stop();
                player.Play(clipNames[ci]);
                for (var f = 0; f <= clip.Frames; f++)
                {
                    // A looping clip ends on its first frame again so the wrap-around is seamless.
                    var t = clip.Loop && f == clip.Frames ? 0f : Mathf.Min(f / clip.Fps, clip.Length);
                    player.Seek(t, true);
                    WriteRow(clip.StartRow + f);
                }
            }
            player!.Stop();
        }
        else
        {
            WriteRow(0);
            WriteRow(1);
        }

        // Tight bounds of the first baked pose (CPU skinning of row 0).
        {
            var min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            var max = -min;
            for (var i = 0; i < verts.Count; i++)
            {
                var p = Vector3.Zero;
                var v = verts[i];
                for (var k = 0; k < 4; k++)
                {
                    var w = custom1[i * 4 + k];
                    if (w <= 0f) continue;
                    var o = (int)custom0[i * 4 + k] * 12;
                    p += w * new Vector3(
                        data[o + 0] * v.X + data[o + 1] * v.Y + data[o + 2] * v.Z + data[o + 3],
                        data[o + 4] * v.X + data[o + 5] * v.Y + data[o + 6] * v.Z + data[o + 7],
                        data[o + 8] * v.X + data[o + 9] * v.Y + data[o + 10] * v.Z + data[o + 11]);
                }
                min = min.Min(p);
                max = max.Max(p);
            }
            arch.PosedBounds = new Aabb(min, max - min);
            arch.Height = max.Y;
        }

        var bytes = new byte[data.Length * sizeof(float)];
        Buffer.BlockCopy(data, 0, bytes, 0, bytes.Length);
        var image = Image.CreateFromData(width, rows, false, Image.Format.Rgbaf, bytes);
        arch.BoneTexture = ImageTexture.CreateFromImage(image);
        arch.Clips = clips.ToArray();
        arch.IndexClips();

        // ---- merged mesh
        var meshArrays = new Godot.Collections.Array();
        meshArrays.Resize((int)Mesh.ArrayType.Max);
        meshArrays[(int)Mesh.ArrayType.Vertex] = verts.ToArray();
        meshArrays[(int)Mesh.ArrayType.Normal] = normals.ToArray();
        meshArrays[(int)Mesh.ArrayType.Custom0] = custom0.ToArray();
        meshArrays[(int)Mesh.ArrayType.Custom1] = custom1.ToArray();
        meshArrays[(int)Mesh.ArrayType.Custom2] = custom2.ToArray();
        meshArrays[(int)Mesh.ArrayType.Custom3] = custom3.ToArray();
        meshArrays[(int)Mesh.ArrayType.Index] = indices.ToArray();
        var format =
            ((long)Mesh.ArrayCustomFormat.RgbaFloat << (int)Mesh.ArrayFormat.FormatCustom0Shift) |
            ((long)Mesh.ArrayCustomFormat.RgbaFloat << (int)Mesh.ArrayFormat.FormatCustom1Shift) |
            ((long)Mesh.ArrayCustomFormat.RgbaFloat << (int)Mesh.ArrayFormat.FormatCustom2Shift) |
            ((long)Mesh.ArrayCustomFormat.Rgba8Unorm << (int)Mesh.ArrayFormat.FormatCustom3Shift);
        arch.Mesh = new ArrayMesh();
        arch.Mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, meshArrays, null, null, (Mesh.ArrayFormat)format);

        // Bounds: rest-pose box, grown so that attack and death poses stay inside.
        var aabb = new Aabb(verts[0], Vector3.Zero);
        foreach (var p in verts) aabb = aabb.Expand(p);
        var reach = Mathf.Max(aabb.Size.Y, Mathf.Max(aabb.Size.X, aabb.Size.Z));
        arch.Bounds = new Aabb(new Vector3(-reach, -0.2f, -reach), new Vector3(reach * 2f, reach + 0.6f, reach * 2f));
        arch.Mesh.CustomAabb = arch.Bounds;

        _shader ??= GD.Load<Shader>("res://shaders/unit_instanced.gdshader");
        arch.Material = new ShaderMaterial { Shader = _shader };
        arch.Material.SetShaderParameter("bone_tex", arch.BoneTexture);
        arch.Material.SetShaderParameter("bone_tex_size", new Vector2(width, rows));
        arch.Mesh.SurfaceSetMaterial(0, arch.Material);
        return arch;
    }

    /// <summary>
    /// Global transform of an unskinned mesh node. If it hangs under a BoneAttachment3D, the
    /// bone pose is read from the skeleton directly, because attachments only update on the
    /// next frame.
    /// </summary>
    private static Transform3D RigidTransform(Node3D node)
    {
        var chain = Transform3D.Identity;
        Node? current = node;
        while (current is Node3D n3)
        {
            if (n3 is BoneAttachment3D attachment && attachment.GetParent() is Skeleton3D skeleton)
            {
                var bone = attachment.BoneIdx >= 0 ? attachment.BoneIdx : skeleton.FindBone(attachment.BoneName);
                if (bone >= 0) return skeleton.GlobalTransform * skeleton.GetBoneGlobalPose(bone) * chain;
            }
            chain = n3.Transform * chain;
            current = n3.GetParent();
        }
        return node.GlobalTransform;
    }
}
