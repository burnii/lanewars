using System.Collections.Generic;
using Godot;
using LaneWars.World;

namespace LaneWars.Render;

public enum Team
{
    Blue = 0,
    Red = 1,
    Neutral = 2,
}

/// <summary>
/// Team colour handling. Models carry a material named exactly "TeamColor" (ARCHITECTURE.md §6);
/// <see cref="Apply"/> swaps it for the shared material of a side. The instanced unit renderer
/// uses <see cref="Of"/> as a per-instance colour instead.
/// </summary>
public static class TeamColors
{
    public const string MaterialName = "TeamColor";

    private static readonly Dictionary<Team, ShaderMaterial> Materials = new();
    private static Shader? _shader;

    /// <summary>Player 0 (low X) is blue, player 1 is red. The one place that decides it.</summary>
    public static Team OfPlayer(int player) => player == 0 ? Team.Blue : player == 1 ? Team.Red : Team.Neutral;

    public static Color Of(Team team) => team switch
    {
        Team.Blue => Palette.TeamBlue,
        Team.Red => Palette.TeamRed,
        _ => Palette.TeamNeutral,
    };

    /// <summary>The shared team-colour material of a side (shaders/team_color.gdshader).</summary>
    public static ShaderMaterial Material(Team team)
    {
        if (Materials.TryGetValue(team, out var mat)) return mat;
        _shader ??= GD.Load<Shader>("res://shaders/team_color.gdshader");
        mat = new ShaderMaterial { Shader = _shader, ResourceName = MaterialName };
        mat.SetShaderParameter("team_color", Of(team));
        Materials[team] = mat;
        return mat;
    }

    /// <summary>
    /// Replaces every "TeamColor" surface below <paramref name="root"/> with the material of
    /// <paramref name="team"/>. Safe to call again with another team. Returns the number of
    /// surfaces changed (0 means the model breaks the asset contract).
    /// </summary>
    public static int Apply(Node root, Team team)
    {
        var count = 0;
        var mat = Material(team);
        foreach (var mi in FindMeshes(root))
        {
            var mesh = mi.Mesh;
            if (mesh == null) continue;
            for (var s = 0; s < mesh.GetSurfaceCount(); s++)
            {
                var own = mesh.SurfaceGetMaterial(s);
                if (own != null && own.ResourceName == MaterialName)
                {
                    mi.SetSurfaceOverrideMaterial(s, mat);
                    count++;
                }
            }
        }
        return count;
    }

    public static List<MeshInstance3D> FindMeshes(Node root)
    {
        var list = new List<MeshInstance3D>();
        Collect(root, list);
        return list;

        static void Collect(Node n, List<MeshInstance3D> into)
        {
            if (n is MeshInstance3D mi) into.Add(mi);
            foreach (var c in n.GetChildren()) Collect(c, into);
        }
    }

    /// <summary>Drops the cached materials (call on shutdown so nothing leaks at exit).</summary>
    public static void Clear()
    {
        Materials.Clear();
        _shader = null;
    }
}
