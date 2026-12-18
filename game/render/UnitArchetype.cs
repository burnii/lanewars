using System;
using System.Collections.Generic;
using Godot;

namespace LaneWars.Render;

/// <summary>One baked animation of a unit type: a block of rows in the bone texture.</summary>
public sealed class UnitClip
{
    public string Name = "";
    public int StartRow;
    /// <summary>Number of frame intervals; the block has Frames + 1 rows.</summary>
    public int Frames;
    public float Length;
    public float Fps;
    public bool Loop;
}

/// <summary>
/// Everything the renderers need to know about one unit type, prepared once:
///  - how to make a node instance of it (for the node renderer and the viewer), and
///  - the data for GPU-instanced drawing: one merged mesh plus a texture that holds the bone
///    matrices of every animation frame (see <see cref="UnitBaker"/> and
///    shaders/unit_instanced.gdshader).
/// </summary>
public sealed class UnitArchetype
{
    public string Id = "";
    /// <summary>True if no model exists for the id and the code-built stand-in is used.</summary>
    public bool IsStandIn;
    public Func<Node3D> Instantiate = null!;

    public ArrayMesh Mesh = null!;
    public ImageTexture BoneTexture = null!;
    public ShaderMaterial Material = null!;
    public UnitClip[] Clips = Array.Empty<UnitClip>();
    /// <summary>Generous box for culling (covers every pose).</summary>
    public Aabb Bounds;
    /// <summary>Tight box of the model in the first frame of its first clip (idle), in model space.</summary>
    public Aabb PosedBounds;
    /// <summary>Top of the model in the idle pose, metres above its origin.</summary>
    public float Height;
    /// <summary>The model's sidecar (hit time, stride, attach points); null for the stand-in or a model without one.</summary>
    public ModelMeta? Meta;
    public int Triangles;
    public int Vertices;
    public int PaletteSize;
    public int Bones;
    public int SurfaceCount;
    public bool HasTeamColor;

    private readonly Dictionary<string, int> _clipIndex = new();

    public void IndexClips()
    {
        _clipIndex.Clear();
        for (var i = 0; i < Clips.Length; i++) _clipIndex[Clips[i].Name] = i;
    }

    /// <summary>Clip index by animation name; unknown names fall back to "idle", then to the first clip.</summary>
    public int ClipIndex(string animation)
    {
        if (_clipIndex.TryGetValue(animation, out var i)) return i;
        return _clipIndex.TryGetValue(UnitAnim.Idle, out i) ? i : 0;
    }

    public bool HasClip(string animation) => _clipIndex.ContainsKey(animation);
}

/// <summary>Cache of unit archetypes by unit id. Baking needs a node inside the scene tree as a host.</summary>
public static class UnitArchetypes
{
    private static readonly Dictionary<string, UnitArchetype> Cache = new();

    public static UnitArchetype Get(string unitId, Node host)
    {
        if (Cache.TryGetValue(unitId, out var arch)) return arch;
        var hasModel = unitId != StandInUnit.Id && ModelLibrary.Exists(ModelKind.Unit, unitId);
        Func<Node3D> make = hasModel
            ? () => ModelLibrary.Instantiate(ModelKind.Unit, unitId)!
            : StandInUnit.Instantiate;
        var start = Time.GetTicksUsec();
        arch = UnitBaker.Bake(unitId, make, host);
        arch.IsStandIn = !hasModel;
        if (hasModel && ModelLibrary.MetaOf(ModelKind.Unit, unitId) is { } meta)
        {
            arch.Meta = meta;
            if (meta.Points.TryGetValue(ModelMeta.PointOverhead, out var overhead)) arch.Height = overhead.Y;
        }
        Cache[unitId] = arch;
        var ms = (Time.GetTicksUsec() - start) / 1000.0;
        GD.Print($"[units] baked '{unitId}'{(hasModel ? "" : " (stand-in)")}: {arch.Triangles} tris, {arch.Bones} bones, " +
                 $"{arch.Clips.Length} clips, texture {arch.BoneTexture.GetWidth()}x{arch.BoneTexture.GetHeight()}, {ms:0.0} ms");
        return arch;
    }

    /// <summary>Bakes an archetype from an arbitrary scene (asset viewer: files outside the model folders).</summary>
    public static UnitArchetype BakeFrom(string id, Func<Node3D> make, Node host) => UnitBaker.Bake(id, make, host);

    /// <summary>Makes an archetype baked elsewhere available under an id.</summary>
    public static void Register(string unitId, UnitArchetype archetype) => Cache[unitId] = archetype;

    public static void Clear()
    {
        Cache.Clear();
        StandInUnit.Clear();
        UnitBaker.Clear();
    }
}

/// <summary>Animation names from the asset contract.</summary>
public static class UnitAnim
{
    public const string Idle = "idle";
    public const string Walk = "walk";
    public const string Attack = "attack";
    public const string Death = "death";
    public const string Cast = "cast";

    /// <summary>Preferred order of clips in the bone texture and in the viewer.</summary>
    public static readonly string[] Order = { Idle, Walk, Attack, Death, Cast };
}
