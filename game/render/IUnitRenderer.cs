using Godot;

namespace LaneWars.Render;

/// <summary>
/// The only way the rest of the client draws units. The match view creates one renderer, spawns
/// a visual per simulation unit, moves it every frame (with positions interpolated between
/// simulation ticks) and removes it when the unit is gone. Handles are plain ints, valid until
/// <see cref="Remove"/>; using a removed handle is ignored.
///
/// Conventions: positions are world metres with y = 0 on the ground. Yaw is in radians,
/// 0 faces +Z (towards the camera), positive turns towards +X; a unit walking towards the
/// enemy of player 0 has yaw +π/2. Use <see cref="Facing"/> to get a yaw from a direction.
///
/// Two implementations exist (see docs/CLIENT.md for the measurements):
/// <see cref="InstancedUnitRenderer"/> (default) and <see cref="NodeUnitRenderer"/>.
/// </summary>
public interface IUnitRenderer
{
    string RendererName { get; }

    /// <summary>Number of live unit visuals.</summary>
    int Count { get; }

    /// <summary>Creates a unit visual playing "idle". Unknown unit ids get the stand-in model.</summary>
    int Spawn(string unitId, Team team, Vector3 position, float yaw);

    void SetTransform(int handle, Vector3 position, float yaw);

    /// <summary>
    /// Plays an animation (see <see cref="UnitAnim"/>). Looping clips loop, others hold their
    /// last frame. <paramref name="speed"/> scales playback (2 = twice as fast), e.g. to fit an
    /// attack clip to the unit's attack interval. Calling it again with the animation that is
    /// already playing only updates the speed, unless <paramref name="restart"/> is true.
    /// </summary>
    void Play(int handle, string animation, float speed = 1f, bool restart = false);

    void SetTeam(int handle, Team team);

    /// <summary>Short white flash (hit feedback). Strength 0..1.</summary>
    void Flash(int handle, float strength = 1f);

    /// <summary>1 = solid, 0 = invisible (used to fade corpses out).</summary>
    void SetOpacity(int handle, float opacity);

    void Remove(int handle);

    /// <summary>Removes all unit visuals.</summary>
    void Clear();

    /// <summary>Length in seconds of an animation of a unit type at speed 1 (0 if it has none).</summary>
    float AnimationLength(string unitId, string animation);

    /// <summary>Approximate height of a unit type in metres (for health bars and effects above the head).</summary>
    float UnitHeight(string unitId);
}

public static class Facing
{
    /// <summary>Yaw for a unit that should look along a world direction (y is ignored).</summary>
    public static float Yaw(Vector3 direction) => Mathf.Atan2(direction.X, direction.Z);

    /// <summary>Yaw of a unit of the given player marching towards the enemy castle.</summary>
    public static float March(int player) => player == 0 ? Mathf.Pi / 2f : -Mathf.Pi / 2f;
}
