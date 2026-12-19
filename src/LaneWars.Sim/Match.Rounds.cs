namespace LaneWars.Sim;

public sealed partial class Match
{
    private void StartRound(int round)
    {
        Round = round;
        RoundTick = 0;
        Phase = MatchPhase.Playing;
        IntermissionTicksLeft = 0;
        _roundWinner = -1;
        Units.Clear();
        Buildings.Clear();
        Projectiles.Clear();
        _pending.Clear();
        _grid.Clear();

        Events.RoundStarted.Add(new RoundStartedEvent(round));
        for (int p = 0; p < 2; p++)
        {
            var player = _players[p];
            player.Gold = Data.Economy.StartingGold;
            player.Special = 0;
            player.SpecialCap = 0;
            if (round == 1 || !Data.Map.LastResort.ChargesPerMatch) player.LastResortCharges = Data.Map.LastResort.Charges;
            player.LastResortCooldownTicks = 0;
            player.PendingLastResort = null;
            Array.Clear(player.UpgradeLevels);
            Array.Clear(player.OwnedByPlacedType);
            player.Stats = new PlayerStats(Data);
            _zones[p].Clear();
            RecomputeMods(player);
            player.Castle = CreateBuilding(player, player.Race.Castle, Data.Map.CastleCell, complete: true);
            RefreshSupport(player);
        }
        for (int p = 0; p < 2; p++) _controllers[p]?.OnRoundStarted(this, p);
    }

    private void CheckRoundEnd()
    {
        if (Phase != MatchPhase.Playing) return;
        var castle0 = _players[0].Castle;
        var castle1 = _players[1].Castle;
        if (!castle0.IsAlive || !castle1.IsAlive)
        {
            int winner;
            if (castle0.IsAlive) winner = 0;
            else if (castle1.IsAlive) winner = 1;
            else winner = _roundWinner >= 0 ? _roundWinner : _rng.Next(2);
            EndRound(winner, RoundEndReason.CastleDestroyed);
            return;
        }

        int limit = Data.Map.RoundTimeLimitTicks;
        if (limit > 0 && RoundTick >= limit)
        {
            // Decided by the healthier castle, then by damage dealt to the enemy castle, then by a coin.
            long health0 = (long)castle0.Hp * castle1.MaxHp;
            long health1 = (long)castle1.Hp * castle0.MaxHp;
            int winner;
            if (health0 != health1) winner = health0 > health1 ? 0 : 1;
            else if (_players[0].Stats.DamageToCastle != _players[1].Stats.DamageToCastle)
                winner = _players[0].Stats.DamageToCastle > _players[1].Stats.DamageToCastle ? 0 : 1;
            else winner = _rng.Next(2);
            EndRound(winner, RoundEndReason.TimeLimit);
        }
    }

    private void EndRound(int winner, RoundEndReason reason)
    {
        _roundEndReason = reason;
        LastRoundWinner = winner;
        _players[winner].RoundsWon++;
        Events.RoundEnded.Add(new RoundEndedEvent(Round, winner, reason, _players[0].RoundsWon, _players[1].RoundsWon, RoundTick));
        if (_players[winner].RoundsWon >= RoundsToWin)
        {
            Winner = winner;
            Phase = MatchPhase.MatchOver;
            Events.MatchEnded.Add(new MatchEndedEvent(winner, _players[0].RoundsWon, _players[1].RoundsWon));
        }
        else
        {
            Phase = MatchPhase.Intermission;
            IntermissionTicksLeft = Data.Map.IntermissionTicks;
        }
    }

    /// <summary>Why the most recently finished round ended.</summary>
    public RoundEndReason LastRoundEndReason => _roundEndReason;
}
