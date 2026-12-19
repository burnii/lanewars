using Godot;
using LaneWars.Sim;
using LaneWars.Ui;

namespace LaneWars.Game;

/// <summary>
/// The small standing markers above the viewing player's buildings that make the supply chain
/// readable without selecting anything: "+20%" on a military building that gets bread, "needs
/// a Farm" on a Mill without one, "add a Mill" on a Farm nothing draws from. Worked out a few
/// times per second from the match state (Supply.cs); the texts are in config/text.json "tag.*".
/// </summary>
public sealed partial class MatchView
{
    /// <summary>Beyond this camera distance the markers are left out: the overview stays clean.</summary>
    private const float TagMaxDistance = 95f;
    private static readonly Color TagGood = new("8fe88a");
    private static readonly Color TagBad = new("ff8d7a");
    private static readonly Color TagHint = new("ffd98a");

    private void SyncTags(Match match)
    {
        foreach (var slot in _buildings.Values)
        {
            slot.Tag = "";
            var b = slot.Sim;
            if (b.Player != ViewPlayer || !b.IsAlive || !b.IsComplete) continue;
            var def = b.Def;
            if (def.Link != null && !b.IsLinked)
            {
                var supplier = Supply.Supplier(match, b.Player, def.Link, b.X, b.Y, out var inRange, b.Id);
                if (supplier == null || !inRange) Set(slot, Loc.T("tag.needs", def.Link.Requires.Name), TagBad);
                else if (supplier.IsComplete) Set(slot, Loc.T("tag.unsupplied", supplier.Def.Name), TagBad);
                continue;
            }
            if (def.Aura != null && b.IsWorking && Supply.Covered(match, b.Player, def.Aura, b.X, b.Y) == 0)
            {
                Set(slot, Loc.T("tag.aura.empty"), TagHint);
                continue;
            }
            if (Supply.Next(match.Data, def) is { } next && Supply.Consumers(match, b) == 0)
            {
                Set(slot, Loc.T("tag.next", next.Name), TagHint);
                continue;
            }
            if (def.Spawns != null && b.IsBoosted
                && Supply.Booster(match, b.Player, def, b.X, b.Y, out var working) is { } booster && working)
                Set(slot, Loc.T("tag.boost", booster.Def.Aura!.SpawnSpeedPct - 100), TagGood);
        }
    }

    private static void Set(BuildingSlot slot, string text, Color color)
    {
        slot.Tag = text;
        slot.TagColor = color;
    }

    /// <summary>The marker shown above a building right now ("" for none); for the playtest bot.</summary>
    public string TagOf(int buildingId) => _buildings.TryGetValue(buildingId, out var slot) ? slot.Tag : "";
}
