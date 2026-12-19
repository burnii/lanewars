namespace LaneWars.Sim;

public sealed partial class Match
{
    private void UpdateUnits()
    {
        // Units spawned from here on (none today) would wait for the next tick.
        int count = Units.Count;
        for (int i = 0; i < count; i++)
        {
            var u = Units[i];
            u.PrevX = u.X;
            u.PrevY = u.Y;
        }
        for (int i = 0; i < count; i++)
        {
            var u = Units[i];
            if (u.IsAlive) UpdateUnit(u);
        }
    }

    private void UpdateUnit(Unit u)
    {
        u.SpeedPct = 100;
        u.ChargeBoost = false;
        var abilities = u.Def.AbilityArray;
        for (int i = 0; i < abilities.Length; i++) abilities[i].OnTick(this, u, i);

        if (u.PassThroughTicks > 0) u.PassThroughTicks--;
        if (u.DetourTicks > 0) u.DetourTicks--;
        if (u.HoldTargetTicks > 0) u.HoldTargetTicks--;

        if (u.AttackCooldown > 0) u.AttackCooldown--;
        if (u.Windup > 0)
        {
            // Committed to the swing: stand still until it lands.
            if (--u.Windup == 0) ResolveAttack(u);
            return;
        }

        var attack = u.Def.Attack;
        if (attack != null)
        {
            if (u.TargetUnit != null && !u.TargetUnit.IsAlive) u.TargetUnit = null;
            if (u.TargetBuilding != null && !u.TargetBuilding.IsAlive) u.TargetBuilding = null;
            bool hasTarget = u.TargetUnit != null || u.TargetBuilding != null;
            if (!hasTarget || (RoundTick + u.Id) % Data.Map.RetargetTicks == 0) Acquire(u, attack);

            var targetUnit = u.TargetUnit;
            var targetBuilding = u.TargetBuilding;
            if (targetUnit != null)
            {
                int dx = targetUnit.X - u.X;
                int dy = targetUnit.Y - u.Y;
                int centre = IntMath.Length(dx, dy);
                if (attack.MinRangeMm > 0 && centre < attack.MinRangeMm)
                {
                    // Too close to hit: let it go and keep walking.
                    u.TargetUnit = null;
                }
                else if (centre - u.Radius - targetUnit.Radius <= u.Mods.RangeMm)
                {
                    Face(u, dx, dy);
                    if (u.AttackCooldown == 0) StartAttack(u, attack, targetUnit.Id, false, targetUnit.X, targetUnit.Y);
                    else u.Action = UnitAction.Idle;
                    return;
                }
                else if (u.DetourTicks == 0)
                {
                    MoveUnit(u, dx, dy, chasing: true);
                    return;
                }
            }
            else if (targetBuilding != null)
            {
                int gap = IntMath.DistToRect(u.X, u.Y, targetBuilding.X, targetBuilding.Y, targetBuilding.HalfWidth, targetBuilding.HalfHeight) - u.Radius;
                int dx = targetBuilding.X - u.X;
                int dy = targetBuilding.Y - u.Y;
                if (gap <= u.Mods.RangeVsBuildingsMm)
                {
                    Face(u, dx, dy);
                    if (u.AttackCooldown == 0) StartAttack(u, attack, targetBuilding.Id, true, targetBuilding.X, targetBuilding.Y);
                    else u.Action = UnitAction.Idle;
                    return;
                }
                if (u.DetourTicks == 0)
                {
                    MoveUnit(u, dx, dy, chasing: true);
                    return;
                }
            }
        }

        LaneDirection(u, out int laneX, out int laneY);
        MoveUnit(u, laneX, laneY, chasing: false);
    }

    private static void Face(Unit u, int dx, int dy)
    {
        if (dx == 0 && dy == 0) return;
        u.FacingX = dx;
        u.FacingY = dy;
    }

    // ---------------------------------------------------------------- targets

    private void Acquire(Unit u, AttackDef attack)
    {
        var heldBuilding = u.TargetBuilding;
        if (u.HoldTargetTicks > 0 && heldBuilding != null) return;

        // Keep hitting a unit that is still in reach instead of hopping between targets.
        var heldUnit = u.TargetUnit;
        if (heldUnit != null && InUnitRange(u, heldUnit, attack)) return;

        int acquisition = u.Def.AcquisitionRangeMm;
        if (attack.PrefersBuildings && attack.Targets != TargetFilter.UnitsOnly)
        {
            if (heldBuilding != null && BuildingGap(u, heldBuilding) <= u.Mods.RangeVsBuildingsMm) return;
            var building = NearestEnemyBuilding(u, acquisition);
            if (building != null)
            {
                u.TargetUnit = null;
                u.TargetBuilding = building;
                return;
            }
        }

        if (attack.Targets != TargetFilter.BuildingsOnly)
        {
            var enemy = NearestEnemyUnit(u, acquisition, attack.MinRangeMm);
            if (enemy != null)
            {
                u.TargetUnit = enemy;
                u.TargetBuilding = null;
                return;
            }
        }

        u.TargetUnit = null;
        if (attack.Targets == TargetFilter.UnitsOnly)
        {
            u.TargetBuilding = null;
            return;
        }
        if (heldBuilding != null && BuildingGap(u, heldBuilding) <= u.Mods.RangeVsBuildingsMm) return;
        u.TargetBuilding = NearestEnemyBuilding(u, acquisition);
    }

    private static bool InUnitRange(Unit u, Unit target, AttackDef attack)
    {
        int centre = IntMath.Length(target.X - u.X, target.Y - u.Y);
        if (attack.MinRangeMm > 0 && centre < attack.MinRangeMm) return false;
        return centre - u.Radius - target.Radius <= u.Mods.RangeMm;
    }

    private static int BuildingGap(Unit u, Building b)
        => IntMath.DistToRect(u.X, u.Y, b.X, b.Y, b.HalfWidth, b.HalfHeight) - u.Radius;

    private Unit? NearestEnemyUnit(Unit u, int range, int minRange)
    {
        int reach = range + u.Radius + _maxUnitRadius;
        int cx0 = _grid.CellX(u.X - reach), cx1 = _grid.CellX(u.X + reach);
        int cy0 = _grid.CellY(u.Y - reach), cy1 = _grid.CellY(u.Y + reach);
        long minSq = (long)minRange * minRange;
        Unit? best = null;
        long bestSq = long.MaxValue;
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
                if (o.Player == u.Player || !o.IsAlive) continue;
                long dx = o.X - u.X;
                long dy = o.Y - u.Y;
                long dSq = dx * dx + dy * dy;
                if (dSq > bestSq) continue;
                long limit = range + u.Radius + o.Radius;
                if (dSq > limit * limit || dSq < minSq) continue;
                if (dSq == bestSq && best != null && best.Id < o.Id) continue;
                bestSq = dSq;
                best = o;
            }
        }
        return best;
    }

    private Building? NearestEnemyBuilding(Unit u, int range)
    {
        var map = Data.Map;
        int enemy = 1 - u.Player;
        // Buildings only stand in the build zones, so most units can skip the search.
        if (map.MirrorX(enemy, u.X) - u.Radius - range > map.ZoneDepthMm) return null;
        Building? best = null;
        int bestGap = int.MaxValue;
        for (int i = 0; i < Buildings.Count; i++)
        {
            var b = Buildings[i];
            if (b.Player != enemy || !b.IsAlive) continue;
            int gap = BuildingGap(u, b);
            if (gap > range || gap >= bestGap) continue;
            bestGap = gap;
            best = b;
        }
        return best;
    }

    // ---------------------------------------------------------------- attacking

    private void StartAttack(Unit u, AttackDef attack, int targetId, bool targetIsBuilding, int targetX, int targetY)
    {
        u.AttackCooldown = attack.IntervalTicks;
        u.Windup = attack.WindupTicks;
        u.Action = UnitAction.Attacking;
        u.LastCombatTick = RoundTick;
        u.AttackStartTick = RoundTick;
        Events.AttackStarted.Add(new AttackStartedEvent(u.Id, false, u.Player, u.X, u.Y, targetId, targetIsBuilding, targetX, targetY, attack.WindupTicks, !attack.IsMelee));
        if (u.Windup == 0) ResolveAttack(u);
    }

    private void ResolveAttack(Unit u)
    {
        var attack = u.Def.Attack!;
        var targetUnit = u.TargetUnit is { IsAlive: true } ? u.TargetUnit : null;
        var targetBuilding = u.TargetBuilding is { IsAlive: true } ? u.TargetBuilding : null;
        u.Action = UnitAction.Idle;
        if (targetUnit == null && targetBuilding == null)
        {
            // The target died during the windup: no hit, and the unit may attack something else at once.
            u.TargetUnit = null;
            u.TargetBuilding = null;
            u.AttackCooldown = 0;
            return;
        }

        int damage = u.Mods.Damage;
        var flags = DamageFlags.None;
        var abilities = u.Def.AbilityArray;
        for (int i = 0; i < abilities.Length; i++)
            damage = abilities[i].ModifyAttackDamage(this, u, i, damage, targetUnit, targetBuilding, ref flags);

        if (attack.Projectile != null)
        {
            FireProjectile(u.Player, attack, damage, flags, u.X, u.Y, u, null, targetUnit, targetBuilding);
            return;
        }

        int hitX = targetUnit?.X ?? targetBuilding!.X;
        int hitY = targetUnit?.Y ?? targetBuilding!.Y;
        if (targetUnit != null) DamageUnit(targetUnit, damage, attack.AttackType, u.Player, u, null, u.Def, flags, melee: true);
        else DamageBuilding(targetBuilding!, damage, attack.AttackType, u.Player, u, null, u.Def, flags, melee: true);
        if (attack.HasSplash)
        {
            DamageArea(hitX, hitY, attack.SplashRadiusMm, IntMath.Pct(damage, attack.SplashPct), attack.AttackType,
                u.Player, u, null, u.Def, flags | DamageFlags.Splash, except: targetUnit);
        }
    }

    // ---------------------------------------------------------------- movement

    /// <summary>The direction a unit without a target walks in: out of its own base, down the lane, then to the enemy castle.</summary>
    private void LaneDirection(Unit u, out int dx, out int dy)
    {
        var map = Data.Map;
        int forward = MapDef.Forward(u.Player);
        dx = forward;
        dy = 0;
        if (!TryGetZoneCell(u.X, u.Y, out var zone, out int cx, out int cy))
        {
            // Open lane: straight ahead. Outside the lane band a unit walks steeply back into it; inside the band it
            // still drifts gently toward the middle, so the armies meet instead of passing along opposite edges.
            int half = map.LaneHalfWidthMm;
            if (half > 0)
            {
                int off = u.Y - map.WidthMm / 2;
                int distance = off < 0 ? -off : off;
                int drift = distance > half ? map.LaneDriftPct : distance > map.LaneMeetHalfWidthMm ? map.LaneMeetDriftPct : 0;
                if (drift > 0)
                {
                    dx = forward * 100;
                    dy = off > 0 ? -drift : drift;
                }
            }
            return;
        }

        int cell = map.CellSizeMm;
        int stepX, stepY;
        if (zone.Owner == u.Player)
        {
            if (!zone.ExitDirection(cx, cy, out stepX, out stepY)) return;
        }
        else
        {
            var castle = _players[zone.Owner].Castle;
            bool reachable = zone.CastleDirection(cx, cy, out stepX, out stepY);
            if (!reachable || (stepX == 0 && stepY == 0))
            {
                dx = castle.X - u.X;
                dy = castle.Y - u.Y;
                if (dx == 0 && dy == 0) dx = forward;
                return;
            }
        }

        // Steps are in the zone owner's local grid, where +x points away from that owner's back edge.
        int worldStepX = stepX * MapDef.Forward(zone.Owner);
        if (stepX != 0 && stepY != 0)
        {
            // Diagonal: aim at the centre of the next cell so the path does not clip a corner.
            int aimLocalX = (cx + stepX) * cell + cell / 2;
            dx = map.MirrorX(zone.Owner, aimLocalX) - u.X;
            dy = (cy + stepY) * cell + cell / 2 - u.Y;
            if (dx == 0 && dy == 0) dx = worldStepX;
        }
        else
        {
            dx = worldStepX;
            dy = stepY;
        }
    }

    private bool TryGetZoneCell(int x, int y, out Zone zone, out int cx, out int cy)
    {
        var map = Data.Map;
        int depth = map.ZoneDepthMm;
        int local;
        if (x < depth)
        {
            zone = _zones[0];
            local = x;
        }
        else if (x > map.LengthMm - depth)
        {
            zone = _zones[1];
            local = map.LengthMm - x;
        }
        else
        {
            zone = null!;
            cx = 0;
            cy = 0;
            return false;
        }
        cx = local < 0 ? 0 : local / map.CellSizeMm;
        if (cx >= zone.Cols) cx = zone.Cols - 1;
        cy = y < 0 ? 0 : y / map.CellSizeMm;
        if (cy >= zone.Rows) cy = zone.Rows - 1;
        return true;
    }

    private Building? BuildingAt(int x, int y)
    {
        if (y < 0 || y >= Data.Map.WidthMm) return null;
        return TryGetZoneCell(x, y, out var zone, out int cx, out int cy) ? zone.Cells[cy * zone.Cols + cx] : null;
    }

    private void MoveUnit(Unit u, int dirX, int dirY, bool chasing)
    {
        var map = Data.Map;
        int speed = u.Mods.MoveSpeed * u.SpeedPct / 100;
        int len = IntMath.Length(dirX, dirY);
        int vx = 0, vy = 0;
        if (len > 0)
        {
            vx = (int)((long)dirX * speed / len);
            vy = (int)((long)dirY * speed / len);
            u.FacingX = dirX;
            u.FacingY = dirY;
        }

        // Separation: overlapping units push each other apart. Enemies push in every direction, so a front
        // line holds. Allies only ever push sideways (GAME_DESIGN §9.5): they never hold a unit back.
        long enemyX = 0, enemyY = 0, allyX = 0, allyY = 0;
        int cx = _grid.CellX(u.X), cy = _grid.CellY(u.Y);
        int cx0 = cx > 0 ? cx - 1 : 0, cx1 = cx < _grid.Cols - 1 ? cx + 1 : cx;
        int cy0 = cy > 0 ? cy - 1 : 0, cy1 = cy < _grid.Rows - 1 ? cy + 1 : cy;
        int cols = _grid.Cols;
        var starts = _grid.CellStart;
        var items = _grid.Items;
        for (int gy = cy0; gy <= cy1; gy++)
        {
            int rowStart = starts[gy * cols + cx0];
            int rowEnd = starts[gy * cols + cx1 + 1];
            for (int i = rowStart; i < rowEnd; i++)
            {
                var o = items[i];
                if (ReferenceEquals(o, u) || !o.IsAlive) continue;
                int ox = u.X - o.X;
                int oy = u.Y - o.Y;
                int minDist = u.Radius + o.Radius;
                if (ox >= minDist || ox <= -minDist || oy >= minDist || oy <= -minDist) continue;
                long dSq = (long)ox * ox + (long)oy * oy;
                if (dSq >= (long)minDist * minDist) continue;
                if (dSq == 0)
                {
                    // Exactly on top of each other: split by id so the pair always separates the same way, and
                    // so that every unit of a whole stack gets a different push whichever way it walks.
                    ox = u.Id > o.Id ? 1 : -1;
                    oy = ((u.Id ^ o.Id) & 1) == 0 ? ox : -ox;
                    dSq = 2;
                }
                int d = IntMath.Sqrt(dSq);
                if (d == 0) d = 1;
                int overlap = minDist - d;
                if (o.Player == u.Player)
                {
                    allyX += (long)ox * overlap / d;
                    allyY += (long)oy * overlap / d;
                }
                else
                {
                    enemyX += (long)ox * overlap / d;
                    enemyY += (long)oy * overlap / d;
                }
            }
        }

        long pushX = 0, pushY = 0;
        if (enemyX != 0 || enemyY != 0)
        {
            pushX = enemyX * map.SeparationPct / 100;
            pushY = enemyY * map.SeparationPct / 100;
            if (len > 0)
            {
                // Pushed straight back means an enemy stands in the way: step sideways to walk around them.
                long back = -(pushX * dirX + pushY * dirY) / len;
                if (back > 0)
                {
                    int side = (u.Id & 1) == 0 ? 1 : -1;
                    pushX += -dirY * back / len * side;
                    pushY += dirX * back / len * side;
                }
            }
        }
        if (allyX != 0 || allyY != 0)
        {
            long ax = allyX * map.AllySeparationPct / 100;
            long ay = allyY * map.AllySeparationPct / 100;
            if (len > 0)
            {
                // Split the push into the part along the way and the part across it. The part along the way is
                // dropped; if it pointed backward (an ally right in front) it becomes a step to the side instead,
                // so the unit walks past. The sideways part is capped, so most of every stride goes forward.
                long along = (ax * dirX + ay * dirY) / len;
                long across = (ay * dirX - ax * dirY) / len;
                if (along < 0)
                {
                    bool left = across > 0 || (across == 0 && (u.Id & 1) == 0);
                    across += left ? -along : along;
                }
                long maxAcross = (long)speed * map.AllySidestepPct / 100;
                if (across > maxAcross) across = maxAcross;
                else if (across < -maxAcross) across = -maxAcross;
                ax = -across * dirY / len;
                ay = across * dirX / len;
            }
            pushX += ax;
            pushY += ay;
        }

        if (pushX != 0 || pushY != 0)
        {
            long tx = vx + pushX;
            long ty = vy + pushY;
            long tSq = tx * tx + ty * ty;
            if (tSq > (long)speed * speed)
            {
                int tLen = IntMath.Sqrt(tSq);
                tx = tx * speed / tLen;
                ty = ty * speed / tLen;
            }
            vx = (int)tx;
            vy = (int)ty;
        }

        u.Action = UnitAction.Moving;
        if (vx == 0 && vy == 0) return;

        int oldX = u.X, oldY = u.Y;
        var blocker = Advance(u, vx, vy);
        if (blocker == null)
        {
            u.BlockedTicks = 0;
            return;
        }

        var attack = u.Def.Attack;
        if (blocker.Player != u.Player)
        {
            // An enemy building is in the way: tear it down instead of pushing against it.
            if (attack != null && attack.Targets != TargetFilter.UnitsOnly && !ReferenceEquals(u.TargetBuilding, blocker))
            {
                u.TargetUnit = null;
                u.TargetBuilding = blocker;
                u.HoldTargetTicks = map.StuckTicks * 2;
            }
            return;
        }

        // One of our own buildings is in the way.
        if (chasing) u.DetourTicks = map.StuckTicks;
        int moved = IntMath.Abs(u.X - oldX) + IntMath.Abs(u.Y - oldY);
        if (moved * 4 >= speed)
        {
            u.BlockedTicks = 0;
            return;
        }
        if (++u.BlockedTicks >= map.StuckTicks)
        {
            u.BlockedTicks = 0;
            u.PassThroughTicks = map.PassThroughTicks;
        }
    }

    /// <summary>
    /// Moves a unit by a velocity, sliding along buildings. Returns the building that stopped part of the move, if any.
    /// </summary>
    private Building? Advance(Unit u, int vx, int vy)
    {
        var map = Data.Map;
        int r = u.Radius;
        int nx = IntMath.Clamp(u.X + vx, r, map.LengthMm - r);
        int ny = IntMath.Clamp(u.Y + vy, r, map.WidthMm - r);

        int depth = map.ZoneDepthMm + map.CellSizeMm;
        bool nearZone = nx < depth || nx > map.LengthMm - depth;
        if (!nearZone || u.PassThroughTicks > 0 || BuildingAt(u.X, u.Y) != null)
        {
            // Open lane, or already inside a footprint (spawned walled in, or a building was placed on top): move freely.
            u.X = nx;
            u.Y = ny;
            return null;
        }

        // Probe ahead by the unit's radius so its body, not only its centre, stays out of buildings.
        int pad = Math.Min(r, map.CellSizeMm / 2 - map.CellSizeMm / 20);
        Building? blocker = null;
        if (vx != 0)
        {
            var hit = BuildingAt(nx + (vx > 0 ? pad : -pad), u.Y);
            if (hit != null)
            {
                blocker = hit;
                nx = u.X;
            }
        }
        if (vy != 0)
        {
            var hit = BuildingAt(nx, ny + (vy > 0 ? pad : -pad));
            if (hit != null)
            {
                blocker ??= hit;
                ny = u.Y;
            }
        }
        if (blocker == null)
        {
            var corner = BuildingAt(nx, ny);
            if (corner != null)
            {
                blocker = corner;
                ny = u.Y;
                if (BuildingAt(nx, ny) != null) nx = u.X;
            }
        }
        u.X = nx;
        u.Y = ny;
        return blocker;
    }
}
