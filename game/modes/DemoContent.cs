using System;
using System.Collections.Generic;
using Godot;
using LaneWars.App;
using LaneWars.Render;
using LaneWars.World;

namespace LaneWars.Modes;

/// <summary>
/// Stand-in for a running match, used until the simulation is connected: a few buildings in
/// each build zone and two small armies that march to the middle, fight, die and are replaced.
/// It has no rules; it only exercises the same client paths the match view will use
/// (unit renderer, team colours, event presenter), so screenshots and the sandbox show a
/// battlefield with life on it. Disable with --empty.
/// </summary>
public sealed partial class DemoContent : Node3D
{
    private enum State { Walk, Fight, Dying, Fading }

    private sealed class Soldier
    {
        public int Handle;
        public int Player;
        public string UnitId = "";
        public bool Ranged;
        public Vector3 Pos;
        public float TargetX;
        public State State;
        public float Timer;
        public float AttackLength;
        public bool HitDone;
    }

    private static readonly string[][] UnitIds =
    {
        new[] { "militia", "longbowman" },
        new[] { "thornling", "seedcaster" },
    };

    private static readonly (string Id, int Col, int Row)[][] Buildings =
    {
        // Local cells: column 0 is the player's own back edge, the lane is past the last column.
        new[] { ("barracks", 11, 1), ("archery_range", 11, 6), ("stable", 8, 4), ("market", 5, 1), ("farm", 5, 7), ("mill", 1, 8), ("quarry", 1, 0) },
        new[] { ("bramble_nest", 11, 2), ("pollen_spire", 11, 6), ("root_hollow", 8, 0), ("moonpetal_shrine", 7, 4), ("sap_well", 4, 7), ("grove_heart", 2, 0) },
    };

    private const int PerSide = 26;
    private const float WalkSpeed = 2.4f;

    private readonly List<Soldier> _soldiers = new();
    private readonly Random _rng = new(4242);
    private IUnitRenderer _units = null!;
    private BattlefieldLayout _layout = null!;
    private float _deathTimer = 2.5f;

    public IUnitRenderer Units => _units;

    public void Build(BattlefieldLayout layout, string rendererName)
    {
        Name = "DemoContent";
        _layout = layout;

        for (var player = 0; player < 2; player++)
        {
            var team = TeamColors.OfPlayer(player);
            foreach (var (id, col, row) in Buildings[player])
            {
                var cells = layout.FootprintCells(id);
                var grid = layout.GridSize(player);
                var c = Mathf.Clamp(col, 0, grid.X - cells.X);
                var r = Mathf.Clamp(row, 0, grid.Y - cells.Y);
                var node = ModelLibrary.Instantiate(ModelKind.Building, id, team)
                           ?? Placeholders.Building(id, team, new Vector2(cells.X, cells.Y) * layout.CellSize);
                node.Position = layout.FootprintCentreWorld(player, c, r, cells.X, cells.Y);
                AddChild(node);
            }
        }

        var renderer = rendererName == "nodes" ? (Node3D)new NodeUnitRenderer() : new InstancedUnitRenderer();
        AddChild(renderer);
        _units = (IUnitRenderer)renderer;

        for (var player = 0; player < 2; player++)
            for (var i = 0; i < PerSide; i++)
                Spawn(player, atCastle: false);

        // Run the demo forward so the first frame already shows a formed battle line.
        for (var i = 0; i < 300; i++) Step(0.1f, silent: true);
    }

    private void Spawn(int player, bool atCastle)
    {
        var ranged = _rng.Next(3) == 0;
        var dir = player == 0 ? 1f : -1f;
        var mid = _layout.MidX;
        // Units appear at the front of their own build zone, where the lane begins.
        var castleX = (player == 0 ? _layout.Lane.Position.X : _layout.Lane.End.X) - dir * 2f;
        var soldier = new Soldier
        {
            Player = player,
            Ranged = ranged,
            UnitId = UnitIds[player][ranged ? 1 : 0],
            TargetX = mid - dir * (ranged ? 7.5f + (float)_rng.NextDouble() * 3f : 0.9f + (float)_rng.NextDouble() * 1.6f),
        };
        var z = Mathf.Lerp(_layout.Lane.Position.Y + 2.0f, _layout.Lane.End.Y - 2.0f, (float)_rng.NextDouble());
        var x = atCastle ? castleX : Mathf.Lerp(castleX, soldier.TargetX, (float)_rng.NextDouble());
        soldier.Pos = new Vector3(x, 0, z);
        soldier.Handle = _units.Spawn(soldier.UnitId, TeamColors.OfPlayer(player), soldier.Pos, Facing.March(player));
        soldier.AttackLength = Mathf.Max(_units.AnimationLength(soldier.UnitId, UnitAnim.Attack), 0.5f);
        soldier.State = State.Walk;
        _units.Play(soldier.Handle, UnitAnim.Walk);
        _soldiers.Add(soldier);
    }

    public override void _Process(double delta) => Step((float)delta, silent: false);

    private void Step(float dt, bool silent)
    {
        var presenter = Main.Instance.Presenter;
        _deathTimer -= dt;
        if (_deathTimer <= 0f && !silent)
        {
            _deathTimer = 1.6f + (float)_rng.NextDouble() * 2.2f;
            var fighters = _soldiers.FindAll(s => s.State == State.Fight && !s.Ranged);
            if (fighters.Count > 0)
            {
                var victim = fighters[_rng.Next(fighters.Count)];
                victim.State = State.Dying;
                victim.Timer = 0f;
                _units.Play(victim.Handle, UnitAnim.Death, 1f, restart: true);
                presenter.Raise("unit_died", victim.Pos, victim.UnitId);
                Spawn(victim.Player, atCastle: true);
            }
        }

        for (var i = _soldiers.Count - 1; i >= 0; i--)
        {
            var s = _soldiers[i];
            var dir = s.Player == 0 ? 1f : -1f;
            switch (s.State)
            {
                case State.Walk:
                    s.Pos.X += dir * WalkSpeed * dt;
                    if ((s.TargetX - s.Pos.X) * dir <= 0f)
                    {
                        s.Pos.X = s.TargetX;
                        s.State = State.Fight;
                        s.Timer = (float)_rng.NextDouble() * s.AttackLength;
                        s.HitDone = true;
                        _units.Play(s.Handle, UnitAnim.Idle);
                    }
                    _units.SetTransform(s.Handle, s.Pos, Facing.March(s.Player));
                    break;

                case State.Fight:
                    s.Timer += dt;
                    var cycle = s.AttackLength + 0.35f;
                    if (s.Timer >= cycle)
                    {
                        s.Timer -= cycle;
                        s.HitDone = false;
                        _units.Play(s.Handle, UnitAnim.Attack, 1f, restart: true);
                        if (!silent) presenter.Raise("attack_started", s.Pos, s.UnitId);
                    }
                    else if (!s.HitDone && s.Timer >= s.AttackLength * 0.4f)
                    {
                        s.HitDone = true;
                        if (!silent)
                        {
                            var target = s.Pos + new Vector3(dir * (s.Ranged ? 8f : 1.3f), 0, 0);
                            presenter.Raise(s.Ranged ? "projectile_hit" : "damage_dealt", target, s.Ranged ? "pierce" : "normal", "medium");
                        }
                    }
                    break;

                case State.Dying:
                    s.Timer += dt;
                    if (s.Timer > 2.2f) { s.State = State.Fading; s.Timer = 0f; }
                    break;

                case State.Fading:
                    s.Timer += dt;
                    _units.SetOpacity(s.Handle, 1f - s.Timer / 0.8f);
                    if (s.Timer >= 0.8f)
                    {
                        _units.Remove(s.Handle);
                        _soldiers.RemoveAt(i);
                    }
                    break;
            }
        }
    }
}
