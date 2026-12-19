using System;
using System.Collections.Generic;
using Godot;
using LaneWars.App;
using LaneWars.Cameras;
using LaneWars.Fx;
using LaneWars.Render;
using LaneWars.Sim;
using LaneWars.World;

namespace LaneWars.Game;

/// <summary>
/// Shows a running match: units, buildings, projectiles, bars, numbers, effects and sounds.
/// It only reads the simulation. Two entry points:
///   <see cref="OnStepped"/> after every tick  – reacts to the tick's events;
///   <see cref="_Process"/> every frame        – draws everything between the last two ticks.
/// An id the client has no model, sound or effect for is shown with a stand-in and logged once,
/// so new units, buildings, projectiles and abilities in the data never stop the game.
/// The file is split by subject: MatchView.Units.cs, .Buildings.cs, .Projectiles.cs, .Carts.cs.
/// </summary>
public sealed partial class MatchView : Node3D
{
    private MatchRunner _runner = null!;
    private Match? _match;
    private BattlefieldLayout _layout = null!;
    private EventPresenter _presenter = null!;
    private StrategyCamera _rig = null!;
    private GameData _data = null!;
    private readonly HashSet<string> _warned = new();
    private float _cellSize = 2f;

    public InstancedUnitRenderer Units { get; private set; } = null!;
    public WorldBars Bars { get; private set; } = null!;
    public FloatingNumbers Numbers { get; private set; } = null!;

    /// <summary>The side whose gold ticks, bounties and results are announced.</summary>
    public int ViewPlayer { get; set; }
    /// <summary>Living units per side, counted every frame.</summary>
    public int[] UnitCount { get; } = new int[2];
    /// <summary>Above this game speed effects, sounds and numbers are skipped (fast-forward).</summary>
    public float QuietAboveSpeed = 4.5f;

    /// <summary>The player's order was refused when it was applied (rare: something changed in the same tick).</summary>
    public event Action<CommandResult>? CommandRejected;
    public event Action<RoundStartedEvent>? RoundStarted;
    public event Action<RoundEndedEvent>? RoundEnded;
    public event Action<MatchEndedEvent>? MatchEnded;

    private bool Quiet => _runner.Speed > QuietAboveSpeed;

    public void Setup(MatchRunner runner, BattlefieldLayout layout, EventPresenter presenter, StrategyCamera rig, Control numbersParent)
    {
        Name = "MatchView";
        _runner = runner;
        _layout = layout;
        _presenter = presenter;
        _rig = rig;
        QuietAboveSpeed = ClientConfig.Num(ClientConfig.Section("match"), "quiet_above_speed", QuietAboveSpeed);

        Units = new InstancedUnitRenderer { Name = "Units" };
        AddChild(Units);
        Bars = new WorldBars();
        AddChild(Bars);
        Numbers = new FloatingNumbers();
        numbersParent.AddChild(Numbers);
        numbersParent.MoveChild(Numbers, 0);
        Numbers.SetCamera(rig.Camera);
        _cartRoot = new Node3D { Name = "Carts" };
        AddChild(_cartRoot);
        _shotRoot = new Node3D { Name = "Projectiles" };
        AddChild(_shotRoot);
        _buildingRoot = new Node3D { Name = "Buildings" };
        AddChild(_buildingRoot);

        runner.Started += OnStarted;
        runner.Stepped += OnStepped;
    }

    public override void _ExitTree()
    {
        if (_runner != null)
        {
            _runner.Started -= OnStarted;
            _runner.Stepped -= OnStepped;
        }
        if (IsInstanceValid(Numbers)) Numbers.QueueFree();
    }

    /// <summary>Simulation millimetres to a point on the ground.</summary>
    public static Vector3 W(int xMm, int yMm) => new(xMm * 0.001f, 0f, yMm * 0.001f);

    private void WarnOnce(string what)
    {
        if (_warned.Add(what)) GD.Print($"[match] {what}");
    }

    private string AttackTypeId(int index) => index >= 0 && index < _data.Combat.AttackTypes.Count ? _data.Combat.AttackTypes[index] : "";
    private string ArmorTypeId(int index) => index >= 0 && index < _data.Combat.ArmorTypes.Count ? _data.Combat.ArmorTypes[index] : "";

    // ------------------------------------------------------------------ match start, round start

    private void OnStarted(Match match)
    {
        _match = match;
        _data = match.Data;
        _cellSize = _data.Map.CellSizeMm * 0.001f;
        ClearRound();
        // The constructor already started round 1; its events are readable now.
        HandleEvents(match);
    }

    /// <summary>Removes everything of the finished round; the next one starts from two castles.</summary>
    private void ClearRound()
    {
        ClearUnits();
        ClearProjectiles();
        ClearBuildings();
        ClearCarts();
        Strikes.Clear();
        Numbers.Clear();
        _defById.Clear();
    }

    /// <summary>Drops the views when the match is left (back to the start screen).</summary>
    public void Clear()
    {
        ClearRound();
        _match = null;
        Bars.Begin();
        Bars.End();
    }

    // ------------------------------------------------------------------ per tick

    /// <summary>Type id of every unit and building seen this round, also after its death.</summary>
    private readonly Dictionary<int, string> _defById = new();

    private void OnStepped(Match match)
    {
        if (match != _match) return;
        HandleEvents(match);
        if ((match.Tick & 7) == 0)
        {
            SyncCarts(match);
            SyncTags(match);
        }
    }

    private void HandleEvents(Match match)
    {
        var ev = match.Events;
        foreach (var e in ev.RoundStarted)
        {
            ClearRound();
            // Castles (and anything else already standing) come from the state; their events follow.
            _presenter.Raise("round_started", _rig.Focus);
            RoundStarted?.Invoke(e);
        }
        foreach (var e in ev.BuildingPlaced) OnBuildingPlaced(match, e);
        foreach (var e in ev.BuildingCompleted) OnBuildingCompleted(e);
        foreach (var e in ev.UpgradeStarted)
            if (e.Player == ViewPlayer && !Quiet) _presenter.Raise("upgrade_started", W(e.X, e.Y), e.Upgrade.Id);
        foreach (var e in ev.UpgradeCompleted) OnUpgradeCompleted(e);
        foreach (var e in ev.BuildingStatusChanged) OnBuildingStatus(e);
        foreach (var e in ev.UnitSpawned) OnUnitSpawned(match, e);
        foreach (var e in ev.AttackStarted) OnAttackStarted(e);
        foreach (var e in ev.ProjectileFired) OnProjectileFired(match, e);
        foreach (var e in ev.AbilityTriggered) OnAbility(e);
        foreach (var e in ev.DamageDealt) OnDamage(match, e);
        foreach (var e in ev.Healed) OnHealed(e);
        foreach (var e in ev.ProjectileHit) OnProjectileHit(e);
        foreach (var e in ev.UnitDied) OnUnitDied(e);
        foreach (var e in ev.BuildingDestroyed) OnBuildingDestroyed(e);
        foreach (var e in ev.BuildingDemolished) ShowDemolished(e.BuildingId, e.Player, e.Refund);
        foreach (var e in ev.LastResortCalled)
            ShowLastResortCalled(e.Player, e.EffectId, W(e.X, e.Y), e.RadiusMm * 0.001f, e.WarningTicks * MatchRunner.TickSeconds);
        foreach (var e in ev.LastResortStruck) ShowLastResortStruck(e.Player, e.EffectId, W(e.X, e.Y), e.RadiusMm * 0.001f);
        foreach (var e in ev.Bounty)
        {
            if (e.Player != ViewPlayer || Quiet) continue;
            var p = W(e.X, e.Y) + new Vector3(0f, 2.2f, 0f);
            Numbers.Add(e.VictimId, p, e.Amount, NumberKind.Gold, _rig.Distance);
            _presenter.Raise("bounty", p);
        }
        foreach (var e in ev.GoldTick)
            if (e.Player == ViewPlayer && !Quiet) _presenter.Raise("gold_tick", _rig.Focus);
        foreach (var e in ev.ResourceProduced)
        {
            if (e.Player != ViewPlayer || Quiet) continue;
            _presenter.Raise("resource_produced", W(e.X, e.Y), match.Players[e.Player].Race.SpecialResourceId);
            Numbers.Add(e.BuildingId, W(e.X, e.Y) + new Vector3(0f, 3.4f, 0f), e.Amount, NumberKind.Heal, 0f);
        }
        foreach (var e in ev.CommandRejected)
            if (e.Player == ViewPlayer && _runner.Setup.Human == e.Player) CommandRejected?.Invoke(e.Reason);
        foreach (var e in ev.RoundEnded)
        {
            var won = e.Winner == ViewPlayer;
            // The last round's result is announced by the match stinger instead.
            if (match.Phase != MatchPhase.MatchOver) _presenter.Raise("round_ended", _rig.Focus, won ? "won" : "lost");
            RoundEnded?.Invoke(e);
        }
        foreach (var e in ev.MatchEnded)
        {
            _presenter.Raise("match_ended", _rig.Focus, e.Winner == ViewPlayer ? "won" : "lost");
            MatchEnded?.Invoke(e);
        }
    }

    // ------------------------------------------------------------------ per frame

    public override void _Process(double delta)
    {
        if (_match == null) return;
        var speed = _runner.Paused || _match.Phase == MatchPhase.MatchOver ? 0f : _runner.Speed;
        // Units keep breathing during the pause between rounds.
        Units.TimeScale = _runner.Paused ? 0f : Mathf.Max(_runner.Speed, 0f);
        Numbers.TimeScale = _runner.Paused ? 0f : 1f;
        var gameDt = (float)delta * speed;
        var alpha = _runner.Alpha;

        Bars.Begin();
        SyncUnits(_match, alpha, gameDt, (float)delta);
        SyncBuildings(_match, gameDt);
        SyncProjectiles(_match, alpha);
        MoveCarts(gameDt);
        UpdatePowers(gameDt);
        Bars.End();
    }
}
