namespace LaneWars.Sim;

public sealed partial class Match
{
    internal const int MaxHealTargets = 8;

    /// <summary>Result buffer of <see cref="FindMostWounded"/>.</summary>
    internal readonly Unit[] WoundedScratch = new Unit[MaxHealTargets];

    private readonly int _maxUnitRadius;

    // ---------------------------------------------------------------- damage

    /// <summary>Applies an attack to a unit: combat matrix, upgrades, events, statistics, death and ability hooks.</summary>
    internal void DamageUnit(Unit target, int baseDamage, int attackType, int sourcePlayer, Unit? sourceUnit, Building? sourceBuilding, UnitDef? sourceType, DamageFlags flags, bool melee)
    {
        if (!target.IsAlive) return;
        var combat = Data.Combat;
        int effectiveness = combat.DamagePct(attackType, target.Def.ArmorType);
        long scaled = (long)baseDamage * effectiveness / 100 * target.Mods.DamageTakenPct / 100;
        int amount = scaled < combat.MinimumDamage ? combat.MinimumDamage : (int)scaled;
        ApplyUnitDamage(target, amount, attackType, effectiveness, sourcePlayer, sourceUnit, sourceBuilding, sourceType, flags, melee);
    }

    /// <summary>Damage that ignores the combat matrix (reflection).</summary>
    internal void DamageUnitDirect(Unit target, int amount, int attackType, Unit source, DamageFlags flags)
    {
        if (!target.IsAlive) return;
        ApplyUnitDamage(target, amount, attackType, 100, source.Player, source, null, source.Def, flags, melee: false);
    }

    private void ApplyUnitDamage(Unit target, int amount, int attackType, int effectiveness, int sourcePlayer, Unit? sourceUnit, Building? sourceBuilding, UnitDef? sourceType, DamageFlags flags, bool melee)
    {
        int removed = amount < target.Hp ? amount : target.Hp;
        target.Hp -= removed;
        target.LastCombatTick = RoundTick;
        bool killed = target.Hp <= 0;
        if (killed) flags |= DamageFlags.Killed;

        var stats = _players[sourcePlayer].Stats;
        stats.DamageDealt += removed;
        if (sourceType != null) stats.DamageByUnit[sourceType.Index] += removed;

        int sourceId = sourceUnit?.Id ?? sourceBuilding?.Id ?? 0;
        Events.DamageDealt.Add(new DamageDealtEvent(sourceId, sourcePlayer, target.Id, false, target.Player, target.X, target.Y,
            amount, attackType, target.Def.ArmorType, effectiveness, flags, target.Hp));

        var hit = new HitInfo(sourceUnit, sourceBuilding, sourcePlayer, target, null, amount, attackType, melee, flags);
        if (killed) KillUnit(target, sourcePlayer, sourceId, sourceType, attackType);

        var targetAbilities = target.Def.AbilityArray;
        for (int i = 0; i < targetAbilities.Length; i++) targetAbilities[i].OnDamaged(this, target, i, hit);

        if (sourceUnit != null && sourceUnit.IsAlive && (flags & (DamageFlags.Reflected | DamageFlags.Ability)) == 0)
        {
            var sourceAbilities = sourceUnit.Def.AbilityArray;
            for (int i = 0; i < sourceAbilities.Length; i++) sourceAbilities[i].OnHitDealt(this, sourceUnit, i, hit);
        }
    }

    internal void DamageBuilding(Building target, int baseDamage, int attackType, int sourcePlayer, Unit? sourceUnit, Building? sourceBuilding, UnitDef? sourceType, DamageFlags flags, bool melee)
    {
        if (!target.IsAlive) return;
        var combat = Data.Combat;
        int effectiveness = combat.DamagePct(attackType, target.Def.ArmorType);
        long scaled = (long)baseDamage * effectiveness / 100 * target.DamageTakenPct / 100;
        int amount = scaled < combat.MinimumDamage ? combat.MinimumDamage : (int)scaled;
        ApplyBuildingDamage(target, amount, attackType, effectiveness, sourcePlayer, sourceUnit, sourceBuilding, sourceType, flags, melee);
    }

    private void ApplyBuildingDamage(Building target, int amount, int attackType, int effectiveness, int sourcePlayer, Unit? sourceUnit, Building? sourceBuilding, UnitDef? sourceType, DamageFlags flags, bool melee)
    {
        int removed = amount < target.Hp ? amount : target.Hp;
        target.Hp -= removed;
        bool destroyed = target.Hp <= 0;
        if (destroyed) flags |= DamageFlags.Killed;

        var stats = _players[sourcePlayer].Stats;
        stats.DamageDealt += removed;
        if (sourceType != null)
        {
            stats.DamageByUnit[sourceType.Index] += removed;
            stats.BuildingDamageByUnit[sourceType.Index] += removed;
        }
        if (target.Def.Category == BuildingCategory.Castle) stats.DamageToCastle += removed;

        int sourceId = sourceUnit?.Id ?? sourceBuilding?.Id ?? 0;
        Events.DamageDealt.Add(new DamageDealtEvent(sourceId, sourcePlayer, target.Id, true, target.Player, target.X, target.Y,
            amount, attackType, target.Def.ArmorType, effectiveness, flags, target.Hp));

        if (destroyed) DestroyBuilding(target, sourcePlayer, sourceId);

        if (sourceUnit != null && sourceUnit.IsAlive && (flags & (DamageFlags.Reflected | DamageFlags.Ability)) == 0)
        {
            var hit = new HitInfo(sourceUnit, sourceBuilding, sourcePlayer, null, target, amount, attackType, melee, flags);
            var sourceAbilities = sourceUnit.Def.AbilityArray;
            for (int i = 0; i < sourceAbilities.Length; i++) sourceAbilities[i].OnHitDealt(this, sourceUnit, i, hit);
        }
    }

    internal void DebugDamageUnit(Unit u, int amount)
        => ApplyUnitDamage(u, amount, 0, 100, 1 - u.Player, null, null, null, DamageFlags.None, melee: false);

    internal void DebugDamageBuilding(Building b, int amount)
        => ApplyBuildingDamage(b, amount, 0, 100, 1 - b.Player, null, null, null, DamageFlags.None, melee: false);

    /// <summary>Damages every enemy unit of <paramref name="sourcePlayer"/> whose body touches the circle.</summary>
    internal void DamageArea(int x, int y, int radius, int baseDamage, int attackType, int sourcePlayer, Unit? sourceUnit, Building? sourceBuilding, UnitDef? sourceType, DamageFlags flags, Unit? except)
    {
        if (baseDamage <= 0) return;
        int reach = radius + _maxUnitRadius + Data.Map.CellSizeMm;
        int cx0 = _grid.CellX(x - reach), cx1 = _grid.CellX(x + reach);
        int cy0 = _grid.CellY(y - reach), cy1 = _grid.CellY(y + reach);
        int cols = _grid.Cols;
        for (int cy = cy0; cy <= cy1; cy++)
        {
            // Read the bounds each time: the grid is not rebuilt during a tick, but nested area damage shares it.
            int rowStart = _grid.CellStart[cy * cols + cx0];
            int rowEnd = _grid.CellStart[cy * cols + cx1 + 1];
            for (int i = rowStart; i < rowEnd; i++)
            {
                var o = _grid.Items[i];
                if (o.Player == sourcePlayer || !o.IsAlive || ReferenceEquals(o, except)) continue;
                long limit = radius + o.Radius;
                if (IntMath.DistSq(o.X, o.Y, x, y) > limit * limit) continue;
                DamageUnit(o, baseDamage, attackType, sourcePlayer, sourceUnit, sourceBuilding, sourceType, flags, melee: false);
            }
        }
    }

    private void KillUnit(Unit u, int killerPlayer, int killerId, UnitDef? killerType, int attackType, bool bounty = true)
    {
        u.IsAlive = false;
        u.Hp = 0;
        u.TargetUnit = null;
        u.TargetBuilding = null;
        var owner = _players[u.Player];
        owner.Stats.UnitsLost++;
        Events.UnitDied.Add(new UnitDiedEvent(u.Id, u.Player, u.Def, u.X, u.Y, killerId, killerPlayer, attackType));

        if (killerPlayer != u.Player)
        {
            var killer = _players[killerPlayer];
            killer.Stats.UnitsKilled++;
            if (killerType != null) killer.Stats.KillsByUnit[killerType.Index]++;
            // killerType is null when a building (the castle) made the kill.
            if (bounty && (killerType != null || Data.Economy.BuildingKillsPayBounty)) PayBounty(killer, u.Def.Bounty, u.X, u.Y, u.Id, false);
        }

        var abilities = u.Def.AbilityArray;
        for (int i = 0; i < abilities.Length; i++) abilities[i].OnDeath(this, u, i);
    }

    private void DestroyBuilding(Building b, int killerPlayer, int killerId)
    {
        b.IsAlive = false;
        b.Hp = 0;
        b.TargetUnit = null;
        var owner = _players[b.Player];
        owner.Stats.BuildingsLost++;
        owner.OwnedByPlacedType[b.PlacedAs.Index]--;
        owner.SupportDirty = true;
        _zones[b.Player].Free(b);
        Events.BuildingDestroyed.Add(new BuildingDestroyedEvent(b.Id, b.Player, b.Def, b.X, b.Y, killerId, killerPlayer, b.IsComplete));

        if (b.Def.Category == BuildingCategory.Castle && _roundWinner < 0) _roundWinner = 1 - b.Player;
        if (killerPlayer != b.Player)
        {
            var killer = _players[killerPlayer];
            killer.Stats.BuildingsDestroyed++;
            PayBounty(killer, b.Def.Bounty, b.X, b.Y, b.Id, true);
        }
    }

    private void PayBounty(PlayerState player, int amount, int x, int y, int victimId, bool victimIsBuilding)
    {
        if (amount <= 0) return;
        player.Gold += amount;
        player.Stats.GoldEarned += amount;
        player.Stats.GoldFromBounties += amount;
        Events.Bounty.Add(new BountyEvent(player.Index, amount, x, y, victimId, victimIsBuilding));
    }

    // ---------------------------------------------------------------- healing

    internal void HealUnit(Unit source, Unit target, int amount)
    {
        if (!target.IsAlive) return;
        int missing = target.MaxHp - target.Hp;
        if (missing <= 0) return;
        if (amount > missing) amount = missing;
        target.Hp += amount;
        var stats = _players[source.Player].Stats;
        stats.HealingDone += amount;
        stats.HealingByUnit[source.Def.Index] += amount;
        Events.Healed.Add(new HealedEvent(source.Id, target.Id, target.Player, target.X, target.Y, amount, target.Hp));
    }

    /// <summary>
    /// Fills <see cref="WoundedScratch"/> with up to <paramref name="max"/> wounded allies of <paramref name="healer"/>
    /// inside the radius, most wounded (lowest health fraction) first. Returns how many were found.
    /// </summary>
    internal int FindMostWounded(Unit healer, int radius, int max, bool includeSelf, IReadOnlyList<string> excludedTags)
    {
        if (max > MaxHealTargets) max = MaxHealTargets;
        int found = 0;
        int reach = radius + _maxUnitRadius + Data.Map.CellSizeMm;
        int cx0 = _grid.CellX(healer.X - reach), cx1 = _grid.CellX(healer.X + reach);
        int cy0 = _grid.CellY(healer.Y - reach), cy1 = _grid.CellY(healer.Y + reach);
        int cols = _grid.Cols;
        var starts = _grid.CellStart;
        var items = _grid.Items;
        for (int cy = cy0; cy <= cy1; cy++)
        {
            int rowStart = starts[cy * cols + cx0];
            int rowEnd = starts[cy * cols + cx1 + 1];
            for (int i = rowStart; i < rowEnd; i++)
            {
                var o = items[i];
                if (o.Player != healer.Player || !o.IsAlive || o.Hp >= o.MaxHp) continue;
                if (!includeSelf && ReferenceEquals(o, healer)) continue;
                long limit = radius + o.Radius;
                if (IntMath.DistSq(o.X, o.Y, healer.X, healer.Y) > limit * limit) continue;
                if (excludedTags.Count > 0 && HasAnyTag(o.Def, excludedTags)) continue;

                // Insert into the sorted result, dropping the least wounded when full.
                int pos = found;
                while (pos > 0 && IsMoreWounded(o, WoundedScratch[pos - 1])) pos--;
                if (pos >= max) continue;
                int last = found < max ? found : max - 1;
                for (int k = last; k > pos; k--) WoundedScratch[k] = WoundedScratch[k - 1];
                WoundedScratch[pos] = o;
                if (found < max) found++;
            }
        }
        return found;
    }

    private static bool IsMoreWounded(Unit a, Unit b)
    {
        long left = (long)a.Hp * b.MaxHp;
        long right = (long)b.Hp * a.MaxHp;
        if (left != right) return left < right;
        return a.Id < b.Id;
    }

    private static bool HasAnyTag(UnitDef def, IReadOnlyList<string> tags)
    {
        for (int i = 0; i < tags.Count; i++) if (def.HasTag(tags[i])) return true;
        return false;
    }

    // ---------------------------------------------------------------- projectiles

    private void FireProjectile(int player, AttackDef attack, int damage, DamageFlags flags, int x, int y, Unit? sourceUnit, Building? sourceBuilding, Unit? targetUnit, Building? targetBuilding)
    {
        var def = attack.Projectile!;
        int targetX = targetUnit?.X ?? targetBuilding!.X;
        int targetY = targetUnit?.Y ?? targetBuilding!.Y;
        var p = new Projectile
        {
            Id = NextId(),
            Player = player,
            Def = def,
            X = x,
            Y = y,
            PrevX = x,
            PrevY = y,
            StartX = x,
            StartY = y,
            TargetX = targetX,
            TargetY = targetY,
            IsAlive = true,
            SourceId = sourceUnit?.Id ?? sourceBuilding?.Id ?? 0,
            TargetUnit = targetUnit,
            TargetBuilding = targetBuilding,
            Attack = attack,
            SourceUnitDef = sourceUnit?.Def,
            Damage = damage,
            Flags = flags,
        };
        Projectiles.Add(p);
        int distance = IntMath.Length(targetX - x, targetY - y);
        int flight = (distance + def.Speed - 1) / def.Speed;
        if (flight < 1) flight = 1;
        p.FiredTick = RoundTick;
        p.FlightTicks = flight;
        int targetId = targetUnit?.Id ?? targetBuilding!.Id;
        Events.ProjectileFired.Add(new ProjectileFiredEvent(p.Id, def, p.SourceId, sourceBuilding != null, player, x, y,
            targetId, targetBuilding != null, targetX, targetY, flight));
    }

    private void UpdateProjectiles()
    {
        int count = Projectiles.Count;
        for (int i = 0; i < count; i++)
        {
            var p = Projectiles[i];
            // A projectile stays at its muzzle for the rest of the tick it was fired in, so it is seen before it hits.
            if (!p.IsAlive || p.FiredTick == RoundTick) continue;
            p.PrevX = p.X;
            p.PrevY = p.Y;

            if (p.Def.Homing && p.TargetUnit is { IsAlive: true } moving)
            {
                p.TargetX = moving.X;
                p.TargetY = moving.Y;
            }

            int dx = p.TargetX - p.X;
            int dy = p.TargetY - p.Y;
            long dSq = (long)dx * dx + (long)dy * dy;
            int speed = p.Def.Speed;
            if (dSq <= (long)speed * speed)
            {
                p.X = p.TargetX;
                p.Y = p.TargetY;
                Impact(p);
                continue;
            }
            int d = IntMath.Sqrt(dSq);
            p.X += (int)((long)dx * speed / d);
            p.Y += (int)((long)dy * speed / d);
        }
    }

    private void Impact(Projectile p)
    {
        p.IsAlive = false;
        var attack = p.Attack;
        // The shooter may be dead by now; its unit object is only used while it still lives.
        Unit? sourceUnit = null;
        Building? sourceBuilding = null;
        if (p.SourceUnitDef != null)
        {
            if (Units.TryGet(p.SourceId, out var shooter) && shooter.IsAlive) sourceUnit = shooter;
        }
        else if (Buildings.TryGet(p.SourceId, out var tower) && tower.IsAlive)
        {
            sourceBuilding = tower;
        }

        var targetUnit = p.TargetUnit is { IsAlive: true } ? p.TargetUnit : null;
        var targetBuilding = p.TargetBuilding is { IsAlive: true } ? p.TargetBuilding : null;
        // A shot at the ground only hits its intended unit if that unit is still under it.
        if (targetUnit != null && !p.Def.Homing)
        {
            long limit = attack.SplashRadiusMm + targetUnit.Radius;
            if (IntMath.DistSq(targetUnit.X, targetUnit.Y, p.X, p.Y) > limit * limit) targetUnit = null;
        }

        int hitId = targetUnit?.Id ?? targetBuilding?.Id ?? 0;
        Events.ProjectileHit.Add(new ProjectileHitEvent(p.Id, p.Def, p.Player, p.X, p.Y, hitId, targetBuilding != null, attack.SplashRadiusMm));

        if (targetUnit != null)
            DamageUnit(targetUnit, p.Damage, attack.AttackType, p.Player, sourceUnit, sourceBuilding, p.SourceUnitDef, p.Flags, melee: false);
        else if (targetBuilding != null)
            DamageBuilding(targetBuilding, p.Damage, attack.AttackType, p.Player, sourceUnit, sourceBuilding, p.SourceUnitDef, p.Flags, melee: false);

        if (attack.HasSplash)
        {
            DamageArea(p.X, p.Y, attack.SplashRadiusMm, IntMath.Pct(p.Damage, attack.SplashPct), attack.AttackType,
                p.Player, sourceUnit, sourceBuilding, p.SourceUnitDef, p.Flags | DamageFlags.Splash, except: targetUnit);
        }
    }
}
