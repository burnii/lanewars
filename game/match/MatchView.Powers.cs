using System.Collections.Generic;
using Godot;
using LaneWars.Sim;

namespace LaneWars.Game;

/// <summary>
/// How demolishing and the Last Resort strike are shown. The three Show… methods are what the
/// simulation's events BuildingDemolished, LastResortCalled and LastResortStruck have to call
/// (from HandleEvents) once they exist; until then only SimPowers' stand-in calls them.
/// </summary>
public sealed partial class MatchView
{
    /// <summary>A strike that was called and has not struck yet: a warning ring for both sides.</summary>
    public sealed class PendingStrike
    {
        public int Player;
        public Vector3 Centre;
        public float Radius, Age, Warning;
        public bool StandIn;
    }

    /// <summary>The warnings on the ground; PlacementController draws them with the other ground marks.</summary>
    public readonly List<PendingStrike> Strikes = new();

    /// <summary>Screen shake of a strike, in metres at the default zoom, and its length.</summary>
    private const float StrikeShake = 0.9f;
    private const float StrikeShakeSeconds = 0.55f;

    /// <summary>
    /// An own building taken down by its owner: it is gone at once with a puff and the refund
    /// rising from it. No ruin and no debris; those are for buildings the enemy destroyed.
    /// </summary>
    public void ShowDemolished(int buildingId, int player, int refund, bool remove = true)
    {
        if (!_buildings.TryGetValue(buildingId, out var slot)) return;
        var pos = slot.View.Position;
        if (remove)
        {
            _buildings.Remove(buildingId);
            slot.View.QueueFree();
        }
        if (Quiet) return;
        _presenter.Raise("building_demolished", pos, slot.DefId);
        if (player == ViewPlayer && refund > 0)
            Numbers.Add(-buildingId - 1_000_000, pos + new Vector3(0f, slot.Height * 0.6f, 0f), refund, NumberKind.Gold, _rig.Distance, follow: false);
    }

    public void ShowLastResortCalled(int player, Vector3 centre, float radius, double warningSeconds, bool standIn = false)
    {
        Strikes.Add(new PendingStrike { Player = player, Centre = centre, Radius = radius, Warning = Mathf.Max((float)warningSeconds, 0.05f), StandIn = standIn });
        if (!Quiet && _match != null) _presenter.Raise("last_resort_called", centre, _match.Players[player].Race.Id);
    }

    public void ShowLastResortStruck(int player, Vector3 centre, float radius)
    {
        for (var i = Strikes.Count - 1; i >= 0; i--)
            if (Strikes[i].Player == player && Strikes[i].Centre.DistanceSquaredTo(centre) < 1f) Strikes.RemoveAt(i);
        if (Quiet || _match == null) return;
        _presenter.Raise("last_resort_struck", centre, _match.Players[player].Race.Id);
        _rig.Shake(StrikeShake, StrikeShakeSeconds);
    }

    private void UpdatePowers(float gameDt)
    {
        for (var i = Strikes.Count - 1; i >= 0; i--)
        {
            var s = Strikes[i];
            s.Age += gameDt;
            if (s.Age < s.Warning) continue;
            // The stand-in strikes by itself; a real one is taken away by its event, or here if that never comes.
            if (s.StandIn) ShowLastResortStruck(s.Player, s.Centre, s.Radius);
            else if (s.Age > s.Warning + 1.5f) Strikes.RemoveAt(i);
        }
    }
}
