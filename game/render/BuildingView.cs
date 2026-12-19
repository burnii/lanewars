using System;
using System.Collections.Generic;
using Godot;
using LaneWars.App;
using LaneWars.Fx;
using LaneWars.World;

namespace LaneWars.Render;

/// <summary>What a building currently is, as far as drawing it goes.</summary>
public enum BuildingStage
{
    /// <summary>Scaffolding or seedbed; <see cref="BuildingViewState.Progress"/> scrubs the "build" clip.</summary>
    Construction,
    /// <summary>Finished but not yet mature (races whose buildings grow).</summary>
    Sapling,
    Complete,
    /// <summary>Destroyed: the ruin of the footprint's size. Entering it throws debris.</summary>
    Ruin,
}

/// <summary>
/// Everything the view needs to draw one building. The match view fills it from the simulation
/// each tick (or on change) and hands it to <see cref="BuildingView.Apply"/>; the view holds no
/// rules and never asks the simulation anything.
/// </summary>
/// <param name="Stage">Which model is shown.</param>
/// <param name="Progress">Construction progress 0..1 (only read in the construction stage).</param>
/// <param name="Working">True while the building produces; its "work" loop runs only then.</param>
/// <param name="Stored">Stored goods to show on models that display them (quarry stones); -1 shows all.</param>
public readonly record struct BuildingViewState(BuildingStage Stage, float Progress = 1f, bool Working = true, int Stored = -1);

/// <summary>
/// The visual of one building through its life: construction site, sapling, finished building
/// with its work loop and stored goods, ruin with thrown debris. Models are found by id; the
/// construction site, ruin and debris models come from the race theme (config/themes.json), and
/// everything about an individual model (clips, attach points, store bones) from its sidecar.
///
/// Usage: <c>var v = BuildingView.Create(id, race, team, cells, cellSize); parent.AddChild(v);
/// v.Position = layout.FootprintCentreWorld(...); v.Apply(state);</c> and <c>Apply</c> again
/// whenever the state changes. Effects and sounds of the transitions are not played here: they
/// belong to the simulation events (see fx/event_table.json). The one sound the view does own is
/// the hammering (or growing) of a site while it is under construction, because that is a state,
/// not an event; <see cref="ConstructionAudible"/> switches it off.
/// </summary>
public sealed partial class BuildingView : Node3D
{
    private sealed class DebrisPiece
    {
        public Node3D Node = null!;
        public Vector3 Velocity;
        public Vector3 Spin;
        public float Age;
        public float Rest;
        public float Size = 1f;
        public bool Landed;
    }

    private const float PopSeconds = 0.34f;
    private const float DebrisLife = 2.6f;
    private const float DebrisFade = 0.5f;
    private const float Gravity = 15f;

    public string BuildingId { get; private set; } = "";
    public string Race { get; private set; } = "";
    public Team Team { get; private set; }
    public Vector2I Cells { get; private set; } = new(2, 2);
    public float CellSize { get; private set; } = 2f;
    public BuildingViewState State { get; private set; }
    /// <summary>True if the shown model is a stand-in because the real one does not exist.</summary>
    public bool IsPlaceholder { get; private set; }
    /// <summary>Id of the model currently shown (for reports).</summary>
    public string ModelId { get; private set; } = "";
    /// <summary>False keeps the construction site silent (screenshots, asset checks).</summary>
    public bool ConstructionAudible = true;

    private RaceTheme _theme = null!;
    private Node3D? _model;
    private ModelMeta? _meta;
    private AnimationPlayer? _player;
    private Skeleton3D? _skeleton;
    private bool _hasState;
    private float _shownProgress = -1f;
    private int _shownStored = int.MinValue;
    private bool _shownWorking;
    private Tween? _pop;
    private readonly List<DebrisPiece> _debris = new();
    private readonly Random _rng = new();
    private Rect2 _cleared;
    private bool _clearedSet;
    private ConstructionSounds? _construction;

    public static BuildingView Create(string buildingId, string race, Team team, Vector2I cells, float cellSize)
    {
        return new BuildingView
        {
            Name = buildingId,
            BuildingId = buildingId,
            Race = race,
            Team = team,
            Cells = cells,
            CellSize = cellSize,
            _theme = RaceTheme.For(race),
        };
    }

    /// <summary>Footprint in metres (X along the lane, Y across).</summary>
    public Vector2 Footprint => new Vector2(Cells.X, Cells.Y) * CellSize;

    /// <summary>Where a health bar or a floating icon belongs: the model's "overhead" point, in world space.</summary>
    public Vector3 Overhead => GlobalTransform * OverheadLocal;

    public Vector3 OverheadLocal
    {
        get
        {
            if (_meta != null && _meta.Points.TryGetValue(ModelMeta.PointOverhead, out var p)) return p * (_model?.Scale.Y ?? 1f);
            return new Vector3(0f, (_meta?.Height ?? 3.2f) + 0.4f, 0f);
        }
    }

    /// <summary>Where spawned units appear: the model's "spawn" point, in world space (the front edge if it has none).</summary>
    public Vector3 SpawnPoint
        => GlobalTransform * (_meta?.Point(ModelMeta.PointSpawn, new Vector3(0, 0, Footprint.Y / 2f + 0.3f)) ?? new Vector3(0, 0, Footprint.Y / 2f + 0.3f));

    public override void _Ready()
    {
        SetProcess(false);
        // Grass does not grow through floors.
        var half = Footprint / 2f;
        _cleared = new Rect2(new Vector2(GlobalPosition.X, GlobalPosition.Z) - half, Footprint);
        _clearedSet = true;
        Main.Instance?.Battlefield?.Dressing?.SetGroundCleared(_cleared, true);
    }

    public override void _ExitTree()
    {
        _construction?.SetActive(false);
        if (!_clearedSet) return;
        _clearedSet = false;
        var main = Main.Instance;
        if (main != null && IsInstanceValid(main.Battlefield)) main.Battlefield.Dressing?.SetGroundCleared(_cleared, false);
    }

    public void SetTeam(Team team)
    {
        Team = team;
        if (_model == null) return;
        if (IsPlaceholder) Placeholders.SetTeam(_model, team);
        else TeamColors.Apply(_model, team);
    }

    /// <summary>
    /// Shows the given state. Cheap when nothing changed. With <paramref name="instant"/> a stage
    /// change happens without the pop and without debris (loading a match, screenshots).
    /// </summary>
    public void Apply(in BuildingViewState state, bool instant = false)
    {
        var stageChanged = !_hasState || state.Stage != State.Stage;
        var previous = State.Stage;
        var hadState = _hasState;
        State = state;
        _hasState = true;

        if (stageChanged)
        {
            ShowStage(state.Stage);
            if (!instant && hadState)
            {
                Pop();
                if (state.Stage == BuildingStage.Ruin && previous != BuildingStage.Ruin) ThrowDebris();
            }
        }

        UpdateConstructionSound(state.Stage == BuildingStage.Construction);
        if (state.Stage == BuildingStage.Construction) ScrubBuild(state.Progress);
        else
        {
            SetWorking(state.Working && state.Stage != BuildingStage.Ruin);
            ShowStored(state.Stored);
        }
    }

    private void UpdateConstructionSound(bool building)
    {
        var audio = Main.Instance?.Audio;
        if (audio == null || !ConstructionAudible) building = false;
        if (building && _construction == null) _construction = new ConstructionSounds(audio!, BuildingId, Race);
        if (_construction == null || _construction.Active == building) return;
        _construction.SetActive(building);
        if (building) SetProcess(true);
    }

    // ------------------------------------------------------------------ models

    private void ShowStage(BuildingStage stage)
    {
        _pop?.Kill();
        if (_model != null)
        {
            RemoveChild(_model);
            _model.QueueFree();
        }
        _player = null;
        _skeleton = null;
        _shownProgress = -1f;
        _shownStored = int.MinValue;
        _shownWorking = false;
        IsPlaceholder = false;

        var edge = Mathf.Max(Cells.X, Cells.Y);
        var scale = 1f;
        var id = stage switch
        {
            BuildingStage.Construction => StateModel(_theme.ConstructionModel, edge, out scale),
            BuildingStage.Ruin => StateModel(_theme.RuinModel, edge, out scale),
            BuildingStage.Sapling => SaplingId(out scale),
            _ => BuildingId,
        };
        ModelId = id;
        _model = ModelLibrary.Instantiate(ModelKind.Building, id, Team);
        _meta = _model != null ? ModelLibrary.MetaOf(ModelKind.Building, id) : null;
        if (_model == null)
        {
            IsPlaceholder = true;
            var height = stage == BuildingStage.Complete ? 3.2f : stage == BuildingStage.Sapling ? 1.9f : 1.1f;
            _model = Placeholders.Building(stage == BuildingStage.Complete ? BuildingId : $"{BuildingId} ({stage.ToString().ToLowerInvariant()})",
                Team, Footprint, height);
            scale = 1f;
        }
        _model.Scale = Vector3.One * scale;
        AddChild(_model);
        _player = ModelLibrary.FindAnimationPlayer(_model);
        _skeleton = FindSkeleton(_model);
        DisableStoreTracks();
    }

    /// <summary>
    /// The construction or ruin model for a footprint edge. If the theme has no model of that
    /// size, the nearest size that exists is scaled to fit.
    /// </summary>
    private static string StateModel(Func<int, string> pattern, int edge, out float scale)
    {
        scale = 1f;
        var exact = pattern(edge);
        if (ModelLibrary.Exists(ModelKind.Building, exact)) return exact;
        for (var delta = 1; delta <= 4; delta++)
        {
            foreach (var other in new[] { edge - delta, edge + delta })
            {
                if (other < 1) continue;
                var id = pattern(other);
                if (!ModelLibrary.Exists(ModelKind.Building, id)) continue;
                scale = (float)edge / other;
                return id;
            }
        }
        return exact;
    }

    private string SaplingId(out float scale)
    {
        scale = 1f;
        var named = ModelLibrary.MetaOf(ModelKind.Building, BuildingId)?.SaplingId ?? "";
        if (named.Length == 0) named = $"{BuildingId}_sapling";
        if (ModelLibrary.Exists(ModelKind.Building, named)) return named;
        // No sapling model: a smaller copy of the finished building stands in.
        scale = 0.6f;
        return BuildingId;
    }

    private static Skeleton3D? FindSkeleton(Node node)
    {
        if (node is Skeleton3D s) return s;
        foreach (var child in node.GetChildren())
            if (FindSkeleton(child) is { } found) return found;
        return null;
    }

    // ------------------------------------------------------------------ clips and bones

    /// <summary>The "build" clip is never played: its position is the construction progress.</summary>
    private void ScrubBuild(float progress)
    {
        progress = Mathf.Clamp(progress, 0f, 1f);
        if (_player == null || !_player.HasAnimation(BuildingAnim.Build) || Mathf.Abs(progress - _shownProgress) < 0.002f) return;
        _shownProgress = progress;
        var length = (float)_player.GetAnimation(BuildingAnim.Build).Length;
        if (_player.CurrentAnimation != BuildingAnim.Build) _player.Play(BuildingAnim.Build);
        _player.Seek(Mathf.Min(progress * length, length - 0.0005f), true);
        _player.Pause();
    }

    private void SetWorking(bool working)
    {
        if (_player == null || !_player.HasAnimation(BuildingAnim.Work)) return;
        if (working == _shownWorking && _player.CurrentAnimation == BuildingAnim.Work) return;
        _shownWorking = working;
        if (_player.CurrentAnimation != BuildingAnim.Work)
        {
            _player.Play(BuildingAnim.Work);
            // Neighbouring buildings of one kind should not move in step.
            var length = (float)_player.GetAnimation(BuildingAnim.Work).Length;
            _player.Seek(Mathf.PosMod(GlobalPosition.X * 0.37f + GlobalPosition.Z * 0.61f, 1f) * length, true);
        }
        if (working) _player.Play();
        else _player.Pause();
    }

    /// <summary>Bones named in the sidecar's store list are hidden from the first one that is not in storage.</summary>
    private void ShowStored(int stored)
    {
        if (_skeleton == null || _meta == null || _meta.StoreBones.Length == 0 || stored == _shownStored) return;
        _shownStored = stored;
        for (var i = 0; i < _meta.StoreBones.Length; i++)
        {
            var bone = _skeleton.FindBone(_meta.StoreBones[i]);
            if (bone < 0) continue;
            var visible = stored < 0 || i < stored;
            _skeleton.SetBonePoseScale(bone, visible ? Vector3.One : Vector3.One * 0.001f);
        }
    }

    /// <summary>A clip must not fight the store bones' scale; such tracks are switched off once per model.</summary>
    private void DisableStoreTracks()
    {
        if (_player == null || _meta == null || _meta.StoreBones.Length == 0) return;
        foreach (var name in _player.GetAnimationList())
        {
            var anim = _player.GetAnimation(name);
            for (var t = 0; t < anim.GetTrackCount(); t++)
            {
                if (anim.TrackGetType(t) != Animation.TrackType.Scale3D) continue;
                var path = anim.TrackGetPath(t).ToString();
                foreach (var bone in _meta.StoreBones)
                    if (path.EndsWith(":" + bone)) anim.TrackSetEnabled(t, false);
            }
        }
    }

    // ------------------------------------------------------------------ transitions

    private void Pop()
    {
        if (_model == null) return;
        var rest = _model.Scale;
        _model.Scale = rest * new Vector3(0.9f, 0.72f, 0.9f);
        _pop = CreateTween();
        _pop.TweenProperty(_model, "scale", rest * new Vector3(1.04f, 1.08f, 1.04f), PopSeconds * 0.55f)
            .SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
        _pop.TweenProperty(_model, "scale", rest, PopSeconds * 0.45f).SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
    }

    private void ThrowDebris()
    {
        if (_theme.Debris.Count == 0) return;
        var count = Mathf.Clamp(4 + Cells.X * Cells.Y * 2, 8, 20);
        var half = Footprint / 2f;
        for (var i = 0; i < count; i++)
        {
            var id = PickDebris();
            var node = ModelLibrary.Instantiate(ModelKind.Projectile, id, Team);
            if (node == null) continue;
            var start = new Vector3(Rand(-half.X, half.X) * 0.6f, Rand(0.6f, 2.4f), Rand(-half.Y, half.Y) * 0.6f);
            var outward = new Vector3(start.X, 0f, start.Z);
            outward = outward.LengthSquared() < 0.01f ? new Vector3(Rand(-1f, 1f), 0f, Rand(-1f, 1f)) : outward;
            outward = outward.Normalized();
            node.Position = start;
            node.Rotation = new Vector3(Rand(0f, Mathf.Tau), Rand(0f, Mathf.Tau), Rand(0f, Mathf.Tau));
            var size = Rand(0.9f, 1.5f);
            node.Scale = Vector3.One * size;
            AddChild(node);
            _debris.Add(new DebrisPiece
            {
                Node = node,
                Velocity = outward * Rand(1.5f, 5.0f) * (0.7f + 0.15f * Mathf.Max(Cells.X, Cells.Y)) + Vector3.Up * Rand(4.5f, 8.5f),
                Spin = new Vector3(Rand(-9f, 9f), Rand(-9f, 9f), Rand(-9f, 9f)),
                Rest = Rand(0.04f, 0.12f),
                Size = size,
            });
        }
        SetProcess(true);
    }

    private string PickDebris()
    {
        var total = 0f;
        foreach (var d in _theme.Debris) total += d.Weight;
        var roll = (float)_rng.NextDouble() * total;
        foreach (var d in _theme.Debris)
        {
            roll -= d.Weight;
            if (roll <= 0f) return d.Id;
        }
        return _theme.Debris[^1].Id;
    }

    private float Rand(float min, float max) => Mathf.Lerp(min, max, (float)_rng.NextDouble());

    public override void _Process(double delta)
    {
        var dt = (float)delta;
        var sounding = _construction is { Active: true };
        if (sounding) _construction!.Step(dt, GlobalPosition);
        for (var i = _debris.Count - 1; i >= 0; i--)
        {
            var d = _debris[i];
            d.Age += dt;
            if (!d.Landed)
            {
                d.Velocity += Vector3.Down * Gravity * dt;
                var p = d.Node.Position + d.Velocity * dt;
                if (p.Y <= d.Rest && d.Velocity.Y < 0f)
                {
                    p.Y = d.Rest;
                    if (d.Velocity.Y > -2.5f)
                    {
                        d.Landed = true;
                    }
                    else
                    {
                        // One low bounce, then it lies still.
                        d.Velocity = new Vector3(d.Velocity.X * 0.45f, -d.Velocity.Y * 0.28f, d.Velocity.Z * 0.45f);
                        d.Spin *= 0.4f;
                    }
                }
                d.Node.Position = p;
                d.Node.Rotation += d.Spin * dt;
            }
            var left = DebrisLife - d.Age;
            if (left < DebrisFade) d.Node.Scale = Vector3.One * d.Size * Mathf.Max(left / DebrisFade, 0.001f);
            if (left > 0f) continue;
            d.Node.QueueFree();
            _debris.RemoveAt(i);
        }
        if (_debris.Count == 0 && !sounding) SetProcess(false);
    }
}

/// <summary>Animation names of building models (asset contract).</summary>
public static class BuildingAnim
{
    /// <summary>Loops while the building produces.</summary>
    public const string Work = "work";
    /// <summary>Construction site only; scrubbed by progress, never played.</summary>
    public const string Build = "build";
}
