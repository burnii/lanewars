using Godot;
using LaneWars.Render;

namespace LaneWars.Fx;

/// <summary>
/// One call per simulation event: looks the event up in the <see cref="EventTable"/> and plays
/// the effect and the sounds it names. The match view (simulation integration) calls
/// <see cref="Raise"/> for every event of a tick; it never spawns effects or sounds directly.
///
/// A sound in the table is either an id of the audio manifest or a reference that the manifest
/// resolves for the things involved in the event:
///   "@unit:&lt;role&gt;"      the unit in qualifier 1: its attack, death or spawn sound
///   "@building:&lt;role&gt;"  the building in qualifier 1: place, complete, mature, destroyed, hit, alarm
///   "@ability"          the ability in qualifier 1 of the unit given as attacker
///   "@impact"           the attacker's kind of impact on the target's material
/// </summary>
public sealed class EventPresenter
{
    private readonly EventTable _table;
    private readonly EffectSpawner _effects;
    private readonly AudioPool _audio;

    private const string UnitReference = "@unit:";
    private const string BuildingReference = "@building:";
    private const string AbilityReference = "@ability";
    private const string ImpactReference = "@impact";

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
    /// <param name="attacker">Unit id of whoever caused the event (impact and ability sounds).</param>
    /// <param name="target">Unit or building id of whoever it happened to (impact sounds: its material).</param>
    /// <param name="source">A name for the individual emitter, e.g. "castle0" or a unit handle, for
    /// sounds that are rate-limited per emitter (config/audio.json "rate_limits").</param>
    public void Raise(string eventName, Vector3 position, string qualifier1 = "", string qualifier2 = "", float yaw = 0f,
        string attacker = "", string target = "", string source = "", float hitDelaySeconds = -1f, float scale = 1f)
    {
        if (!Enabled) return;
        var p = _table.Resolve(eventName, qualifier1, qualifier2);
        if (p == null) return;
        if (p.Vfx.Length > 0) _effects.Spawn(p.Vfx, position + new Vector3(0, p.Height, 0), yaw, p.VfxScale * scale);
        foreach (var entry in p.Sfx)
        {
            var sfx = entry;
            var delay = -1f;
            if (sfx.StartsWith('@'))
            {
                if (sfx.StartsWith(UnitReference))
                {
                    var role = sfx.Substring(UnitReference.Length);
                    sfx = _audio.UnitSound(qualifier1, role);
                    // A sound that carries its own impact starts on the hit frame, not at the wind-up.
                    if (role == UnitAnim.Attack && sfx.Length > 0 && _audio.Settings.StartsAtHit(sfx)
                        && ModelLibrary.MetaOf(ModelKind.Unit, qualifier1)?.Animation(UnitAnim.Attack) is { HitSeconds: > 0f } attack)
                        delay = hitDelaySeconds >= 0f ? hitDelaySeconds : attack.HitSeconds;
                }
                else if (sfx.StartsWith(BuildingReference)) sfx = _audio.BuildingSound(qualifier1, sfx.Substring(BuildingReference.Length));
                else if (sfx == AbilityReference)
                {
                    // The ability's own name first ("thorns"), then its kind ("reflect").
                    sfx = qualifier2.Length > 0 ? _audio.AbilitySound(attacker, qualifier2) : "";
                    if (sfx.Length == 0) sfx = _audio.AbilitySound(attacker, qualifier1);
                }
                else if (sfx.StartsWith(AbilityReference + ":")) sfx = _audio.AbilitySound(attacker, sfx.Substring(AbilityReference.Length + 1));
                else if (sfx == ImpactReference) sfx = _audio.ImpactSound(attacker, target);
                else sfx = "";
                if (sfx.Length == 0) sfx = p.SfxFallback;
            }
            if (sfx.Length > 0) _audio.Play(sfx, position, p.SfxVolumeDb, 1f, delay, source);
        }
    }
}
