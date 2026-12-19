using Godot;
using LaneWars.Sim;

namespace LaneWars.Game;

/// <summary>
/// The two player powers of docs/GAME_DESIGN.md 9.4 and 9.6: demolishing an own building and
/// the Last Resort strike. <b>This file is the only place that talks to the simulation about
/// them.</b> The HUD, the placement controller and the playtest bot only call what is here;
/// what the player sees comes from the simulation's events (MatchView.HandleEvents calls
/// ShowDemolished / ShowLastResortCalled / ShowLastResortStruck in MatchView.Powers.cs), so the
/// opponent's and the AI's use looks the same as the player's own.
/// </summary>
public static class SimPowers
{
    /// <summary>The bodies below call the simulation (they were stand-ins until it had the commands).</summary>
    public static readonly bool Wired = true;

    /// <summary>Kept so that the old switch --preview-powers still parses; it changes nothing any more.</summary>
    public static bool Preview;

    public static bool Usable => Wired;

    /// <summary>Nothing to forget: all state is in the match.</summary>
    public static void Reset() { }

    // ------------------------------------------------------------------ demolish

    /// <summary>Whether a building has a demolish button at all (never the castle).</summary>
    public static bool DemolishOffered(Building b) => b.IsAlive && b.Def.Category != BuildingCategory.Castle;

    /// <summary>The gold the player gets back for demolishing the building now.</summary>
    public static int DemolishRefund(Match match, Building b) => match.GetDemolishRefund(b.Id);

    /// <summary>The building is gone in the next tick; the view removes it on BuildingDemolished.</summary>
    public static CommandResult Demolish(MatchRunner runner, int player, int buildingId)
        => runner.Submit(new DemolishBuildingCommand(player, buildingId));

    // ------------------------------------------------------------------ last resort

    /// <summary>0 means the power is switched off in map.json; the HUD hides the button then.</summary>
    public static int MaxCharges(Match match) => match.Data.Map.LastResort.Charges;

    public static int Charges(Match match, int player) => match.Players[player].LastResortCharges;

    public static int CooldownTicks(Match match) => match.Data.Map.LastResort.CooldownTicks;

    public static int CooldownTicksLeft(Match match, int player) => match.Players[player].LastResortCooldownTicks;

    public static int RadiusMm(Match match) => match.Data.Map.LastResort.RadiusMm;

    /// <summary>The name of the player's power: from races.json, else from text.json, else the id.</summary>
    public static string Name(RaceDef race)
        => race.LastResortName.Length > 0 ? race.LastResortName : Ui.Loc.Named("power", race.Id);

    /// <summary>The player's build zone on the ground, in metres (X along the lane, Y = world Z).</summary>
    public static Rect2 ZoneRect(Match match, int player)
    {
        var map = match.Data.Map;
        var cell = map.CellSizeMm * 0.001f;
        var a = MatchView.W(map.FootprintCenterX(player, new Cell(0, 0), 1), map.FootprintCenterY(new Cell(0, 0), 1));
        var b = MatchView.W(map.FootprintCenterX(player, new Cell(map.ZoneCols - 1, map.ZoneRows - 1), 1), map.FootprintCenterY(new Cell(map.ZoneCols - 1, map.ZoneRows - 1), 1));
        var min = new Vector2(Mathf.Min(a.X, b.X) - cell / 2f, Mathf.Min(a.Z, b.Z) - cell / 2f);
        var max = new Vector2(Mathf.Max(a.X, b.X) + cell / 2f, Mathf.Max(a.Z, b.Z) + cell / 2f);
        return new Rect2(min, max - min);
    }

    private static (int X, int Y) Mm(Vector3 point) => (Mathf.RoundToInt(point.X * 1000f), Mathf.RoundToInt(point.Z * 1000f));

    private static string ReasonKey(CommandResult result) => result switch
    {
        CommandResult.Ok => "",
        CommandResult.LastResortNoCharges => "power.no.charges",
        CommandResult.LastResortOnCooldown => "power.cooling",
        CommandResult.LastResortOutsideOwnZone => "power.outside",
        _ => "reason." + result,
    };

    /// <summary>Whether the strike may be called on this point now; the reason as a text key if not.</summary>
    public static bool CanTarget(Match match, int player, Vector3 point, out string reason)
    {
        var (x, y) = Mm(point);
        reason = ReasonKey(match.CanUseLastResort(player, x, y));
        return reason.Length == 0;
    }

    /// <summary>Calls the strike; the warning ring and the strike itself follow from the simulation's events.</summary>
    public static bool UseLastResort(MatchRunner runner, int player, Vector3 point, out string reason)
    {
        var (x, y) = Mm(point);
        reason = ReasonKey(runner.Submit(new UseLastResortCommand(player, x, y)));
        return reason.Length == 0;
    }
}
