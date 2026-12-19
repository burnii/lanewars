namespace LaneWars.Sim;

// Demolishing own buildings (GAME_DESIGN §9.4) and the Last Resort (§9.6).
public sealed partial class Match
{
    // ---------------------------------------------------------------- demolish

    /// <summary>Would the player be allowed to demolish this building right now?</summary>
    public CommandResult CanDemolish(int player, int buildingId)
    {
        if (player < 0 || player > 1) return CommandResult.InvalidPlayer;
        if (Phase != MatchPhase.Playing) return CommandResult.RoundNotRunning;
        if (!Buildings.TryGet(buildingId, out var building) || !building.IsAlive) return CommandResult.UnknownBuilding;
        if (building.Player != player) return CommandResult.NotYourBuilding;
        if (building.Def.Category == BuildingCategory.Castle) return CommandResult.CannotDemolishCastle;
        return CommandResult.Ok;
    }

    /// <summary>
    /// Gold the owner would get back for demolishing this building now: a share of everything spent on it (price
    /// and upgrades), scaled by its health. 0 for a castle or an unknown id.
    /// </summary>
    public int GetDemolishRefund(int buildingId)
        => Buildings.TryGet(buildingId, out var b) && b.IsAlive ? DemolishRefund(b, b.GoldSpent) : 0;

    /// <summary>Special resource the owner would get back for demolishing this building now (0 with the shipped data).</summary>
    public int GetDemolishSpecialRefund(int buildingId)
        => Buildings.TryGet(buildingId, out var b) && b.IsAlive ? IntMath.Pct(b.SpecialSpent, Data.Economy.DemolishSpecialRefundPct) : 0;

    private int DemolishRefund(Building b, int spent)
    {
        if (b.Def.Category == BuildingCategory.Castle || spent <= 0) return 0;
        var economy = Data.Economy;
        if (b.IsComplete)
        {
            if (b.MaxHp <= 0) return 0;
            return (int)((long)spent * economy.DemolishRefundPct * b.Hp / ((long)b.MaxHp * 100));
        }

        // A site has little health because it is unfinished, which is not damage. Compare with the health an
        // untouched site would have at this point of the work.
        int start = Math.Max(1, IntMath.Pct(b.MaxHp, Data.Map.ConstructionStartHpPct));
        int expected = b.BuildTicks <= 0 ? b.MaxHp : start + (int)((long)(b.MaxHp - start) * b.BuildProgressTicks / b.BuildTicks);
        int hp = Math.Min(b.Hp, expected);
        return (int)((long)spent * economy.DemolishConstructionRefundPct * hp / ((long)expected * 100));
    }

    private void Demolish(Building b)
    {
        var owner = _players[b.Player];
        int refund = DemolishRefund(b, b.GoldSpent);
        int special = IntMath.Pct(b.SpecialSpent, Data.Economy.DemolishSpecialRefundPct);
        bool wasComplete = b.IsComplete;

        b.IsAlive = false;
        b.Hp = 0;
        b.TargetUnit = null;
        b.ActiveUpgrade = null;
        owner.OwnedByPlacedType[b.PlacedAs.Index]--;
        owner.SupportDirty = true;
        _zones[b.Player].Free(b);

        owner.Gold += refund;
        owner.Special += special;
        owner.Stats.BuildingsDemolished++;
        owner.Stats.GoldRefunded += refund;
        Events.BuildingDemolished.Add(new BuildingDemolishedEvent(b.Id, b.Player, b.Def, b.X, b.Y, refund, special, wasComplete));
    }

    // ---------------------------------------------------------------- last resort

    /// <summary>
    /// Would the player's Last Resort be accepted on this world position right now? The checks run in a fixed
    /// order: charges, cooldown, position. So <see cref="CommandResult.LastResortOutsideOwnZone"/> means the
    /// power itself is ready.
    /// </summary>
    public CommandResult CanUseLastResort(int player, int x, int y)
    {
        if (player < 0 || player > 1) return CommandResult.InvalidPlayer;
        if (Phase != MatchPhase.Playing) return CommandResult.RoundNotRunning;
        var state = _players[player];
        if (state.LastResortCharges <= 0) return CommandResult.LastResortNoCharges;
        if (state.LastResortCooldownTicks > 0 || state.PendingLastResort != null) return CommandResult.LastResortOnCooldown;
        var map = Data.Map;
        int local = map.MirrorX(player, x);
        if (local < 0 || local >= map.ZoneDepthMm || y < 0 || y >= map.WidthMm) return CommandResult.LastResortOutsideOwnZone;
        return CommandResult.Ok;
    }

    private void CallLastResort(PlayerState player, int x, int y)
    {
        var def = Data.Map.LastResort;
        player.LastResortCharges--;
        player.LastResortCooldownTicks = def.CooldownTicks;
        player.Stats.LastResortsUsed++;
        var strike = new LastResortStrike(x, y, def.RadiusMm, Tick + def.WarningTicks);
        player.PendingLastResort = strike;
        Events.LastResortCalled.Add(new LastResortCalledEvent(
            player.Index, player.Race.LastResortId, x, y, def.RadiusMm, def.WarningTicks, strike.ImpactTick, player.LastResortCharges));
    }

    private void UpdateLastResorts()
    {
        for (int p = 0; p < 2; p++)
        {
            var player = _players[p];
            if (player.LastResortCooldownTicks > 0) player.LastResortCooldownTicks--;
            if (player.PendingLastResort is { } strike && Tick >= strike.ImpactTick)
            {
                player.PendingLastResort = null;
                Strike(player, strike);
            }
        }
    }

    private void Strike(PlayerState player, LastResortStrike strike)
    {
        var def = Data.Map.LastResort;
        int killed = 0, damaged = 0;
        int count = Units.Count;
        for (int i = 0; i < count; i++)
        {
            var u = Units[i];
            if (u.Player == player.Index || !u.IsAlive) continue;
            long reach = strike.RadiusMm + u.Radius;
            if (IntMath.DistSq(u.X, u.Y, strike.X, strike.Y) > reach * reach) continue;

            if (def.SpareFromTier > 0 && u.Def.Tier >= def.SpareFromTier)
            {
                int amount = Math.Max(1, IntMath.Pct(u.MaxHp, def.SparedDamagePct));
                if (amount < u.Hp)
                {
                    u.Hp -= amount;
                    damaged++;
                    Events.DamageDealt.Add(new DamageDealtEvent(0, player.Index, u.Id, false, u.Player, u.X, u.Y, amount, -1, u.Def.ArmorType, 100, DamageFlags.Ability, u.Hp));
                    continue;
                }
            }
            // No bounty: the power saves a base, it does not feed the economy.
            KillUnit(u, player.Index, 0, null, -1, bounty: false);
            killed++;
        }
        player.Stats.LastResortKills += killed;
        Events.LastResortStruck.Add(new LastResortStruckEvent(player.Index, player.Race.LastResortId, strike.X, strike.Y, strike.RadiusMm, killed, damaged));
    }
}
