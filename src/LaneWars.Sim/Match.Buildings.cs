namespace LaneWars.Sim;

public sealed partial class Match
{
    // ---------------------------------------------------------------- economy

    private void PayGold()
    {
        if (RoundTick % Data.Economy.GoldTickInterval != 0) return;
        for (int p = 0; p < 2; p++)
        {
            var player = _players[p];
            player.Gold += player.Income;
            player.Stats.GoldEarned += player.Income;
            Events.GoldTick.Add(new GoldTickEvent(p, player.Income, player.Gold));
        }
    }

    /// <summary>
    /// Recomputes everything that depends on which buildings a player has: income, storage cap, supply links
    /// and spawn-speed auras. Runs only when a building was completed, upgraded or lost.
    /// </summary>
    private void RefreshSupport(PlayerState player)
    {
        player.SupportDirty = false;
        int p = player.Index;
        int income = Data.Economy.BaseIncome;
        int cap = player.Race.SpecialResourceCap;

        // Supply links, from the start of each chain outward. A building is linked when a working building of the
        // required type is in range; repeating the pass lets the result travel down the chain (Farm → Mill → Bakery).
        for (int i = 0; i < Buildings.Count; i++)
        {
            var b = Buildings[i];
            if (b.Player != p || !b.IsAlive) continue;
            b.NewLinked = b.Def.Link == null;
            b.NewSupplierId = 0;
        }
        bool changed = true;
        while (changed)
        {
            changed = false;
            for (int i = 0; i < Buildings.Count; i++)
            {
                var b = Buildings[i];
                if (b.Player != p || !b.IsAlive || !b.IsComplete || b.NewLinked) continue;
                var supplier = FindSupplier(b);
                if (supplier == null) continue;
                b.NewLinked = true;
                b.NewSupplierId = supplier.Id;
                changed = true;
            }
        }

        for (int i = 0; i < Buildings.Count; i++)
        {
            var b = Buildings[i];
            if (b.Player != p || !b.IsAlive) continue;

            bool linked = b.NewLinked;
            int aura = 100;
            if (b.IsComplete)
            {
                income += b.Def.Income;
                if (b.Def.Produces != null) cap += b.Def.Produces.StorageCap;
                aura = AuraSpeedFor(b);
            }

            bool boosted = aura > 100;
            bool statusChanged = linked != b.IsLinked || b.NewSupplierId != b.SupplierId || boosted != b.IsBoosted || aura != b.AuraSpeedPct;
            b.IsLinked = linked;
            b.SupplierId = b.NewSupplierId;
            b.IsBoosted = boosted;
            b.AuraSpeedPct = aura;
            UpdateSpawnRate(b);
            if (statusChanged) EmitStatus(b);
        }

        player.Income = income;
        player.SpecialCap = cap;
    }

    /// <summary>The nearest working building of the type this building's link needs, or null.</summary>
    private Building? FindSupplier(Building b)
    {
        var link = b.Def.Link!;
        long best = (long)link.RangeMm * link.RangeMm;
        Building? found = null;
        for (int i = 0; i < Buildings.Count; i++)
        {
            var s = Buildings[i];
            if (s.Player != b.Player || !s.IsAlive || !s.IsComplete || !s.NewLinked) continue;
            if (!ReferenceEquals(s.Def, link.Requires)) continue;
            long d = IntMath.DistSq(s.X, s.Y, b.X, b.Y);
            if (d > best || (d == best && found != null)) continue;
            best = d;
            found = s;
        }
        return found;
    }

    /// <summary>
    /// Combined spawn speed from auras, in percent. Auras of the same building type do not stack (the best one
    /// counts); auras of different types multiply.
    /// </summary>
    private int AuraSpeedFor(Building target)
    {
        if (target.Def.Category == BuildingCategory.Castle) return 100;
        int total = 100;
        BuildingDef? lastType = null;
        while (true)
        {
            // Next aura building type in definition order.
            BuildingDef? type = null;
            for (int i = 0; i < Buildings.Count; i++)
            {
                var a = Buildings[i];
                if (a.Player != target.Player || a.Def.Aura == null) continue;
                if (lastType != null && a.Def.Index <= lastType.Index) continue;
                if (type == null || a.Def.Index < type.Index) type = a.Def;
            }
            if (type == null) break;
            lastType = type;

            var aura = type.Aura!;
            if (aura.Affects == AuraTargets.Military && target.Def.Spawns == null) continue;
            long radiusSq = (long)aura.RadiusMm * aura.RadiusMm;
            for (int i = 0; i < Buildings.Count; i++)
            {
                var a = Buildings[i];
                if (a.Player != target.Player || !ReferenceEquals(a.Def, type) || ReferenceEquals(a, target)) continue;
                if (!a.IsAlive || !a.IsComplete || !a.NewLinked) continue;
                if (IntMath.DistSq(a.X, a.Y, target.X, target.Y) > radiusSq) continue;
                total = total * aura.SpawnSpeedPct / 100;
                break;
            }
        }
        return total;
    }

    private void UpdateSpawnRate(Building b)
    {
        int rate = 1000;
        var growth = _players[b.Player].Race.Growth;
        if (growth != null && b.Def.Spawns != null)
            rate = b.IsMature ? rate * growth.MatureSpeedPct / 100 : rate * 100 / growth.YoungIntervalPct;
        rate = rate * b.AuraSpeedPct / 100 * b.UpgradeSpawnSpeedPct / 100;
        b.SpawnRate = rate;
    }

    private void EmitStatus(Building b)
    {
        Events.BuildingStatusChanged.Add(new BuildingStatusChangedEvent(
            b.Id, b.Player, b.Def, b.X, b.Y, b.IsLinked, b.SupplierId, b.IsBoosted, b.IsMature, b.SpawnPauseTicks > 0, b.SpawnSpeedPct));
    }

    /// <summary>The stats of a unit type at the given percentages (100 everywhere = the type's base stats).</summary>
    private static UnitMods MakeMods(UnitDef unit, int hpPct, int damagePct, int takenPct, int speedPct, int rangePct)
    {
        var mods = new UnitMods
        {
            MaxHp = Math.Max(1, IntMath.Pct(unit.Hp, hpPct)),
            DamagePct = Math.Max(1, damagePct),
            DamageTakenPct = Math.Max(10, takenPct),
            MoveSpeed = unit.MoveSpeed <= 0 ? 0 : Math.Max(1, IntMath.Pct(unit.MoveSpeed, speedPct)),
        };
        if (unit.Attack != null)
        {
            mods.Damage = Math.Max(1, IntMath.Pct(unit.Attack.Damage, damagePct));
            mods.RangeMm = IntMath.Pct(unit.Attack.RangeMm, rangePct);
            mods.RangeVsBuildingsMm = IntMath.Pct(unit.Attack.RangeVsBuildingsMm, rangePct);
        }
        return mods;
    }

    /// <summary>
    /// Applies a building's own upgrade levels: its health, its attack, its spawn speed and the stats of the units
    /// it spawns from now on. Units already on the field keep the stats they were spawned with.
    /// </summary>
    private void ApplyUpgradeLevels(Building b)
    {
        int hp = 100, damage = 100, taken = 100, spawnSpeed = 100;
        int unitHp = 100, unitDamage = 100, unitTaken = 100, unitSpeed = 100, unitRange = 100;
        if (b.Levels != null)
        {
            foreach (var upgrade in b.Def.Upgrades)
            {
                int level = b.Levels[upgrade.Index];
                if (level == 0) continue;
                foreach (var effect in upgrade.Effects)
                {
                    int value = effect.Value * level;
                    if (effect.SpawnedUnits)
                    {
                        switch (effect.Stat)
                        {
                            case UpgradeStat.HpPct: unitHp += value; break;
                            case UpgradeStat.DamagePct: unitDamage += value; break;
                            case UpgradeStat.DamageTakenPct: unitTaken += value; break;
                            case UpgradeStat.MoveSpeedPct: unitSpeed += value; break;
                            case UpgradeStat.RangePct: unitRange += value; break;
                        }
                    }
                    else if (effect.ThisBuilding)
                    {
                        switch (effect.Stat)
                        {
                            case UpgradeStat.HpPct: hp += value; break;
                            case UpgradeStat.DamagePct: damage += value; break;
                            case UpgradeStat.DamageTakenPct: taken += value; break;
                            case UpgradeStat.SpawnSpeedPct: spawnSpeed += value; break;
                        }
                    }
                }
            }
        }

        b.HpPct = Math.Max(1, hp);
        b.DamagePct = Math.Max(1, damage);
        b.DamageTakenPct = Math.Max(10, taken);
        b.UpgradeSpawnSpeedPct = Math.Max(1, spawnSpeed);
        SetBuildingMaxHp(b, Math.Max(1, IntMath.Pct(b.Def.Hp, b.HpPct)));
        UpdateSpawnRate(b);

        var spawns = b.Def.Spawns;
        bool plain = unitHp == 100 && unitDamage == 100 && unitTaken == 100 && unitSpeed == 100 && unitRange == 100;
        b.SpawnMods = spawns == null || plain ? null : MakeMods(spawns, unitHp, unitDamage, unitTaken, unitSpeed, unitRange);
    }

    /// <summary>
    /// What the next level of an upgrade costs at a building, how long it takes, and whether the player could buy
    /// it right now. For the upgrade buttons of a selected building: one call per entry of
    /// <c>building.Def.Upgrades</c>.
    /// </summary>
    public UpgradeOffer GetUpgradeOffer(int player, int buildingId, UpgradeDef upgrade)
    {
        if (upgrade == null) return new UpgradeOffer(null!, 0, 0, 0, 0, 0, CommandResult.UnknownUpgrade);
        if (!Buildings.TryGet(buildingId, out var b) || !b.IsAlive)
            return new UpgradeOffer(upgrade, 0, upgrade.MaxLevel, 0, 0, 0, CommandResult.UnknownBuilding);
        int level = b.GetUpgradeLevel(upgrade);
        UpgradeCost(b, upgrade, out int gold, out int special, out int ticks);
        return new UpgradeOffer(upgrade, level, upgrade.MaxLevel, gold, special, ticks, CanUpgrade(player, buildingId, upgrade.Id));
    }

    /// <summary>Price and duration of the next level of an upgrade at this building; zeros once it is at its top level.</summary>
    private static void UpgradeCost(Building b, UpgradeDef upgrade, out int gold, out int special, out int ticks)
    {
        int level = b.GetUpgradeLevel(upgrade);
        if (level >= upgrade.Levels.Count)
        {
            gold = special = ticks = 0;
            return;
        }
        var next = upgrade.Levels[level];
        // Percent prices follow the building as it was placed, so a track costs the same before and after a specialisation.
        gold = next.GoldCost + IntMath.Pct(b.PlacedAs.GoldCost, next.GoldCostPct);
        special = next.SpecialCost;
        ticks = next.Ticks;
    }

    private static void SetBuildingMaxHp(Building b, int newMax)
    {
        if (newMax == b.MaxHp) return;
        if (newMax > b.MaxHp) b.Hp += newMax - b.MaxHp;
        b.MaxHp = newMax;
        if (b.Hp > newMax) b.Hp = newMax;
    }

    // ---------------------------------------------------------------- placing and upgrading

    private void PlaceBuilding(PlayerState player, BuildingDef def, Cell cell)
    {
        int gold = player.GetGoldCost(def);
        player.Gold -= gold;
        player.Special -= def.SpecialCost;
        player.Stats.GoldSpent += gold;
        player.Stats.BuildingsPlaced++;
        player.Stats.PlacedByBuilding[def.Index]++;
        player.Stats.GoldSpentByBuilding[def.Index] += gold;
        var b = CreateBuilding(player, def, cell, complete: def.BuildTicks == 0);
        b.GoldSpent = gold;
        b.SpecialSpent = def.SpecialCost;
    }

    private Building CreateBuilding(PlayerState player, BuildingDef def, Cell cell, bool complete)
    {
        var map = Data.Map;
        int maxHp = def.Hp;
        var b = new Building
        {
            Id = NextId(),
            Player = player.Index,
            Def = def,
            PlacedAs = def,
            Cell = cell,
            X = map.FootprintCenterX(player.Index, cell, def.FootprintW),
            Y = map.FootprintCenterY(cell, def.FootprintH),
            HalfWidth = def.FootprintW * map.CellSizeMm / 2,
            HalfHeight = def.FootprintH * map.CellSizeMm / 2,
            MaxHp = maxHp,
            Hp = complete ? maxHp : Math.Max(1, IntMath.Pct(maxHp, map.ConstructionStartHpPct)),
            IsAlive = true,
            BuildTicks = def.BuildTicks,
            DamageTakenPct = 100,
            IsLinked = def.Link == null,
            MatureAfterTicks = def.Category == BuildingCategory.Castle ? 0 : player.Race.Growth?.MatureAfterTicks ?? 0,
        };
        Buildings.Add(b);
        _zones[player.Index].Occupy(b);
        player.OwnedByPlacedType[def.Index]++;
        Events.BuildingPlaced.Add(new BuildingPlacedEvent(b.Id, b.Player, def, cell, b.X, b.Y, def.BuildTicks));
        if (complete) CompleteBuilding(b);
        return b;
    }

    private void CompleteBuilding(Building b)
    {
        b.IsComplete = true;
        b.BuildProgressTicks = b.BuildTicks;
        b.SpawnProgress = 0;
        b.SpawnTarget = b.Def.Spawns != null ? (long)b.Def.SpawnIntervalTicks * 1000 : 0;
        if (b.Def.Attack != null) b.AttackCooldown = 0;
        _players[b.Player].SupportDirty = true;
        Events.BuildingCompleted.Add(new BuildingCompletedEvent(b.Id, b.Player, b.Def, b.X, b.Y));
    }

    private void StartUpgrade(Building b, UpgradeDef upgrade)
    {
        var player = _players[b.Player];
        UpgradeCost(b, upgrade, out int gold, out int special, out int ticks);
        player.Gold -= gold;
        player.Special -= special;
        player.Stats.GoldSpent += gold;
        player.Stats.GoldSpentOnUpgrades += gold;
        player.Stats.UpgradesBought[upgrade.Index]++;
        if (upgrade.MorphTo != null)
        {
            player.Stats.PlacedByBuilding[upgrade.MorphTo.Index]++;
            player.Stats.GoldSpentByBuilding[upgrade.MorphTo.Index] += gold;
        }
        b.GoldSpent += gold;
        b.SpecialSpent += special;
        b.ActiveUpgrade = upgrade;
        b.UpgradeProgressTicks = 0;
        b.UpgradeTicks = ticks;
        Events.UpgradeStarted.Add(new UpgradeStartedEvent(b.Id, b.Player, upgrade, b.X, b.Y, ticks));
        if (ticks == 0) CompleteUpgrade(b);
    }

    private void CompleteUpgrade(Building b)
    {
        var upgrade = b.ActiveUpgrade!;
        var player = _players[b.Player];
        var oldType = b.Def;
        b.ActiveUpgrade = null;
        b.UpgradeProgressTicks = 0;
        b.UpgradeTicks = 0;
        b.Levels ??= new int[Data.Upgrades.Count];
        int level = ++b.Levels[upgrade.Index];
        if (level > player.UpgradeLevels[upgrade.Index]) player.UpgradeLevels[upgrade.Index] = level;

        if (upgrade.Kind == UpgradeKind.Morph)
        {
            var to = upgrade.MorphTo!;
            b.Def = to;
            b.SpawnProgress = 0;
            b.SpawnTarget = to.Spawns != null ? (long)to.SpawnIntervalTicks * 1000 : 0;
            b.ProductionProgress = 0;
            if (to.Attack == null)
            {
                b.TargetUnit = null;
                b.Windup = 0;
            }
        }
        // The levels of the tracks stay with the building through a morph; they now apply to the new type.
        ApplyUpgradeLevels(b);

        player.SupportDirty = true;
        Events.UpgradeCompleted.Add(new UpgradeCompletedEvent(b.Id, b.Player, upgrade, b.X, b.Y, level, oldType, b.Def));
    }

    // ---------------------------------------------------------------- per-tick update

    private void UpdateBuildings()
    {
        int count = Buildings.Count;
        for (int i = 0; i < count; i++)
        {
            var b = Buildings[i];
            if (!b.IsAlive) continue;
            if (!b.IsComplete)
            {
                Construct(b);
                continue;
            }

            var player = _players[b.Player];
            var def = b.Def;
            b.AgeTicks++;

            if (b.MatureAfterTicks > 0 && !b.IsMature && b.AgeTicks >= b.MatureAfterTicks)
            {
                b.IsMature = true;
                UpdateSpawnRate(b);
                EmitStatus(b);
                Events.BuildingMatured.Add(new BuildingMaturedEvent(b.Id, b.Player, b.Def, b.X, b.Y));
            }

            if (b.ActiveUpgrade != null && ++b.UpgradeProgressTicks >= b.UpgradeTicks)
            {
                CompleteUpgrade(b);
                def = b.Def;
            }

            if (def.Produces != null) Produce(b, player, def.Produces);

            if (def.Spawns != null)
            {
                if (b.SpawnPauseTicks > 0)
                {
                    if (--b.SpawnPauseTicks == 0) EmitStatus(b);
                }
                else
                {
                    b.SpawnProgress += b.SpawnRate;
                    if (b.SpawnProgress >= b.SpawnTarget)
                    {
                        b.SpawnProgress -= b.SpawnTarget;
                        // The next spawn comes a little early or late. Without this two fixed build orders play the
                        // same round every time, and the smallest difference between them decides all of them.
                        long spread = b.SpawnTarget * Data.Map.SpawnTimeJitterPct / 100;
                        if (spread > 0) b.SpawnProgress += _rng.Range((int)-spread, (int)spread);
                        SpawnFromBuilding(b);
                    }
                }
            }

            if (def.Attack != null) UpdateBuildingAttack(b, def.Attack);
        }
    }

    private void Construct(Building b)
    {
        int total = b.BuildTicks;
        int start = Math.Max(1, IntMath.Pct(b.MaxHp, Data.Map.ConstructionStartHpPct));
        int grow = b.MaxHp - start;
        int before = (int)((long)grow * b.BuildProgressTicks / total);
        b.BuildProgressTicks++;
        int after = (int)((long)grow * b.BuildProgressTicks / total);
        b.Hp = Math.Min(b.MaxHp, b.Hp + after - before);
        if (b.BuildProgressTicks >= total) CompleteBuilding(b);
    }

    private void Produce(Building b, PlayerState player, ProductionDef production)
    {
        if (!b.IsLinked) return;
        if (production.RequiresMature && !b.IsMature) return;
        // A full store pauses the work; it continues where it stopped.
        if (player.SpecialCap > 0 && player.Special >= player.SpecialCap) return;
        if (++b.ProductionProgress < production.IntervalTicks) return;
        b.ProductionProgress = 0;
        int amount = production.Amount;
        if (player.SpecialCap > 0 && player.Special + amount > player.SpecialCap) amount = player.SpecialCap - player.Special;
        player.Special += amount;
        Events.ResourceProduced.Add(new ResourceProducedEvent(b.Player, b.Id, b.X, b.Y, amount, player.Special));
    }

    /// <summary>Stops a building's spawn timer for a while (overheating and similar mechanics).</summary>
    internal void PauseSpawning(Building b, int ticks)
    {
        if (ticks <= 0 || !b.IsAlive) return;
        bool wasPaused = b.SpawnPauseTicks > 0;
        if (ticks > b.SpawnPauseTicks) b.SpawnPauseTicks = ticks;
        if (!wasPaused) EmitStatus(b);
    }

    private void SpawnFromBuilding(Building b)
    {
        var map = Data.Map;
        var zone = _zones[b.Player];
        int cell = map.CellSizeMm;
        int w = b.Def.FootprintW;
        int h = b.Def.FootprintH;
        int jitter = map.SpawnJitterMm > 0 ? _rng.Range(-map.SpawnJitterMm, map.SpawnJitterMm) : 0;

        // Local position: start inside the building in case every neighbouring cell is taken.
        int localX = b.Cell.X * cell + w * cell / 2;
        int y = b.Y;
        bool found = false;

        // Front side first (toward the enemy), middle rows before the corners.
        int front = b.Cell.X + w;
        for (int k = 0; k < 2 * h && !found; k++)
        {
            int offset = (k & 1) == 0 ? k / 2 : -(k + 1) / 2;
            int cy = b.Cell.Y + (h - 1) / 2 + offset;
            if (cy < b.Cell.Y || cy >= b.Cell.Y + h) continue;
            if (front < zone.Cols && !zone.IsFree(front, cy)) continue;
            localX = front * cell + cell / 2;
            y = cy * cell + cell / 2 + jitter;
            found = true;
        }
        // Then the two sides, front to back, then the back.
        for (int cx = b.Cell.X + w - 1; cx >= b.Cell.X - 1 && !found; cx--)
        {
            for (int side = 0; side < 2 && !found; side++)
            {
                int cy = side == 0 ? b.Cell.Y - 1 : b.Cell.Y + h;
                if (!zone.IsFree(cx, cy)) continue;
                localX = cx * cell + cell / 2;
                y = cy * cell + cell / 2;
                found = true;
            }
        }
        for (int cy = b.Cell.Y; cy < b.Cell.Y + h && !found; cy++)
        {
            if (!zone.IsFree(b.Cell.X - 1, cy)) continue;
            localX = (b.Cell.X - 1) * cell + cell / 2;
            y = cy * cell + cell / 2;
            found = true;
        }

        b.SpawnCount++;
        SpawnUnit(b.Player, b.Def.Spawns!, map.MirrorX(b.Player, localX), y, b.Id, b.SpawnMods);
    }

    internal Unit SpawnUnit(int player, UnitDef def, int x, int y, int buildingId, UnitMods? mods = null)
    {
        var map = Data.Map;
        var state = _players[player];
        mods ??= _baseMods[def.Index];
        x = IntMath.Clamp(x, def.RadiusMm, map.LengthMm - def.RadiusMm);
        y = IntMath.Clamp(y, def.RadiusMm, map.WidthMm - def.RadiusMm);
        var u = new Unit
        {
            Id = NextId(),
            Player = player,
            Def = def,
            X = x,
            Y = y,
            PrevX = x,
            PrevY = y,
            FacingX = MapDef.Forward(player),
            FacingY = 0,
            Mods = mods,
            SourceBuildingId = buildingId,
            MaxHp = mods.MaxHp,
            Hp = mods.MaxHp,
            IsAlive = true,
            Radius = def.RadiusMm,
            SpawnTick = RoundTick,
            LastCombatTick = RoundTick,
            Action = UnitAction.Idle,
        };
        var abilities = def.AbilityArray;
        if (abilities.Length > 0)
        {
            u.AbilityState = new int[abilities.Length];
            for (int i = 0; i < abilities.Length; i++) abilities[i].OnSpawn(this, u, i);
        }
        Units.Add(u);
        state.Stats.UnitsSpawned++;
        state.Stats.SpawnedByUnit[def.Index]++;
        Events.UnitSpawned.Add(new UnitSpawnedEvent(u.Id, player, def, x, y, buildingId));
        return u;
    }

    private void UpdateBuildingAttack(Building b, AttackDef attack)
    {
        if (b.AttackCooldown > 0) b.AttackCooldown--;
        if (b.Windup > 0)
        {
            if (--b.Windup == 0)
            {
                var target = b.TargetUnit;
                if (target != null && target.IsAlive)
                {
                    int damage = IntMath.Pct(attack.Damage, b.DamagePct);
                    FireProjectile(b.Player, attack, damage, DamageFlags.None, b.X, b.Y, null, b, target, null);
                }
                else b.AttackCooldown = 0;
            }
            return;
        }

        var current = b.TargetUnit;
        if (current != null && (!current.IsAlive || !InBuildingRange(b, current, attack.RangeMm))) current = null;
        if (current == null && (RoundTick + b.Id) % Data.Map.RetargetTicks == 0) current = NearestEnemyOfBuilding(b, attack.RangeMm);
        b.TargetUnit = current;
        if (current == null || b.AttackCooldown > 0) return;

        b.AttackCooldown = attack.IntervalTicks;
        b.Windup = attack.WindupTicks;
        Events.AttackStarted.Add(new AttackStartedEvent(b.Id, true, b.Player, b.X, b.Y, current.Id, false, current.X, current.Y, attack.WindupTicks, true));
        if (b.Windup == 0)
        {
            int damage = IntMath.Pct(attack.Damage, b.DamagePct);
            FireProjectile(b.Player, attack, damage, DamageFlags.None, b.X, b.Y, null, b, current, null);
        }
    }

    private static bool InBuildingRange(Building b, Unit u, int range)
        => IntMath.DistToRect(u.X, u.Y, b.X, b.Y, b.HalfWidth, b.HalfHeight) - u.Radius <= range;

    private Unit? NearestEnemyOfBuilding(Building b, int range)
    {
        int reachX = b.HalfWidth + range + Data.Map.CellSizeMm;
        int reachY = b.HalfHeight + range + Data.Map.CellSizeMm;
        int cx0 = _grid.CellX(b.X - reachX), cx1 = _grid.CellX(b.X + reachX);
        int cy0 = _grid.CellY(b.Y - reachY), cy1 = _grid.CellY(b.Y + reachY);
        Unit? best = null;
        int bestDist = int.MaxValue;
        for (int cy = cy0; cy <= cy1; cy++)
        {
            for (int cx = cx0; cx <= cx1; cx++)
            {
                int c = cy * _grid.Cols + cx;
                for (int i = _grid.CellStart[c]; i < _grid.CellStart[c + 1]; i++)
                {
                    var u = _grid.Items[i];
                    if (u.Player == b.Player || !u.IsAlive) continue;
                    int d = IntMath.DistToRect(u.X, u.Y, b.X, b.Y, b.HalfWidth, b.HalfHeight) - u.Radius;
                    if (d > range || d > bestDist) continue;
                    if (d == bestDist && best != null && best.Id < u.Id) continue;
                    bestDist = d;
                    best = u;
                }
            }
        }
        return best;
    }
}
