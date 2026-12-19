using LaneWars.Sim;

namespace LaneWars.Sim.Tests;

/// <summary>Keeps the events of many ticks, because the match only holds those of the last one.</summary>
internal sealed class EventLog
{
    public readonly List<(int Tick, UnitSpawnedEvent E)> UnitSpawned = new();
    public readonly List<(int Tick, UnitDiedEvent E)> UnitDied = new();
    public readonly List<(int Tick, AttackStartedEvent E)> AttackStarted = new();
    public readonly List<(int Tick, DamageDealtEvent E)> DamageDealt = new();
    public readonly List<(int Tick, ProjectileFiredEvent E)> ProjectileFired = new();
    public readonly List<(int Tick, ProjectileHitEvent E)> ProjectileHit = new();
    public readonly List<(int Tick, HealedEvent E)> Healed = new();
    public readonly List<(int Tick, AbilityTriggeredEvent E)> AbilityTriggered = new();
    public readonly List<(int Tick, BuildingPlacedEvent E)> BuildingPlaced = new();
    public readonly List<(int Tick, BuildingCompletedEvent E)> BuildingCompleted = new();
    public readonly List<(int Tick, BuildingDestroyedEvent E)> BuildingDestroyed = new();
    public readonly List<(int Tick, BuildingStatusChangedEvent E)> BuildingStatusChanged = new();
    public readonly List<(int Tick, BuildingMaturedEvent E)> BuildingMatured = new();
    public readonly List<(int Tick, UpgradeStartedEvent E)> UpgradeStarted = new();
    public readonly List<(int Tick, UpgradeCompletedEvent E)> UpgradeCompleted = new();
    public readonly List<(int Tick, GoldTickEvent E)> GoldTick = new();
    public readonly List<(int Tick, BountyEvent E)> Bounty = new();
    public readonly List<(int Tick, ResourceProducedEvent E)> ResourceProduced = new();
    public readonly List<(int Tick, CommandRejectedEvent E)> CommandRejected = new();
    public readonly List<(int Tick, RoundStartedEvent E)> RoundStarted = new();
    public readonly List<(int Tick, RoundEndedEvent E)> RoundEnded = new();
    public readonly List<(int Tick, MatchEndedEvent E)> MatchEnded = new();
    public readonly List<(int Tick, BuildingDemolishedEvent E)> BuildingDemolished = new();
    public readonly List<(int Tick, LastResortCalledEvent E)> LastResortCalled = new();
    public readonly List<(int Tick, LastResortStruckEvent E)> LastResortStruck = new();

    /// <summary>Copies the events of the tick that was just stepped.</summary>
    public void Read(Match match)
    {
        var e = match.Events;
        int t = match.Tick;
        foreach (var x in e.UnitSpawned) UnitSpawned.Add((t, x));
        foreach (var x in e.UnitDied) UnitDied.Add((t, x));
        foreach (var x in e.AttackStarted) AttackStarted.Add((t, x));
        foreach (var x in e.DamageDealt) DamageDealt.Add((t, x));
        foreach (var x in e.ProjectileFired) ProjectileFired.Add((t, x));
        foreach (var x in e.ProjectileHit) ProjectileHit.Add((t, x));
        foreach (var x in e.Healed) Healed.Add((t, x));
        foreach (var x in e.AbilityTriggered) AbilityTriggered.Add((t, x));
        foreach (var x in e.BuildingPlaced) BuildingPlaced.Add((t, x));
        foreach (var x in e.BuildingCompleted) BuildingCompleted.Add((t, x));
        foreach (var x in e.BuildingDestroyed) BuildingDestroyed.Add((t, x));
        foreach (var x in e.BuildingStatusChanged) BuildingStatusChanged.Add((t, x));
        foreach (var x in e.BuildingMatured) BuildingMatured.Add((t, x));
        foreach (var x in e.UpgradeStarted) UpgradeStarted.Add((t, x));
        foreach (var x in e.UpgradeCompleted) UpgradeCompleted.Add((t, x));
        foreach (var x in e.GoldTick) GoldTick.Add((t, x));
        foreach (var x in e.Bounty) Bounty.Add((t, x));
        foreach (var x in e.ResourceProduced) ResourceProduced.Add((t, x));
        foreach (var x in e.CommandRejected) CommandRejected.Add((t, x));
        foreach (var x in e.RoundStarted) RoundStarted.Add((t, x));
        foreach (var x in e.RoundEnded) RoundEnded.Add((t, x));
        foreach (var x in e.MatchEnded) MatchEnded.Add((t, x));
        foreach (var x in e.BuildingDemolished) BuildingDemolished.Add((t, x));
        foreach (var x in e.LastResortCalled) LastResortCalled.Add((t, x));
        foreach (var x in e.LastResortStruck) LastResortStruck.Add((t, x));
    }

    /// <summary>Steps the match and records every tick's events.</summary>
    public EventLog Run(Match match, int ticks)
    {
        for (int i = 0; i < ticks; i++)
        {
            match.Step();
            Read(match);
        }
        return this;
    }

    public EventLog RunUntil(Match match, Func<bool> condition, int maxTicks)
    {
        for (int i = 0; i < maxTicks && !condition(); i++)
        {
            match.Step();
            Read(match);
        }
        Assert.True(condition(), $"Condition not reached within {maxTicks} ticks.");
        return this;
    }

    public static EventLog Of(Match match, int ticks) => new EventLog().Run(match, ticks);
}
