using Godot;
using LaneWars.Sim;

namespace LaneWars.Game;

/// <summary>
/// The two player powers of docs/GAME_DESIGN.md 9.4 and 9.6: demolishing an own building and
/// the Last Resort strike. <b>This file is the only place that talks to the simulation about
/// them.</b> The HUD, the placement controller, the view and the playtest bot only call what is
/// here, so wiring the real commands is a change to this file and to the event loop in
/// MatchView.HandleEvents (which calls ShowDemolished / ShowLastResortCalled / ShowLastResortStruck).
///
/// Until the simulation has the commands, <see cref="Wired"/> is false: the buttons are shown
/// but refuse with "not available yet". The switch --preview-powers makes them work on the
/// client only (nothing in the match changes: no unit dies, no building goes), to look at the
/// targeting circle, the warning ring and the strike effect and to drive them with the bot.
/// </summary>
public static class SimPowers
{
    /// <summary>Set to true when the bodies below call the simulation (DemolishBuilding, UseLastResort, CanUseLastResort, the refund query, charges and cooldown).</summary>
    public static readonly bool Wired = false;

    /// <summary>Client-side stand-in (--preview-powers).</summary>
    public static bool Preview;

    public static bool Usable => Wired || Preview;

    // ---- stand-in values and state; the wired version reads all of this from the match
    private const int PreviewCharges = 2;
    private const int PreviewCooldownTicks = 30 * SimTime.TicksPerSecond;
    private const int PreviewRadiusMm = 10_000;
    private const int PreviewWarningTicks = SimTime.TicksPerSecond;
    private static readonly int[] Used = new int[2];
    private static readonly int[] ReadyTick = new int[2];
    private static int _round = -1;

    /// <summary>The id of the building the stand-in demolished last (for the bot's check).</summary>
    public static int LastDemolished { get; private set; }

    private static void Sync(Match match)
    {
        if (match.Round == _round && match.Tick >= ReadyTick[0] - PreviewCooldownTicks) return;
        _round = match.Round;
        Used[0] = Used[1] = 0;
        ReadyTick[0] = ReadyTick[1] = 0;
    }

    /// <summary>Forget the stand-in state (new match).</summary>
    public static void Reset()
    {
        _round = -1;
        LastDemolished = 0;
    }

    // ------------------------------------------------------------------ demolish

    /// <summary>Whether a building has a demolish button at all (never the castle).</summary>
    public static bool DemolishOffered(Building b) => b.IsAlive && b.Def.Category != BuildingCategory.Castle;

    /// <summary>The gold the player gets back for demolishing the building now.</summary>
    public static int DemolishRefund(Match match, Building b)
    {
        // Stand-in for the simulation's refund query: half the price by health, three quarters while under construction.
        var price = b.Def.GoldCost;
        if (!b.IsComplete) return price * 3 / 4;
        return b.MaxHp > 0 ? (int)((long)price * b.Hp / b.MaxHp / 2) : 0;
    }

    public static CommandResult Demolish(MatchRunner runner, MatchView view, int player, int buildingId)
    {
        var match = runner.Match;
        if (!match.Buildings.TryGet(buildingId, out var b)) return CommandResult.UnknownBuilding;
        if (b.Player != player) return CommandResult.NotYourBuilding;
        if (match.Phase != MatchPhase.Playing) return CommandResult.RoundNotRunning;
        if (!Usable) return CommandResult.UnknownCommand;
        // Wired: return runner.Submit(new DemolishBuildingCommand(player, buildingId)); the view removes it on BuildingDemolished.
        LastDemolished = buildingId;
        view.ShowDemolished(buildingId, player, DemolishRefund(match, b), remove: false);
        return CommandResult.Ok;
    }

    // ------------------------------------------------------------------ last resort

    public static int MaxCharges(Match match) => PreviewCharges;

    public static int Charges(Match match, int player)
    {
        Sync(match);
        return Usable ? PreviewCharges - Used[player] : 0;
    }

    public static int CooldownTicks(Match match) => PreviewCooldownTicks;

    public static int CooldownTicksLeft(Match match, int player)
    {
        Sync(match);
        return Mathf.Max(0, ReadyTick[player] - match.Tick);
    }

    public static int RadiusMm(Match match) => PreviewRadiusMm;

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

    /// <summary>Whether the strike may be called on this point now; the reason as a text key if not.</summary>
    public static bool CanTarget(Match match, int player, Vector3 point, out string reason)
    {
        reason = "";
        if (!Usable) reason = "power.unavailable";
        else if (match.Phase != MatchPhase.Playing) reason = "reason.RoundNotRunning";
        else if (Charges(match, player) <= 0) reason = "power.no.charges";
        else if (CooldownTicksLeft(match, player) > 0) reason = "power.cooling";
        else if (!ZoneRect(match, player).HasPoint(new Vector2(point.X, point.Z))) reason = "power.outside";
        return reason.Length == 0;
    }

    public static bool UseLastResort(MatchRunner runner, MatchView view, int player, Vector3 point, out string reason)
    {
        var match = runner.Match;
        if (!CanTarget(match, player, point, out reason)) return false;
        // Wired: runner.Submit(new UseLastResortCommand(player, xMm, yMm)); the view shows it on LastResortCalled / LastResortStruck.
        Used[player]++;
        ReadyTick[player] = match.Tick + PreviewCooldownTicks;
        view.ShowLastResortCalled(player, point, PreviewRadiusMm * 0.001f, PreviewWarningTicks * MatchRunner.TickSeconds, standIn: true);
        return true;
    }
}
