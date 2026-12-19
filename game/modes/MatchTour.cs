using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using LaneWars.App;
using LaneWars.Cameras;
using LaneWars.Game;
using LaneWars.Sim;

namespace LaneWars.Modes;

/// <summary>
/// <c>--shots=&lt;dir&gt;</c>: plays a real AI-against-AI match in the client and saves pictures at
/// set moments (start screen, round banner, early, first clash, mid fight, the HUD's panels, late
/// game, a castle falling, round end, end screen). Between moments the match runs fast; before
/// every picture it runs at normal speed for a moment so effects, numbers and bars are on screen.
/// A moment the match never reaches is reported and skipped. Names are stable: add at the end.
/// </summary>
public sealed partial class MatchTour : Node
{
    private sealed record Moment(string Name, Func<Match, bool> Due, Func<Match, Task> Shoot)
    {
        public bool Done;
    }

    private GameMode _game = null!;
    private Main _main = null!;
    private string _dir = "";
    private float _fast = 12f;
    private bool _roundEnded;
    private int _lastRound;

    public override void _Ready()
    {
        Name = "MatchTour";
        _game = GetParent<GameMode>();
        _main = Main.Instance;
        _game.ScriptOwnsExit = true;
        _ = Run();
    }

    private StrategyCamera Rig => _main.Rig;
    private static double RoundSeconds(Match m) => m.RoundTick * MatchRunner.TickSeconds;

    private async Task Save(string name, int settle = 3)
    {
        await Screenshot.Frames(this, settle);
        await Screenshot.Save(this, $"{_dir}/{name}.png");
    }

    /// <summary>Normal speed for a moment, so what is on screen is what a player would see.</summary>
    private async Task Slow(double seconds = 1.6)
    {
        _game.Runner.Speed = 1f;
        await Screenshot.Seconds(this, seconds);
    }

    private async Task Run()
    {
        _dir = _main.Args.GetString("shots", Screenshot.DefaultOutput("shots/match")).TrimEnd('/', '\\');
        _fast = _main.Args.GetFloat("speed", 12f);
        await Screenshot.Frames(this, 12);
        await Save("m01_start_screen");

        _game.StartMatch(_game.SetupFromArgs());
        var runner = _game.Runner;
        runner.Speed = 1f;
        _game.View!.RoundEnded += _ => _roundEnded = true;
        await Screenshot.Seconds(this, 1.2);
        await Save("m02_round_banner");

        var moments = new List<Moment>
        {
            new("early", m => RoundSeconds(m) >= 50, Early),
            new("first clash", m => FindFight(m, out _), Clash),
            new("hud panels", m => RoundSeconds(m) >= 110, HudPanels),
            new("mid game", m => RoundSeconds(m) >= 240, Mid),
            new("late game", m => RoundSeconds(m) >= 480 || m.Units.Count >= 90, Late),
            new("castle falling", CastleInDanger, CastleFalls),
        };

        var started = Time.GetTicksMsec();
        var limitMs = (ulong)(_main.Args.GetFloat("duration", 600f) * 1000f);
        runner.Speed = _fast;
        while (_game.Current == GameMode.Stage.Match)
        {
            await Screenshot.Frames(this, 1);
            if (!runner.Running) break;
            var match = runner.Match;
            if (match.Round != _lastRound)
            {
                _lastRound = match.Round;
                _roundEnded = false;
            }
            if (Time.GetTicksMsec() - started > limitMs)
            {
                GD.PushWarning($"[shots] stopped after {limitMs / 1000} s of real time (--duration); the match was not over");
                break;
            }
            if (match.Phase != MatchPhase.Playing) continue;
            foreach (var moment in moments)
            {
                if (moment.Done || !moment.Due(match)) continue;
                moment.Done = true;
                GD.Print($"[shots] {moment.Name}: round {match.Round}, {RoundSeconds(match):0} s, {match.Units.Count} units");
                await moment.Shoot(match);
                _main.Ui.HudVisible = true;
                Rig.Snap(Rig.ShotCentre);
                runner.Speed = _fast;
                break;
            }
        }

        if (_game.Current == GameMode.Stage.Over)
        {
            await Screenshot.Seconds(this, 0.6);
            await Save("m30_end_screen");
        }
        foreach (var moment in moments)
            if (!moment.Done) GD.Print($"[shots] not reached in this match: {moment.Name}");
        GD.Print($"[shots] done: {_dir}  (verify: {_game.VerifyRuns} rounds compared, {_game.VerifyFailures} different)");
        if (!_main.Args.Has("stay")) _main.Quit(_game.VerifyFailures > 0 ? 1 : 0);
    }

    // ------------------------------------------------------------------ what to look at

    /// <summary>A unit that is fighting another unit, preferring the thick of it (most units around).</summary>
    private static bool FindFight(Match match, out Vector3 where)
    {
        where = default;
        var best = -1;
        foreach (var unit in match.Units)
        {
            if (unit.Action != UnitAction.Attacking || !match.Units.TryGet(unit.TargetId, out _)) continue;
            var near = 0;
            foreach (var other in match.Units)
                if (Math.Abs(other.X - unit.X) < 6000 && Math.Abs(other.Y - unit.Y) < 6000) near++;
            if (near <= best) continue;
            best = near;
            where = MatchView.W(unit.X, unit.Y);
        }
        return best >= 0;
    }

    private Vector3 FightOrCentre(Match match) => FindFight(match, out var p) ? p : _main.Battlefield.Layout.CentreWorld;

    private static bool CastleInDanger(Match match)
    {
        foreach (var player in match.Players)
            if (player.Castle is { } castle && castle.Hp * 100 < castle.MaxHp * 14) return true;
        return false;
    }

    // ------------------------------------------------------------------ the moments

    private async Task Early(Match match)
    {
        await Slow();
        Rig.Snap(Rig.ShotOverview);
        await Save("m03_early_overview");
        Rig.Snap(Rig.ShotBase(0));
        await Save("m04_early_base_p0");
        Rig.Snap(Rig.ShotBase(1));
        await Save("m05_early_base_p1");
    }

    private async Task Clash(Match match)
    {
        Rig.Snap(new CameraShot(FightOrCentre(match), 30f));
        await Slow(1.2);
        Rig.Snap(new CameraShot(FightOrCentre(match), 30f));
        await Save("m06_first_clash");
        await Screenshot.Seconds(this, 0.5);
        Rig.Snap(new CameraShot(FightOrCentre(match), 18f));
        await Save("m07_first_clash_closeup");
    }

    private async Task HudPanels(Match match)
    {
        var placement = _game.Placement!;
        var hud = _game.Hud;
        var me = placement.Player;
        await Slow(0.6);
        Rig.Snap(Rig.ShotBase(me));
        // Borrow the player's hands for the pictures; no order is given.
        placement.Enabled = true;
        await Screenshot.Frames(this, 2);

        var race = match.Players[me].Race;
        // A building in hand: the one that shows most of the hints (a supply link whose supplier
        // stands, else an aura, else the first military building). The AI may have spent the gold;
        // the preview is shown anyway, with the amber outline of "cannot pay yet".
        BuildingDef? pick = null;
        var rank = -1;
        foreach (var def in race.BuildMenu)
        {
            var supplied = false;
            if (def.Link != null)
                foreach (var b in match.Buildings)
                    if (b.Player == me && b.Def == def.Link.Requires) supplied = true;
            var r = supplied ? 3 : def.Aura != null ? 2 : def.Category == BuildingCategory.Military ? 1 : 0;
            if (placement.CanAfford(def) == CommandResult.Ok) r += 4;
            if (r > rank) { rank = r; pick = def; }
        }
        if (pick != null && placement.BeginPlacement(pick, evenIfUnaffordable: true) == CommandResult.Ok)
        {
            Vector3? near = null;
            if (pick.Link != null)
                foreach (var b in match.Buildings)
                    if (b.Player == me && b.Def == pick.Link.Requires) near = MatchView.W(b.X, b.Y);
            if (FreeSpot(match, me, pick, near, out var spot))
            {
                Rig.Snap(new CameraShot(spot, Rig.BaseDistance));
                placement.HoverWorld(spot);
            }
            await Screenshot.Seconds(this, 0.4);
            await Save("m08_placement_preview");
            // Onto the castle: the refused look.
            placement.HoverWorld(MatchView.W(match.Players[me].Castle!.X, match.Players[me].Castle!.Y));
            await Save("m09_placement_blocked");
            placement.Cancel();
            Rig.Snap(Rig.ShotBase(me));
        }

        if (race.BuildMenu.Count > 0)
        {
            BuildingDef card = race.BuildMenu[0];
            foreach (var def in race.BuildMenu)
                if (def.Spawns != null && def.Tier >= card.Tier) card = def;
            hud.ShowBuildCard(card);
            await Save("m10_build_card");
            hud.Card.HideCard();
        }

        Building? chosen = null;
        foreach (var b in match.Buildings)
        {
            if (b.Player != me || !b.IsComplete || b.Def.Category == BuildingCategory.Castle) continue;
            if (chosen == null || b.Def.Upgrades.Count > chosen.Def.Upgrades.Count) chosen = b;
        }
        if (chosen != null)
        {
            placement.Select(chosen.Id);
            Rig.Snap(new CameraShot(MatchView.W(chosen.X, chosen.Y), 34f));
            await Save("m11_selected_building");
            if (chosen.Def.Upgrades.Count > 0)
            {
                hud.ShowUpgradeCard(chosen.Def.Upgrades[0]);
                await Save("m12_upgrade_card");
                hud.Card.HideCard();
            }
            placement.Select(0);
        }
        placement.Enabled = false;

        _game.OpenPauseMenu();
        await Save("m13_pause_menu");
        _game.ClosePauseMenu();
        placement.Enabled = false;
    }

    /// <summary>A free place for a building near a point (the middle of the yard by default); free also when it cannot be paid.</summary>
    private static bool FreeSpot(Match match, int player, BuildingDef def, Vector3? near, out Vector3 spot)
    {
        var map = match.Data.Map;
        spot = default;
        var best = float.MaxValue;
        var middle = new Cell(map.ZoneCols / 2, map.ZoneRows / 2);
        var anchor = near ?? MatchView.W(map.FootprintCenterX(player, middle, 1), map.FootprintCenterY(middle, 1));
        for (var x = 0; x < map.ZoneCols; x++)
        for (var y = 0; y < map.ZoneRows; y++)
        {
            var cell = new Cell(x, y);
            if (match.CanPlace(player, def, cell) is not (CommandResult.Ok or CommandResult.NotEnoughGold or CommandResult.NotEnoughSpecialResource)) continue;
            var here = MatchView.W(map.FootprintCenterX(player, cell, def.FootprintW), map.FootprintCenterY(cell, def.FootprintH));
            var d = here.DistanceSquaredTo(anchor);
            // Not on top of the supplier itself: a little away shows the link line.
            if (near != null && d < 9f) continue;
            if (d >= best) continue;
            best = d;
            spot = here;
        }
        return best < float.MaxValue;
    }

    private async Task Mid(Match match)
    {
        await Slow();
        Rig.Snap(Rig.ShotOverview);
        await Save("m14_mid_overview");
        Rig.Snap(Rig.ShotCentre);
        await Save("m15_mid_default_view");
        Rig.Snap(new CameraShot(FightOrCentre(match), 34f));
        await Screenshot.Seconds(this, 0.4);
        await Save("m16_mid_fight");
        Rig.Snap(new CameraShot(FightOrCentre(match), 17f));
        await Screenshot.Seconds(this, 0.4);
        await Save("m17_mid_fight_closeup");
        Rig.Snap(Rig.ShotBase(0));
        await Save("m18_mid_base_p0");
        Rig.Snap(Rig.ShotBase(1));
        await Save("m19_mid_base_p1");
    }

    private async Task Late(Match match)
    {
        await Slow();
        Rig.Snap(Rig.ShotOverview);
        await Save("m20_late_overview");
        Rig.Snap(new CameraShot(FightOrCentre(match), 40f));
        await Screenshot.Seconds(this, 0.4);
        await Save("m21_late_fight");
        Rig.Snap(new CameraShot(FightOrCentre(match), 20f));
        await Screenshot.Seconds(this, 0.4);
        await Save("m22_late_fight_closeup");
        _main.Ui.HudVisible = false;
        Rig.Snap(new CameraShot(FightOrCentre(match), 26f, 24f, 36f));
        await Save("m23_late_cinematic");
        _main.Ui.HudVisible = true;
    }

    private async Task CastleFalls(Match match)
    {
        Building? castle = null;
        foreach (var player in match.Players)
            if (player.Castle is { } c && (castle == null || c.Hp * castle.MaxHp < castle.Hp * c.MaxHp)) castle = c;
        if (castle == null) return;
        var where = MatchView.W(castle.X, castle.Y);
        var towardsLane = castle.Player == 0 ? 4f : -4f;
        Rig.Snap(new CameraShot(where + new Vector3(towardsLane, 0f, 0f), 34f));
        await Slow(1.0);
        await Save("m24_castle_under_attack");

        // Stay with it until it falls (at a faster clock if the siege drags on).
        var waited = 0.0;
        while (!_roundEnded && _game.Current == GameMode.Stage.Match && waited < 90.0)
        {
            await Screenshot.Frames(this, 1);
            waited += GetProcessDeltaTime();
            _game.Runner.Speed = castle.Hp * 100 < castle.MaxHp * 4 ? 1f : 4f;
        }
        _game.Runner.Speed = 1f;
        await Screenshot.Seconds(this, 0.35);
        await Save("m25_castle_destroyed", 1);
        await Screenshot.Seconds(this, 1.3);
        await Save("m26_round_end_banner", 1);
        Rig.Snap(Rig.ShotOverview);
        await Save("m27_round_end_overview");
    }
}
