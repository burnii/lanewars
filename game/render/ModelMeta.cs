using System;
using System.Collections.Generic;
using System.Text.Json;
using Godot;

namespace LaneWars.Render;

/// <summary>One animation as described by a model's sidecar file.</summary>
public sealed class ModelAnimationMeta
{
    public float Seconds;
    public bool Loop;
    /// <summary>Time in the clip at which the hit lands or the projectile leaves (attack clips); negative if not given.</summary>
    public float HitSeconds = -1f;
    /// <summary>Distance the model travels in one walk cycle; 0 if not given.</summary>
    public float StrideMetres;
}

/// <summary>
/// The sidecar the art pipeline writes next to every model: <c>&lt;id&gt;.meta.json</c>
/// (ARCHITECTURE.md §6, ART_BIBLE.md §3). It carries what a .glb cannot or what should not be
/// measured at runtime: which animations loop, when an attack hits, the walk stride, the height
/// and named attach points. Nothing about an individual asset is written in C#; code that needs
/// such a value asks for it here.
///
/// Points and sizes are in the model's own space with Godot axes (y up, front = +Z), metres.
/// </summary>
public sealed class ModelMeta
{
    public string Id = "";
    public string Kind = "";
    public string Race = "";
    public float Height;
    /// <summary>Ground size the model was built for, metres (buildings); zero if not given.</summary>
    public Vector2 Footprint;
    public readonly Dictionary<string, Vector3> Points = new();
    public readonly Dictionary<string, ModelAnimationMeta> Animations = new();

    public const string PointOverhead = "overhead";
    public const string PointHit = "hit";
    public const string PointProjectileOrigin = "projectile_origin";
    public const string PointSpawn = "spawn";

    public Vector3 Point(string name, Vector3 fallback) => Points.TryGetValue(name, out var p) ? p : fallback;

    public ModelAnimationMeta? Animation(string name) => Animations.TryGetValue(name, out var a) ? a : null;

    private static readonly Dictionary<string, ModelMeta?> Cache = new();

    /// <summary>"…/militia.glb" → "…/militia.meta.json".</summary>
    public static string PathFor(string modelPath)
    {
        var dot = modelPath.LastIndexOf('.');
        return (dot < 0 ? modelPath : modelPath.Substring(0, dot)) + ".meta.json";
    }

    /// <summary>The sidecar of a model file, or null if there is none or it cannot be read (reported once).</summary>
    public static ModelMeta? ForModel(string modelPath)
    {
        if (Cache.TryGetValue(modelPath, out var cached)) return cached;
        ModelMeta? meta = null;
        var path = PathFor(modelPath);
        if (FileAccess.FileExists(path))
        {
            try
            {
                meta = Parse(FileAccess.GetFileAsString(path));
            }
            catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException)
            {
                GD.PushWarning($"[models] cannot read {path}: {ex.Message}");
            }
        }
        Cache[modelPath] = meta;
        return meta;
    }

    public static void Clear() => Cache.Clear();

    private static ModelMeta Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var meta = new ModelMeta
        {
            Id = Text(root, "id"),
            Kind = Text(root, "kind"),
            Race = Text(root, "race"),
            Height = Number(root, "height", 0f),
        };
        if (root.TryGetProperty("footprint", out var fp) && fp.ValueKind == JsonValueKind.Array && fp.GetArrayLength() >= 2)
            meta.Footprint = new Vector2(fp[0].GetSingle(), fp[1].GetSingle());
        if (root.TryGetProperty("points", out var points) && points.ValueKind == JsonValueKind.Object)
        {
            foreach (var p in points.EnumerateObject())
                if (p.Value.ValueKind == JsonValueKind.Array && p.Value.GetArrayLength() >= 3)
                    meta.Points[p.Name] = new Vector3(p.Value[0].GetSingle(), p.Value[1].GetSingle(), p.Value[2].GetSingle());
        }
        if (root.TryGetProperty("animations", out var anims) && anims.ValueKind == JsonValueKind.Object)
        {
            foreach (var a in anims.EnumerateObject())
            {
                if (a.Value.ValueKind != JsonValueKind.Object) continue;
                meta.Animations[a.Name] = new ModelAnimationMeta
                {
                    Seconds = Number(a.Value, "seconds", 0f),
                    Loop = a.Value.TryGetProperty("loop", out var loop) && loop.ValueKind == JsonValueKind.True,
                    HitSeconds = Number(a.Value, "hit_seconds", -1f),
                    StrideMetres = Number(a.Value, "stride_m", 0f),
                };
            }
        }
        return meta;
    }

    private static string Text(JsonElement e, string name)
        => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    private static float Number(JsonElement e, string name, float fallback)
        => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetSingle() : fallback;
}
