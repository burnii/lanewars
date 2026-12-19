using System.Collections.Generic;
using Godot;

namespace LaneWars.Render;

public enum ModelKind
{
    Unit,
    Building,
    Env,
    Projectile,
}

/// <summary>
/// Finds and loads the .glb models under game/assets/models (ARCHITECTURE.md §6) by id.
/// A model that has been imported by Godot is loaded as an imported scene; a file that is on
/// disk but not imported yet (fresh from Blender) is loaded directly with the glTF loader, so
/// new art shows up without an import run. Missing models return null and the caller uses a
/// placeholder.
/// </summary>
public static class ModelLibrary
{
    public const string Root = "res://assets/models";

    private static readonly Dictionary<string, PackedScene?> Cache = new();

    /// <summary>
    /// Looping comes from the model's sidecar (<see cref="ModelMeta"/>). These names are only the
    /// fallback for a model without one (ARCHITECTURE.md §6 names them as the looping clips).
    /// </summary>
    public static readonly HashSet<string> LoopingFallback = new() { "idle", "walk", "work" };

    /// <summary>Name of the emissive material in the asset contract.</summary>
    public const string GlowMaterialName = "Glow";

    /// <summary>
    /// Emission energy given to the "Glow" material of a model file. The files carry 1.0; the
    /// in-game strength is per model folder (and per id for exceptions) in config/client.json.
    /// </summary>
    public static float GlowEnergyFor(string path)
    {
        var file = path.Replace('\\', '/');
        var slash = file.LastIndexOf('/');
        var id = file.Substring(slash + 1).Replace(".glb", "");
        var folder = slash > 0 ? file.Substring(0, slash) : "";
        folder = folder.Substring(folder.LastIndexOf('/') + 1);
        return App.ClientConfig.GlowEnergy(folder, id);
    }

    /// <summary>The sidecar of a model, or null if it has none.</summary>
    public static ModelMeta? MetaOf(ModelKind kind, string id) => ModelMeta.ForModel(PathOf(kind, id));

    public static string Folder(ModelKind kind) => kind switch
    {
        ModelKind.Unit => "units",
        ModelKind.Building => "buildings",
        ModelKind.Env => "env",
        _ => "projectiles",
    };

    public static string PathOf(ModelKind kind, string id) => $"{Root}/{Folder(kind)}/{id}.glb";

    public static bool Exists(ModelKind kind, string id) => FileAccess.FileExists(PathOf(kind, id)) || ResourceLoader.Exists(PathOf(kind, id));

    /// <summary>
    /// Resolves what a person typed: a res:// path, an absolute or relative file path, or a bare
    /// asset id that is searched in all model folders. Returns null if nothing matches.
    /// </summary>
    public static string? Resolve(string idOrPath)
    {
        if (idOrPath.StartsWith("res://") || idOrPath.StartsWith("user://"))
            return FileAccess.FileExists(idOrPath) || ResourceLoader.Exists(idOrPath) ? idOrPath : null;
        if (idOrPath.Contains('/') || idOrPath.Contains('\\') || idOrPath.EndsWith(".glb"))
        {
            if (FileAccess.FileExists(idOrPath)) return idOrPath;
            var inModels = $"{Root}/{idOrPath.Replace('\\', '/')}";
            if (FileAccess.FileExists(inModels)) return inModels;
            if (FileAccess.FileExists(inModels + ".glb")) return inModels + ".glb";
            return null;
        }
        foreach (var kind in new[] { ModelKind.Unit, ModelKind.Building, ModelKind.Env, ModelKind.Projectile })
        {
            if (Exists(kind, idOrPath)) return PathOf(kind, idOrPath);
        }
        return null;
    }

    /// <summary>All model ids of a kind that are on disk right now.</summary>
    public static List<string> List(ModelKind kind)
    {
        var result = new List<string>();
        using var dir = DirAccess.Open($"{Root}/{Folder(kind)}");
        if (dir == null) return result;
        foreach (var file in dir.GetFiles())
        {
            if (file.EndsWith(".glb")) result.Add(file.Substring(0, file.Length - 4));
        }
        result.Sort();
        return result;
    }

    /// <summary>
    /// A fresh instance of a model, with looping set on its animations and, if a team is given,
    /// the team colour applied. Null if the model does not exist.
    /// </summary>
    public static Node3D? Instantiate(ModelKind kind, string id, Team? team = null)
        => Exists(kind, id) ? InstantiatePath(PathOf(kind, id), team) : null;

    public static Node3D? InstantiatePath(string path, Team? team = null)
    {
        var scene = LoadScene(path);
        if (scene == null) return null;
        var node = scene.Instantiate<Node3D>();
        if (team.HasValue) TeamColors.Apply(node, team.Value);
        return node;
    }

    private static PackedScene? LoadScene(string path)
    {
        if (Cache.TryGetValue(path, out var cached)) return cached;
        PackedScene? scene = null;
        if (path.StartsWith("res://") && ResourceLoader.Exists(path))
        {
            scene = ResourceLoader.Load<PackedScene>(path);
        }
        if (scene == null)
        {
            // Not imported (or outside the project): read the .glb directly.
            var doc = new GltfDocument();
            var state = new GltfState();
            var file = path.StartsWith("res://") || path.StartsWith("user://") ? ProjectSettings.GlobalizePath(path) : path;
            var err = doc.AppendFromFile(file, state);
            if (err == Error.Ok && doc.GenerateScene(state) is Node3D root)
            {
                SetOwnerRecursive(root, root);
                scene = new PackedScene();
                if (scene.Pack(root) != Error.Ok) scene = null;
                root.Free();
            }
            else
            {
                GD.PushError($"[models] cannot load '{path}': {err}");
            }
        }
        if (scene != null) Prepare(scene, ModelMeta.ForModel(path), GlowEnergyFor(path));
        Cache[path] = scene;
        return scene;
    }

    private static void SetOwnerRecursive(Node node, Node owner)
    {
        foreach (var child in node.GetChildren())
        {
            child.Owner = owner;
            SetOwnerRecursive(child, owner);
        }
    }

    /// <summary>
    /// One-time fix-ups on the resources a model scene shares between all its instances:
    ///  - loop modes from the sidecar (glTF cannot carry them);
    ///  - the in-game emission energy on "Glow" materials;
    ///  - vertex colours as albedo on every material whose mesh has a colour channel. The asset
    ///    contract paints models with vertex colours, but Godot's glTF import leaves that switch
    ///    off, which would render them white. glTF vertex colours are linear.
    /// </summary>
    private static void Prepare(PackedScene scene, ModelMeta? meta, float glowEnergy)
    {
        var probe = scene.Instantiate();
        foreach (var mi in TeamColors.FindMeshes(probe))
        {
            var mesh = mi.Mesh;
            if (mesh == null) continue;
            for (var s = 0; s < mesh.GetSurfaceCount(); s++)
            {
                if (mesh.SurfaceGetMaterial(s) is BaseMaterial3D glow && glow.ResourceName == GlowMaterialName && glow.EmissionEnabled)
                    glow.EmissionEnergyMultiplier = glowEnergy;
                if (mesh is not ArrayMesh am || (am.SurfaceGetFormat(s) & Mesh.ArrayFormat.FormatColor) == 0) continue;
                if (mesh.SurfaceGetMaterial(s) is BaseMaterial3D mat && !mat.VertexColorUseAsAlbedo)
                {
                    mat.VertexColorUseAsAlbedo = true;
                    mat.VertexColorIsSrgb = false;
                }
            }
        }
        foreach (var player in FindAnimationPlayers(probe))
        {
            foreach (var name in player.GetAnimationList())
            {
                var anim = player.GetAnimation(name);
                var baseName = BaseName(name);
                var loops = meta?.Animation(baseName)?.Loop ?? LoopingFallback.Contains(baseName);
                anim.LoopMode = loops ? Animation.LoopModeEnum.Linear : Animation.LoopModeEnum.None;
            }
        }
        probe.Free();
    }

    /// <summary>"library/walk" → "walk".</summary>
    public static string BaseName(string animation)
    {
        var slash = animation.LastIndexOf('/');
        return slash < 0 ? animation : animation.Substring(slash + 1);
    }

    public static List<AnimationPlayer> FindAnimationPlayers(Node root)
    {
        var list = new List<AnimationPlayer>();
        Collect(root, list);
        return list;

        static void Collect(Node n, List<AnimationPlayer> into)
        {
            if (n is AnimationPlayer p) into.Add(p);
            foreach (var c in n.GetChildren()) Collect(c, into);
        }
    }

    public static AnimationPlayer? FindAnimationPlayer(Node root)
    {
        var list = FindAnimationPlayers(root);
        return list.Count > 0 ? list[0] : null;
    }

    public static void Clear()
    {
        Cache.Clear();
        ModelMeta.Clear();
    }
}
