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
        public float HitTime;
        public bool HitDone;
    }

    /// <summary>Demo cast per race: (melee units, ranged units), each with a weight.</summary>
    private static readonly Dictionary<string, ((string Id, int Weight)[] Melee, (string Id, int Weight)[] Ranged)> Cast = new()
    {
        ["highmark"] = (new[] { ("militia", 6), ("knight", 1) }, new[] { ("longbowman", 5), ("monk", 1), ("trebuchet", 1) }),
        ["verdant"] = (new[] { ("thornling", 6), ("mossback_treant", 2), ("elder_walker", 1) }, new[] { ("seedcaster", 5), ("bloom_oracle", 1) }),
    };

    /// <summary>
    /// Demo base per race, in local cells (column 0 is the player's own back edge). The last
    /// three entries of each list are shown as: half-built, ruined, and cycling through its
    /// whole life, so every building state is on screen.
    /// </summary>
    private static readonly Dictionary<string, (string Id, int Col, int Row)[]> Bases = new()
    {
        ["highmark"] = new[]
        {
            ("barracks", 14, 2), ("archery_range", 14, 7), ("stable", 11, 4), ("siege_workshop", 11, 9), ("monastery", 8, 1),
            ("market", 8, 6), ("guild_hall", 5, 9), ("quarry", 5, 3), ("farm", 2, 0), ("mill", 5, 0), ("bakery", 2, 9),
            ("archery_range", 8, 9), ("farm", 16, 10), ("barracks", 16, 5),
        },
        ["verdant"] = new[]
        {
            ("bramble_nest", 14, 2), ("pollen_spire", 14, 7), ("root_hollow", 11, 4), ("moonpetal_shrine", 11, 9), ("ancient_seed", 8, 1),
            ("sap_well", 8, 6), ("sap_well", 5, 9), ("bramble_nest", 5, 3), ("moonpetal_shrine", 5, 0),
            ("pollen_spire", 8, 9), ("bramble_nest", 16, 10), ("root_hollow", 16, 5),
        },
    };

    /// <summary>Verdant demo buildings at these list positions stay saplings.</summary>
    private const int SaplingFrom = 6;

    private sealed class DemoBuilding
    {
        public BuildingView View = null!;
        public bool Cycles;
        public bool ShowsStore;
        public float Clock;
    }

    private readonly List<DemoBuilding> _buildings = new();

    private const int PerSide = 26;
    private const float WalkSpeed = 2.4f;

    private readonly List<Soldier> _soldiers = new();
    private readonly Random _rng = new(4242);
    private IUnitRenderer _units = null!;
    private BattlefieldLayout _layout = null!;
    private float _deathTimer = 2.5f;
    private float _castleTimer = 14f;

    public IUnitRenderer Units => _units;

    public void Build(BattlefieldLayout layout, string rendererName)
    {
        Name = "DemoContent";
        _layout = layout;

        for (var player = 0; player < 2; player++)
        {
            var race = layout.Races[player];
            if (!Bases.TryGetValue(race, out var list)) continue;
            var grows = RaceTheme.For(race).Matures;
            for (var i = 0; i < list.Length; i++)
            {
                var (id, col, row) = list[i];
                var cells = layout.FootprintCells(id);
                var grid = layout.GridSize(player);
                var c = Mathf.Clamp(col, 0, grid.X - cells.X);
                var r = Mathf.Clamp(row, 0, grid.Y - cells.Y);
                var view = BuildingView.Create(id, race, TeamColors.OfPlayer(player), cells, layout.CellSize);
                view.Position = layout.FootprintCentreWorld(player, c, r, cells.X, cells.Y);
                AddChild(view);
                var fromEnd = list.Length - 1 - i;
                var demo = new DemoBuilding { View = view, Cycles = fromEnd == 0, ShowsStore = id == "quarry" };
                var state = fromEnd switch
                {
                    0 => new BuildingViewState(BuildingStage.Construction, 0f),
                    1 => new BuildingViewState(BuildingStage.Ruin),
                    2 => new BuildingViewState(BuildingStage.Construction, 0.55f),
                    _ => new BuildingViewState(grows && i >= SaplingFrom ? BuildingStage.Sapling : BuildingStage.Complete),
                };
                view.Apply(state, instant: true);
                _buildings.Add(demo);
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
        var cast = Cast.TryGetValue(_layout.Races[player], out var found) ? found : Cast["highmark"];
        var soldier = new Soldier
        {
            Player = player,
            Ranged = ranged,
            UnitId = PickUnit(ranged ? cast.Ranged : cast.Melee),
            TargetX = mid - dir * (ranged ? 7.5f + (float)_rng.NextDouble() * 3f : 0.9f + (float)_rng.NextDouble() * 1.6f),
        };
        var z = Mathf.Lerp(_layout.Lane.Position.Y + 2.0f, _layout.Lane.End.Y - 2.0f, (float)_rng.NextDouble());
        var x = atCastle ? castleX : Mathf.Lerp(castleX, soldier.TargetX, (float)_rng.NextDouble());
        soldier.Pos = new Vector3(x, 0, z);
        soldier.Handle = _units.Spawn(soldier.UnitId, TeamColors.OfPlayer(player), soldier.Pos, Facing.March(player));
        soldier.AttackLength = Mathf.Max(_units.AnimationLength(soldier.UnitId, UnitAnim.Attack), 0.5f);
        var hit = ModelLibrary.MetaOf(ModelKind.Unit, soldier.UnitId)?.Animation(UnitAnim.Attack)?.HitSeconds ?? -1f;
        soldier.HitTime = hit >= 0f ? hit : soldier.AttackLength * 0.4f;
        soldier.State = State.Walk;
        _units.Play(soldier.Handle, UnitAnim.Walk);
        _soldiers.Add(soldier);
    }

    public override void _Process(double delta)
    {
        Step((float)delta, silent: false);
        StepBuildings((float)delta);
    }

    private string PickUnit((string Id, int Weight)[] options)
    {
        var total = 0;
        foreach (var o in options) total += o.Weight;
        var roll = _rng.Next(total);
        foreach (var o in options)
        {
            roll -= o.Weight;
            if (roll < 0) return o.Id;
        }
        return options[0].Id;
    }

    /// <summary>
    /// One building per side lives its whole life in a loop: built over 10 s, stands (as a
    /// sapling first where the race grows), collapses, lies in ruin, starts again. The quarry
    /// fills and empties its stone pile.
    /// </summary>
    private void StepBuildings(float dt)
    {
        var presenter = Main.Instance.Presenter;
        foreach (var b in _buildings)
        {
            b.Clock += dt;
            if (b.ShowsStore)
            {
                var stored = Mathf.FloorToInt(b.Clock / 2.5f) % 6;
                b.View.Apply(b.View.State with { Stored = stored });
            }
            if (!b.Cycles) continue;
            const float build = 10f, sapling = 5f, stand = 7f, ruin = 6f;
            var grows = RaceTheme.For(b.View.Race).Matures;
            var t = b.Clock % (build + (grows ? sapling : 0f) + stand + ruin);
            BuildingViewState next;
            if (t < build) next = new BuildingViewState(BuildingStage.Construction, t / build);
            else if (grows && t < build + sapling) next = new BuildingViewState(BuildingStage.Sapling);
            else if (t < build + (grows ? sapling : 0f) + stand) next = new BuildingViewState(BuildingStage.Complete);
            else next = new BuildingViewState(BuildingStage.Ruin);
            var before = b.View.State.Stage;
            b.View.Apply(next);
            if (next.Stage == before) continue;
            var name = next.Stage switch
            {
                BuildingStage.Construction => "building_placed",
                BuildingStage.Sapling => "building_completed",
                BuildingStage.Complete => grows ? "building_matured" : "building_completed",
                _ => "building_destroyed",
            };
            presenter.Raise(name, b.View.GlobalPosition, b.View.BuildingId);
        }
    }

    private void Step(float dt, bool silent)
    {
        var presenter = Main.Instance.Presenter;
        _castleTimer -= dt;
        if (_castleTimer <= 0f && !silent)
        {
            // Now and then a castle takes a hit, so its sounds (and the ducking) can be heard.
            _castleTimer = 26f + (float)_rng.NextDouble() * 14f;
            var player = _rng.Next(2);
            var layout = Main.Instance.Battlefield.Layout;
            presenter.Raise("castle_damaged", layout.CastleWorld(player), $"{layout.Races[player]}_castle", source: $"castle{player}");
        }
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
                    else if (!s.HitDone && s.Timer >= s.HitTime)
                    {
                        s.HitDone = true;
                        if (!silent)
                        {
                            var target = s.Pos + new Vector3(dir * (s.Ranged ? 8f : 1.3f), 0, 0);
                            // Who was hit decides the sound of the impact (its material).
                            var victim = _soldiers.Find(o => o.Player != s.Player && o.State == State.Fight);
                            presenter.Raise(s.Ranged ? "projectile_hit" : "damage_dealt", target, s.Ranged ? "pierce" : "normal", "medium",
                                attacker: s.UnitId, target: victim?.UnitId ?? "");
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
