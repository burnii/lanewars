using LaneWars.Sim;
using static LaneWars.Sim.Tests.MatchExtensions;

namespace LaneWars.Sim.Tests;

public class RoundTests
{
    /// <summary>Ends the running round by destroying the loser's castle, and returns that tick's events.</summary>
    private static EventLog WinRound(Match match, int winner)
    {
        var castle = match.Players[1 - winner].Castle;
        match.Debug.Damage(castle.Id, castle.Hp);
        return new EventLog().Run(match, 1);
    }

    private static void SkipIntermission(Match match) => match.RunUntil(() => match.Phase != MatchPhase.Intermission, match.Data.Map.IntermissionTicks + 1);

    [Fact]
    public void A_new_match_starts_round_one_with_two_castles_and_says_so()
    {
        var match = NewMatch();
        Assert.Equal(MatchPhase.Playing, match.Phase);
        Assert.Equal(1, match.Round);
        Assert.Equal(0, match.Tick);
        Assert.Equal(-1, match.Winner);
        Assert.Equal(2, match.RoundsToWin); // best of three
        Assert.Equal(2, match.Buildings.Count);
        Assert.Empty(match.Units);

        // The events of the set-up can be read before the first step.
        Assert.Equal(new RoundStartedEvent(1), match.Events.RoundStarted[0]);
        Assert.Equal(2, match.Events.BuildingPlaced.Count);
        Assert.Equal(2, match.Events.BuildingCompleted.Count);
        for (int p = 0; p < 2; p++)
        {
            var castle = match.Players[p].Castle;
            Assert.Equal(BuildingCategory.Castle, castle.Def.Category);
            Assert.Equal(p, castle.Player);
            Assert.True(castle.IsComplete);
            Assert.Equal(castle.Def.Hp, castle.Hp);
            Assert.Equal(match.Data.Map.CastleCell, castle.Cell);
        }
    }

    [Fact]
    public void Destroying_the_enemy_castle_wins_the_round()
    {
        var match = NewMatch(TestData.WithoutCastleAttack());
        var castle = match.Players[1].Castle;
        var militia = match.Spawn(0, "militia", castle.X - castle.HalfWidth - 600, castle.Y);
        match.Debug.Damage(castle.Id, castle.Hp - 1);
        var log = new EventLog().RunUntil(match, () => match.Phase != MatchPhase.Playing, 5 * Tps);

        Assert.False(castle.IsAlive);
        var destroyed = Assert.Single(log.BuildingDestroyed).E;
        Assert.Equal(castle.Id, destroyed.BuildingId);
        Assert.Equal(militia.Id, destroyed.KillerId);
        var ended = Assert.Single(log.RoundEnded).E;
        Assert.Equal(new RoundEndedEvent(1, 0, RoundEndReason.CastleDestroyed, 1, 0, match.RoundTick), ended);
        Assert.Equal(log.BuildingDestroyed[0].Tick, log.RoundEnded[0].Tick);
        Assert.Equal(MatchPhase.Intermission, match.Phase);
        Assert.Equal(0, match.LastRoundWinner);
        Assert.Equal(RoundEndReason.CastleDestroyed, match.LastRoundEndReason);
        Assert.Equal(1, match.Players[0].RoundsWon);
        Assert.Equal(0, match.Players[1].RoundsWon);
        Assert.Equal(-1, match.Winner);
        Assert.Empty(log.MatchEnded);
        Assert.Same(castle, match.Players[1].Castle); // still readable for the end-of-round screen
    }

    [Fact]
    public void The_battlefield_is_frozen_between_rounds_and_takes_no_commands()
    {
        var match = NewMatch(TestData.WithoutCastleAttack());
        var (x, y) = match.LaneCentre();
        var unit = match.Spawn(0, "militia", x, y);
        match.Run(5);
        WinRound(match, 0);
        Assert.Equal(match.Data.Map.IntermissionTicks, match.IntermissionTicksLeft);
        int tick = match.Tick, roundTick = match.RoundTick, ux = unit.X, gold = match.Players[0].Gold;

        Assert.Equal(CommandResult.RoundNotRunning, match.Enqueue(new PlaceBuildingCommand(0, "barracks", new Cell(8, 0))));
        Assert.Equal(CommandResult.RoundNotRunning, match.CanPlace(0, "barracks", new Cell(8, 0)));
        match.Run(match.Data.Map.IntermissionTicks - 1);
        Assert.Equal(MatchPhase.Intermission, match.Phase);
        Assert.Equal(1, match.IntermissionTicksLeft);
        Assert.Equal(tick + match.Data.Map.IntermissionTicks - 1, match.Tick);
        Assert.Equal(roundTick, match.RoundTick);
        Assert.Equal(ux, unit.X);
        Assert.Equal(gold, match.Players[0].Gold);
        Assert.Equal(1, match.Round);
    }

    [Fact]
    public void The_next_round_starts_from_scratch_but_keeps_the_score()
    {
        var match = NewMatch(TestData.WithoutCastleAttack());
        match.Debug.AddGold(0, 2000);
        match.Debug.AddSpecial(0, 9);
        var barracks = match.Place(0, "barracks", 8, 0);
        match.Place(0, "quarry", 10, 0);
        match.Enqueue(new UpgradeBuildingCommand(0, barracks.Id, "tempered_spears"));
        match.Step();
        match.Debug.FinishUpgrades();
        match.Run(barracks.Def.SpawnIntervalTicks + 5);
        Assert.NotEmpty(match.Units);
        var spears = match.Data.GetUpgrade("tempered_spears");
        Assert.Equal(1, match.Players[0].GetUpgradeLevel(spears));
        int highestId = Math.Max(match.Units[^1].Id, match.Buildings[^1].Id);
        var oldCastle = match.Players[0].Castle;

        WinRound(match, 1);
        var log = new EventLog().RunUntil(match, () => match.Phase == MatchPhase.Playing, match.Data.Map.IntermissionTicks + 1);
        Assert.Equal(new RoundStartedEvent(2), Assert.Single(log.RoundStarted).E);
        Assert.Equal(2, match.Round);
        Assert.Equal(0, match.RoundTick);
        Assert.Empty(match.Units);
        Assert.Empty(match.Projectiles);
        Assert.Equal(2, match.Buildings.Count);
        Assert.Equal(2, log.BuildingPlaced.Count);
        foreach (var p in match.Players)
        {
            Assert.Equal(200, p.Gold);
            Assert.Equal(10, p.Income);
            Assert.Equal(0, p.Special);
            Assert.Equal(0, p.SpecialCap);
            Assert.Equal(0, p.GetUpgradeLevel(spears));
            Assert.Equal(0, p.Stats.GoldSpent);
            Assert.Equal(0, p.Stats.UnitsSpawned);
            Assert.True(p.Castle.IsAlive);
            Assert.Equal(p.Castle.Def.Hp, p.Castle.Hp);
            Assert.True(p.Castle.Id > highestId, "ids are never reused, also not across rounds");
        }
        Assert.NotSame(oldCastle, match.Players[0].Castle);
        Assert.Equal(0, match.Players[0].RoundsWon);
        Assert.Equal(1, match.Players[1].RoundsWon);

        // New units of the new round are back to their plain stats.
        var militia = match.Spawn(0, "militia", 60000, 12000);
        var target = match.Spawn(1, "dummy_heavy", 61300, 12000);
        var fight = new EventLog().RunUntil(match, () => target.Hp < target.MaxHp, 5 * Tps);
        Assert.Equal(militia.Def.Attack!.Damage, fight.DamageDealt[0].E.Amount);
    }

    [Fact]
    public void Two_round_wins_take_the_match()
    {
        var match = NewMatch();
        WinRound(match, 1);
        SkipIntermission(match);
        var log = WinRound(match, 1);
        Assert.Equal(MatchPhase.MatchOver, match.Phase);
        Assert.Equal(1, match.Winner);
        Assert.Equal(new RoundEndedEvent(2, 1, RoundEndReason.CastleDestroyed, 0, 2, match.RoundTick), Assert.Single(log.RoundEnded).E);
        Assert.Equal(new MatchEndedEvent(1, 0, 2), Assert.Single(log.MatchEnded).E);

        // A finished match stays as it is.
        int tick = match.Tick;
        ulong checksum = match.Checksum();
        match.Run(50);
        Assert.Equal(tick, match.Tick);
        Assert.Equal(checksum, match.Checksum());
        Assert.Equal(0, match.Events.MatchEnded.Count);
        Assert.Equal(CommandResult.RoundNotRunning, match.Enqueue(new PlaceBuildingCommand(0, "barracks", new Cell(8, 0))));
    }

    [Fact]
    public void At_one_all_the_third_round_decides()
    {
        var match = NewMatch();
        WinRound(match, 0);
        SkipIntermission(match);
        WinRound(match, 1);
        Assert.Equal(MatchPhase.Intermission, match.Phase);
        Assert.Equal(-1, match.Winner);
        SkipIntermission(match);
        Assert.Equal(3, match.Round);
        var log = WinRound(match, 0);
        Assert.Equal(MatchPhase.MatchOver, match.Phase);
        Assert.Equal(0, match.Winner);
        Assert.Equal(new MatchEndedEvent(0, 2, 1), Assert.Single(log.MatchEnded).E);
    }

    [Fact]
    public void The_number_of_rounds_to_win_can_be_set_per_match()
    {
        var match = NewMatch(roundsToWin: 1);
        Assert.Equal(1, match.RoundsToWin);
        WinRound(match, 0);
        Assert.Equal(MatchPhase.MatchOver, match.Phase);
        Assert.Equal(0, match.Winner);
        Assert.Throws<ArgumentException>(() => NewMatch(roundsToWin: 0));
    }

    [Fact]
    public void A_round_that_hits_the_time_limit_goes_to_the_healthier_castle()
    {
        var data = TestData.Patched(r => r["map.json"]["match"]!["roundTimeLimitMs"] = 5000);
        var match = NewMatch(data);
        match.Debug.Damage(match.Players[0].Castle.Id, 10);
        var log = new EventLog().Run(match, 5 * Tps - 1);
        Assert.Equal(MatchPhase.Playing, match.Phase);
        log.Run(match, 1);
        var ended = Assert.Single(log.RoundEnded).E;
        Assert.Equal(1, ended.Winner);
        Assert.Equal(RoundEndReason.TimeLimit, ended.Reason);
        Assert.Equal(5 * Tps, ended.RoundTicks);
        Assert.Equal(RoundEndReason.TimeLimit, match.LastRoundEndReason);
        Assert.True(match.Players[0].Castle.IsAlive); // nobody's castle fell
    }

    [Fact]
    public void The_real_time_limit_is_far_above_the_target_round_length()
    {
        int limit = TestData.Real.Map.RoundTimeLimitTicks;
        Assert.True(limit == 0 || limit >= 20 * 60 * Tps, "rounds should end by a castle falling, not by the clock");
    }
}
