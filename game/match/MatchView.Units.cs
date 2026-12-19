using System.Collections.Generic;
using Godot;
using LaneWars.Render;
using LaneWars.Sim;

namespace LaneWars.Game;

public sealed partial class MatchView
{
    /// <summary>What the client knows about one unit type: clips, timings and attach points from the model's sidecar.</summary>
    private sealed class UnitKind
    {
        public string Id = "";
        public bool HasCharge, HasCast;
        public float WalkNatural = 1.25f;   // metres per second the walk clip covers at speed 1
        public float ChargeNatural = 3f;
        public float AttackLength = 1f, AttackHit = 0.4f;
        public float CastLength = 1f;
        public float DeathLength = 1.2f;
        public float Overhead = 2f;
        public Vector3 Origin = new(0f, 1.2f, 0.5f);
        public float BarWidth = 1f;
        public string Armor = "";
    }

    private sealed class UnitView
    {
        public int Id, Handle, Player;
        public Unit Sim = null!;
        public UnitKind Kind = null!;
        public Vector3 Pos;
        public float Yaw;
        public string Clip = UnitAnim.Idle;
        public bool Walking;
        public float Busy;        // game seconds an attack or cast clip still runs
        public float Speed;       // smoothed, metres per second
        public float DrainHp;     // the pale part of the health bar chases the real value
        public float DeathAge;
        public bool WasCharging;
        public int AttackTick = -1;   // tick of the last attack start, for the timing check
        public int AttackWindup;
    }

    /// <summary>
    /// Self-check of "attacks line up with impacts": melee hits and projectile launches counted
    /// against the tick the attack clip's hit frame was fitted to, and how often a clip could not
    /// be fitted because the speed-up or slow-down needed was outside what looks sane.
    /// </summary>
    public int TimingChecked { get; private set; }
    public int TimingOff { get; private set; }
    public int TimingClamped { get; private set; }

    public string TimingReport()
        => $"{TimingChecked} hits and launches compared with the attack clip's hit moment: {TimingOff} on another tick, {TimingClamped} attack clips outside the fitting range";

    private void CheckTiming(int sourceId, int tick)
    {
        if (!_unitViews.TryGetValue(sourceId, out var v) || v.AttackTick < 0) return;
        TimingChecked++;
        if (tick - v.AttackTick != v.AttackWindup) TimingOff++;
        v.AttackTick = -1;
    }

    private readonly Dictionary<int, UnitView> _unitViews = new();
    private readonly List<UnitView> _dying = new();
    private readonly Dictionary<string, UnitKind> _kinds = new();
    private readonly Stack<UnitView> _viewPool = new();

    private const float HitFlash = 0.3f;       // strong enough to read, weak enough not to bloom
    private const float TurnRate = 11f;        // radians per game second
    private const float DeathLinger = 1.6f;    // seconds a body lies before it sinks
    private const float DeathSink = 1.1f;

    private UnitKind KindOf(UnitDef def)
    {
        if (_kinds.TryGetValue(def.Id, out var kind)) return kind;
        kind = new UnitKind { Id = def.Id, Armor = def.ArmorTypeId };
        var arch = UnitArchetypes.Get(def.Id, this);
        if (arch.IsStandIn) WarnOnce($"no model for unit '{def.Id}' in assets/models/units - showing the stand-in");
        kind.HasCharge = arch.HasClip("charge");
        kind.HasCast = arch.HasClip(UnitAnim.Cast);
        kind.Overhead = arch.Height > 0.1f ? arch.Height : 2f;
        kind.AttackLength = ClipLength(arch, UnitAnim.Attack, 1f);
        kind.CastLength = ClipLength(arch, UnitAnim.Cast, 1f);
        kind.DeathLength = ClipLength(arch, UnitAnim.Death, 1.2f);
        kind.AttackHit = kind.AttackLength * 0.4f;
        var walkLength = ClipLength(arch, UnitAnim.Walk, 0.8f);
        // Without a stride in the sidecar assume the clip suits the unit's nominal speed.
        kind.WalkNatural = def.MoveSpeed * SimTime.TicksPerSecond * 0.001f;
        kind.ChargeNatural = kind.WalkNatural * 1.3f;
        var meta = arch.Meta;
        if (meta != null)
        {
            if (meta.Animation(UnitAnim.Attack) is { HitSeconds: > 0f } attack) kind.AttackHit = attack.HitSeconds;
            if (meta.Animation(UnitAnim.Walk) is { StrideMetres: > 0f } walk) kind.WalkNatural = walk.StrideMetres / walkLength;
            if (meta.Animation("charge") is { StrideMetres: > 0f } charge) kind.ChargeNatural = charge.StrideMetres / ClipLength(arch, "charge", 0.8f);
            kind.Origin = meta.Point(ModelMeta.PointProjectileOrigin, new Vector3(0f, kind.Overhead * 0.6f, 0.4f));
        }
        kind.BarWidth = Mathf.Clamp(def.RadiusMm * 0.001f * 2.2f, 0.9f, 3.2f);
        _kinds[def.Id] = kind;
        return kind;
    }

    private static float ClipLength(UnitArchetype arch, string clip, float fallback)
        => arch.HasClip(clip) && arch.Clips[arch.ClipIndex(clip)].Length > 0.01f ? arch.Clips[arch.ClipIndex(clip)].Length : fallback;

    /// <summary>Bakes the unit types of both races now instead of at their first spawn (a bake takes 10-100 ms).</summary>
    public void Prewarm(Match match)
    {
        foreach (var player in match.Players)
            foreach (var def in player.Race.Units) KindOf(def);
    }

    private void ClearUnits()
    {
        Units.Clear();
        foreach (var v in _unitViews.Values) _viewPool.Push(v);
        foreach (var v in _dying) _viewPool.Push(v);
        _unitViews.Clear();
        _dying.Clear();
    }

    private static float YawOf(int fx, int fy) => Mathf.Atan2(fx, fy);

    private UnitView AddUnit(Unit u)
    {
        var kind = KindOf(u.Def);
        var v = _viewPool.Count > 0 ? _viewPool.Pop() : new UnitView();
        v.Id = u.Id; v.Player = u.Player; v.Sim = u; v.Kind = kind;
        v.Pos = W(u.X, u.Y);
        v.Yaw = YawOf(u.FacingX, u.FacingY);
        v.Clip = UnitAnim.Idle; v.Walking = false; v.Busy = 0f; v.Speed = 0f; v.DrainHp = u.Hp; v.DeathAge = 0f; v.WasCharging = false; v.AttackTick = -1;
        v.Handle = Units.Spawn(u.Def.Id, TeamColors.OfPlayer(u.Player), v.Pos, v.Yaw);
        _unitViews[u.Id] = v;
        _defById[u.Id] = u.Def.Id;
        return v;
    }

    private void OnUnitSpawned(Match match, in UnitSpawnedEvent e)
    {
        if (_unitViews.ContainsKey(e.UnitId) || !match.Units.TryGet(e.UnitId, out var unit)) return;
        AddUnit(unit);
        if (!Quiet) _presenter.Raise("unit_spawned", W(e.X, e.Y), e.Type.Id);
    }

    private void OnAttackStarted(in AttackStartedEvent e)
    {
        var windup = e.WindupTicks * (float)MatchRunner.TickSeconds;
        if (e.AttackerIsBuilding)
        {
            if (!Quiet) _presenter.Raise("building_attack", W(e.X, e.Y) + new Vector3(0f, 4f, 0f), _defById.GetValueOrDefault(e.AttackerId, ""));
            return;
        }
        if (!_unitViews.TryGetValue(e.AttackerId, out var v)) return;
        var k = v.Kind;
        // Fit the clip so that its hit frame falls on the tick the simulation deals the damage
        // (or lets the projectile go).
        var wanted = windup > 0.01f ? k.AttackHit / windup : 1.5f;
        var speed = Mathf.Clamp(wanted, 0.35f, 3.5f);
        if (!Mathf.IsEqualApprox(speed, wanted)) TimingClamped++;
        v.AttackTick = _match!.Tick;
        v.AttackWindup = e.WindupTicks;
        Units.Play(v.Handle, UnitAnim.Attack, speed, restart: true);
        v.Clip = UnitAnim.Attack;
        v.Busy = k.AttackLength / speed;
        if (e.TargetX != e.X || e.TargetY != e.Y) v.Yaw = Mathf.LerpAngle(v.Yaw, YawOf(e.TargetX - e.X, e.TargetY - e.Y), 0.6f);
        if (!Quiet) _presenter.Raise("attack_started", v.Pos, k.Id, hitDelaySeconds: windup);
    }

    private void OnAbility(in AbilityTriggeredEvent e)
    {
        var pos = W(e.X, e.Y);
        if (_unitViews.TryGetValue(e.UnitId, out var v) && e.Ability is HealAbility heal && v.Kind.HasCast)
        {
            var seconds = Mathf.Max(heal.CastTicks * (float)MatchRunner.TickSeconds, 0.3f);
            var speed = Mathf.Clamp(v.Kind.CastLength / seconds, 0.5f, 2.5f);
            Units.Play(v.Handle, UnitAnim.Cast, speed, restart: true);
            v.Clip = UnitAnim.Cast;
            v.Busy = v.Kind.CastLength / speed;
        }
        if (!Quiet) _presenter.Raise("ability_triggered", pos, e.Ability.Type, e.Ability.Id, attacker: e.UnitType.Id, source: e.UnitId.ToString());
    }

    private void OnDamage(Match match, in DamageDealtEvent e)
    {
        var pos = W(e.X, e.Y);
        var targetDef = _defById.GetValueOrDefault(e.TargetId, "");
        var sourceDef = _defById.GetValueOrDefault(e.SourceId, "");
        var height = 1.1f;
        if (e.TargetIsBuilding)
        {
            if (_buildings.TryGetValue(e.TargetId, out var slot))
            {
                height = Mathf.Min(slot.View.OverheadLocal.Y * 0.5f, 2.5f);
                if (slot.IsCastle && !Quiet)
                    _presenter.Raise("castle_damaged", pos, slot.DefId, source: $"castle{slot.Player}");
            }
        }
        else if (_unitViews.TryGetValue(e.TargetId, out var v))
        {
            Units.Flash(v.Handle, HitFlash);
            height = v.Kind.Overhead * 0.55f;
            pos = v.Pos;
        }
        if ((e.Flags & (DamageFlags.Splash | DamageFlags.Reflected | DamageFlags.Ability)) == 0 && !IsRanged(match, e.SourceId))
            CheckTiming(e.SourceId, match.Tick);
        if (Quiet) return;

        var kind = e.EffectivenessPct >= 150 ? NumberKind.DamageStrong : e.EffectivenessPct <= 75 ? NumberKind.DamageWeak : NumberKind.Damage;
        // An area hit shows one number for everything it struck, not one per victim.
        // (Likewise what a thorny unit returns to everyone hitting it.)
        if ((e.Flags & (DamageFlags.Splash | DamageFlags.Reflected)) != 0)
            Numbers.Add(-e.SourceId - 1, pos + new Vector3(0f, height * 1.9f + 0.6f, 0f), e.Amount, kind, _rig.Distance, follow: false);
        else Numbers.Add(e.TargetId, pos + new Vector3(0f, height * 1.9f, 0f), e.Amount, kind, _rig.Distance);

        // A projectile's impact is presented by its hit event; splash victims get the number only.
        var byProjectile = (e.Flags & (DamageFlags.Reflected | DamageFlags.Ability)) == 0 && IsRanged(match, e.SourceId);
        if (byProjectile || (e.Flags & DamageFlags.Splash) != 0) return;
        _presenter.Raise("damage_dealt", pos + new Vector3(0f, height, 0f), AttackTypeId(e.AttackType), ArmorTypeId(e.ArmorType),
            attacker: sourceDef, target: targetDef);
    }

    private bool IsRanged(Match match, int sourceId)
    {
        if (!_defById.TryGetValue(sourceId, out var id)) return false;
        var attack = _data.FindUnit(id)?.Attack ?? _data.FindBuilding(id)?.Attack;
        return attack is { IsMelee: false };
    }

    private void OnHealed(in HealedEvent e)
    {
        if (Quiet) return;
        var pos = W(e.X, e.Y);
        var height = 2f;
        if (_unitViews.TryGetValue(e.TargetId, out var v))
        {
            pos = v.Pos;
            height = v.Kind.Overhead;
        }
        Numbers.Add(e.TargetId, pos + new Vector3(0f, height + 0.2f, 0f), e.Amount, NumberKind.Heal, _rig.Distance);
        // Healing oneself is an ability of its own (regeneration); a healer's cast was announced by its ability event.
        if (e.SourceId == e.TargetId && v != null)
            _presenter.Raise("regenerated", pos, v.Kind.Id, attacker: v.Kind.Id, source: e.TargetId.ToString());
    }

    private void OnUnitDied(in UnitDiedEvent e)
    {
        if (!_unitViews.Remove(e.UnitId, out var v)) return;
        v.Pos = W(e.X, e.Y);
        v.DeathAge = 0f;
        Units.SetTransform(v.Handle, v.Pos, v.Yaw);
        Units.Play(v.Handle, UnitAnim.Death, 1f, restart: true);
        _dying.Add(v);
        if (!Quiet) _presenter.Raise("unit_died", v.Pos, e.Type.Id);
    }

    // Fractions of a unit's own speed at which the walk clip starts and stops.
    private const float WalkStarts = 0.2f;
    private const float WalkStops = 0.08f;

    private void SyncUnits(Match match, float alpha, float gameDt, float realDt)
    {
        UnitCount[0] = UnitCount[1] = 0;
        var smoothing = 1f - Mathf.Exp(-9f * gameDt);
        var maxTurn = TurnRate * gameDt;
        foreach (var u in match.Units)
        {
            UnitCount[u.Player & 1]++;
            if (!_unitViews.TryGetValue(u.Id, out var v)) v = AddUnit(u); // spawned outside the events (debug helpers)
            var k = v.Kind;

            v.Pos = new Vector3(Mathf.Lerp(u.PrevX, u.X, alpha) * 0.001f, 0f, Mathf.Lerp(u.PrevY, u.Y, alpha) * 0.001f);
            var goal = YawOf(u.FacingX, u.FacingY);
            v.Yaw += Mathf.Clamp(Mathf.AngleDifference(v.Yaw, goal), -maxTurn, maxTurn);
            Units.SetTransform(v.Handle, v.Pos, v.Yaw);

            if (v.Busy > 0f) v.Busy -= gameDt;
            var clip = UnitAnim.Idle;
            var speed = 1f;
            var moving = u.Action == UnitAction.Moving;
            var nominal = u.Def.MoveSpeed * SimTime.TicksPerSecond * 0.001f;
            if (moving)
            {
                v.Busy = 0f;
                float dx = u.X - u.PrevX, dy = u.Y - u.PrevY;
                var metresPerSecond = Mathf.Sqrt(dx * dx + dy * dy) * SimTime.TicksPerSecond * 0.001f;
                v.Speed = Mathf.Lerp(v.Speed, metresPerSecond, smoothing);
                if (u.IsCharging && !v.WasCharging && !Quiet)
                    _presenter.Raise("ability_started", v.Pos, "charge", attacker: k.Id, source: u.Id.ToString());
            }
            else v.Speed = Mathf.Lerp(v.Speed, 0f, smoothing);

            // Walk or stand, with a gap between the two limits: a unit that is held up in a crowd, or
            // that the simulation switches between moving and waiting from tick to tick, neither
            // runs on the spot nor flickers between the two clips.
            if (v.Walking ? v.Speed < nominal * WalkStops : v.Speed > nominal * WalkStarts) v.Walking = !v.Walking;
            if (!moving && v.Busy > 0f) clip = v.Clip; // the attack or cast clip plays out
            else if (v.Walking)
            {
                var charging = moving && u.IsCharging && k.HasCharge;
                clip = charging ? "charge" : UnitAnim.Walk;
                speed = Mathf.Clamp(v.Speed / (charging ? k.ChargeNatural : k.WalkNatural), 0.3f, 2.6f);
            }
            v.WasCharging = u.IsCharging;
            if (clip != v.Clip || clip == UnitAnim.Walk || clip == "charge")
            {
                Units.Play(v.Handle, clip, speed);
                v.Clip = clip;
            }

            if (u.Hp < u.MaxHp)
            {
                if (v.DrainHp < u.Hp) v.DrainHp = u.Hp;
                v.DrainHp = Mathf.MoveToward(v.DrainHp, u.Hp, u.MaxHp * 0.9f * realDt);
                var fraction = (float)u.Hp / u.MaxHp;
                Bars.Add(v.Pos + new Vector3(0f, k.Overhead + 0.32f, 0f), k.BarWidth, 0.17f, fraction,
                    BarColor(u.Player), (v.DrainHp - u.Hp) / u.MaxHp);
            }
        }

        for (var i = _dying.Count - 1; i >= 0; i--)
        {
            var v = _dying[i];
            v.DeathAge += gameDt;
            var lie = v.Kind.DeathLength + DeathLinger;
            if (v.DeathAge > lie)
            {
                var t = (v.DeathAge - lie) / DeathSink;
                if (t >= 1f)
                {
                    Units.Remove(v.Handle);
                    _dying.RemoveAt(i);
                    _viewPool.Push(v);
                    continue;
                }
                Units.SetTransform(v.Handle, v.Pos + new Vector3(0f, -0.7f * t * t, 0f), v.Yaw);
                Units.SetOpacity(v.Handle, 1f - t);
            }
        }
    }

    private static readonly Color[] BarColors = new Color[2];
    private static bool _barColorsSet;

    private static Color BarColor(int player)
    {
        if (!_barColorsSet)
        {
            _barColorsSet = true;
            for (var p = 0; p < 2; p++) BarColors[p] = TeamColors.Of(TeamColors.OfPlayer(p)).Lightened(0.18f).SrgbToLinear();
        }
        return BarColors[player & 1];
    }

    /// <summary>Where a unit is drawn right now (for the camera and the screenshot tour); false if it is gone.</summary>
    public bool TryGetUnitPosition(int unitId, out Vector3 position)
    {
        position = default;
        if (!_unitViews.TryGetValue(unitId, out var v)) return false;
        position = v.Pos;
        return true;
    }
}
