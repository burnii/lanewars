using Godot;

namespace LaneWars.Fx;

/// <summary>
/// One call per simulation event: looks the event up in the <see cref="EventTable"/> and plays
/// the effect and the sound it names. The match view (simulation integration) calls
/// <see cref="Raise"/> for every event of a tick; it never spawns effects or sounds directly.
/// </summary>
public sealed class EventPresenter
{
    private readonly EventTable _table;
    private readonly EffectSpawner _effects;
    private readonly AudioPool _audio;

    private const string UnitReference = "@unit:";

    /// <summary>False mutes all event presentation (fast-forward, hidden window).</summary>
    public bool Enabled = true;

    public EventPresenter(EventTable table, EffectSpawner effects, AudioPool audio)
    {
        _table = table;
        _effects = effects;
        _audio = audio;
    }

    /// <summary>
    /// Presents an event at a world position. Qualifiers narrow the lookup (see the
    /// "_qualifiers" notes in fx/event_table.json), e.g. Raise("damage_dealt", pos, "pierce", "light").
    /// </summary>
    public void Raise(string eventName, Vector3 position, string qualifier1 = "", string qualifier2 = "", float yaw = 0f)
    {
        if (!Enabled) return;
        var p = _table.Resolve(eventName, qualifier1, qualifier2);
        if (p == null) return;
        if (p.Vfx.Length > 0) _effects.Spawn(p.Vfx, position + new Vector3(0, p.Height, 0), yaw, p.VfxScale);
        var sfx = p.Sfx;
        if (sfx.StartsWith(UnitReference))
        {
            // "@unit:attack": the sound the audio manifest lists for this unit (qualifier 1) and role.
            sfx = _audio.UnitSound(qualifier1, sfx.Substring(UnitReference.Length));
            if (sfx.Length == 0) sfx = p.SfxFallback;
        }
        if (sfx.Length > 0) _audio.Play(sfx, position, p.SfxVolumeDb);
    }
}
