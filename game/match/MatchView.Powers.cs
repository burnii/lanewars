using System.Collections.Generic;
using Godot;
using LaneWars.Sim;

namespace LaneWars.Game;

/// <summary>
/// How demolishing and the Last Resort strike are shown. The three Show… methods are what the
/// simulation's events BuildingDemolished, LastResortCalled and LastResortStruck call (from
/// HandleEvents), for both players alike.
/// </summary>
public sealed partial class MatchView
{
    /// <summary>A strike that was called and has not struck yet: a warning ring for both sides.</summary>
    public sealed class PendingStrike
    {
        public int Player;
        public Vector3 Centre;
        public float Radius, Age, Warning;
    }

    /// <summary>The warnings on the ground; PlacementController draws them with the other ground marks.</summary>
    public readonly List<PendingStrike> Strikes = new();

    /// <summary>Screen shake of a strike, in metres at the default zoom, and its length.</summary>
    private const float StrikeShake = 0.9f;
    private const float StrikeShakeSeconds = 0.55f;
    /// <summary>The radius the strike effects in BuiltinEffects are built for; other radii scale them.</summary>
    private const float StrikeEffectRadius = 10f;

    /// <summary>Whether the view still shows this building (a ruin does not count).</summary>
    public bool HasBuilding(int buildingId) => _buildings.ContainsKey(buildingId);

    /// <summary>
    /// An own building taken down by its owner: it is gone at once with a puff and the refund
    /// rising from it. No ruin and no debris; those are for buildings the enemy destroyed.
    /// </summary>
    public void ShowDemolished(int buildingId, int player, int refund)
    {
        if (!_buildings.TryGetValue(buildingId, out var slot)) return;
        var pos = slot.View.Position;
        _buildings.Remove(buildingId);
        slot.View.QueueFree();
        if (Quiet) return;
        _presenter.Raise("building_demolished", pos, slot.DefId);
        if (player == ViewPlayer && refund > 0)
            Numbers.Add(-buildingId - 1_000_000, pos + new Vector3(0f, slot.Height * 0.6f, 0f), refund, NumberKind.Gold, _rig.Distance, follow: false);
    }

    /// <param name="effectId">The power's id from races.json (signal_fire, grove_wrath): the qualifier of the event table rows.</param>
    public void ShowLastResortCalled(int player, string effectId, Vector3 centre, float radius, double warningSeconds)
    {
        Strikes.Add(new PendingStrike { Player = player, Centre = centre, Radius = radius, Warning = Mathf.Max((float)warningSeconds, 0.05f) });
        if (!Quiet) _presenter.Raise("last_resort_called", centre, effectId);
    }

    public void ShowLastResortStruck(int player, string effectId, Vector3 centre, float radius)
    {
        for (var i = Strikes.Count - 1; i >= 0; i--)
            if (Strikes[i].Player == player && Strikes[i].Centre.DistanceSquaredTo(centre) < 1f) Strikes.RemoveAt(i);
        if (Quiet) return;
        _presenter.Raise("last_resort_struck", centre, effectId, scale: radius / StrikeEffectRadius);
        _rig.Shake(StrikeShake, StrikeShakeSeconds);
    }

    private void UpdatePowers(float gameDt)
    {
        for (var i = Strikes.Count - 1; i >= 0; i--)
        {
            var s = Strikes[i];
            s.Age += gameDt;
            if (s.Age < s.Warning) continue;
            // The strike's own event takes the ring away; this is only for one that never comes (round over).
            if (s.Age > s.Warning + 1.5f) Strikes.RemoveAt(i);
        }
    }
}
