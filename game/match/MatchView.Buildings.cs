using System.Collections.Generic;
using Godot;
using LaneWars.Render;
using LaneWars.Sim;

namespace LaneWars.Game;

public sealed partial class MatchView
{
    /// <summary>One building of the match and its view.</summary>
    public sealed class BuildingSlot
    {
        public int Id, Player;
        public Building Sim = null!;
        public BuildingView View = null!;
        public string DefId = "";
        public bool IsCastle;
        public float DrainHp;
        public BuildingViewState Shown;
        public Rect2 Rect;      // footprint on the ground, metres
        public float Height;    // for picking with the mouse
        public string Tag = ""; // a standing marker above it ("+20%", "needs a Farm"), see MatchView.Supply.cs
        public Color TagColor;
    }

    private readonly Dictionary<int, BuildingSlot> _buildings = new();
    private readonly List<BuildingSlot> _ruins = new();
    private Node3D _buildingRoot = null!;
    private static readonly Color ProgressColor = new Color("e7c27a").SrgbToLinear();

    public IReadOnlyDictionary<int, BuildingSlot> Buildings => _buildings;

    private void ClearBuildings()
    {
        foreach (var slot in _buildings.Values) slot.View.QueueFree();
        foreach (var slot in _ruins) slot.View.QueueFree();
        _buildings.Clear();
        _ruins.Clear();
    }

    private string RaceOf(BuildingDef def, int player)
        => def.RaceId.Length > 0 ? def.RaceId : _match!.Players[player].Race.Id;

    private BuildingView MakeView(Building b)
    {
        var view = BuildingView.Create(b.Def.Id, RaceOf(b.Def, b.Player), TeamColors.OfPlayer(b.Player),
            new Vector2I(b.Def.FootprintW, b.Def.FootprintH), _cellSize);
        view.Position = W(b.X, b.Y);
        _buildingRoot.AddChild(view);
        return view;
    }

    private BuildingSlot AddBuilding(Building b, bool instant)
    {
        var size = new Vector2(b.HalfWidth, b.HalfHeight) * 0.002f;
        var rect = new Rect2(new Vector2(b.X, b.Y) * 0.001f - size / 2f, size);
        // A ruin makes room for whatever is built on its ground.
        for (var i = _ruins.Count - 1; i >= 0; i--)
        {
            if (!_ruins[i].Rect.Intersects(rect)) continue;
            _ruins[i].View.QueueFree();
            _ruins.RemoveAt(i);
        }
        var slot = new BuildingSlot
        {
            Id = b.Id, Player = b.Player, Sim = b, DefId = b.Def.Id, IsCastle = b.Def.Category == BuildingCategory.Castle,
            DrainHp = b.Hp, Rect = rect,
        };
        slot.View = MakeView(b);
        if (slot.View.IsPlaceholder) WarnOnce($"no model for building '{b.Def.Id}' in assets/models/buildings - showing a placeholder");
        slot.Shown = StateOf(b);
        slot.View.Apply(slot.Shown, instant);
        slot.Height = Mathf.Max(slot.View.OverheadLocal.Y, 2f);
        _buildings[b.Id] = slot;
        _defById[b.Id] = b.Def.Id;
        return slot;
    }

    private BuildingViewState StateOf(Building b)
    {
        if (!b.IsComplete)
            return new BuildingViewState(BuildingStage.Construction, b.BuildTicks > 0 ? (float)b.BuildProgressTicks / b.BuildTicks : 1f);
        var race = _match!.Players[b.Player].Race;
        var stage = race.Growth != null && !b.IsMature && b.Def.Category != BuildingCategory.Castle ? BuildingStage.Sapling : BuildingStage.Complete;
        var working = b.IsWorking;
        var stored = -1;
        if (b.Def.Spawns != null) working = b.SpawnSpeedPct > 0;
        if (b.Def.Produces != null)
        {
            var player = _match.Players[b.Player];
            stored = StoredAt(b, player);
            working = b.IsWorking && player.Special < player.SpecialCap;
        }
        return new BuildingViewState(stage, 1f, working, stored);
    }

    /// <summary>The store belongs to the player; it is shown filling one producer after the other, oldest first.</summary>
    private int StoredAt(Building b, PlayerState player)
    {
        var cap = b.Def.Produces!.StorageCap;
        if (cap <= 0) return -1;
        var before = 0;
        foreach (var other in _match!.Buildings)
        {
            if (other.Id >= b.Id) break;
            if (other.Player == b.Player && other.IsComplete && other.Def.Produces != null) before += other.Def.Produces.StorageCap;
        }
        return Mathf.Clamp(player.Special - before, 0, cap);
    }

    private void OnBuildingPlaced(Match match, in BuildingPlacedEvent e)
    {
        if (_buildings.ContainsKey(e.BuildingId) || !match.Buildings.TryGet(e.BuildingId, out var b)) return;
        // Castles appear with the round, without ceremony.
        var instant = e.BuildTicks == 0 || Quiet;
        AddBuilding(b, instant);
        if (!instant) _presenter.Raise("building_placed", W(e.X, e.Y), e.Type.Id);
    }

    private void OnBuildingCompleted(in BuildingCompletedEvent e)
    {
        if (!_buildings.TryGetValue(e.BuildingId, out var slot) || slot.IsCastle || Quiet) return;
        _presenter.Raise("building_completed", W(e.X, e.Y), e.Type.Id);
    }

    private void OnUpgradeCompleted(in UpgradeCompletedEvent e)
    {
        if (e.Player == ViewPlayer && !Quiet) _presenter.Raise("upgrade_completed", W(e.X, e.Y), e.Upgrade.Id);
        // A morph changes the building's type; SyncBuildings swaps the model when it sees the new type.
    }

    private void OnBuildingStatus(in BuildingStatusChangedEvent e)
    {
        if (Quiet || !_buildings.TryGetValue(e.BuildingId, out var slot)) return;
        if (e.IsMature && slot.Shown.Stage == BuildingStage.Sapling) _presenter.Raise("building_matured", W(e.X, e.Y), e.Type.Id);
        if (e.Player == ViewPlayer && e.IsLinked && e.SupplierId != 0 && e.Type.Aura != null)
            _presenter.Raise("chain_connected", W(e.X, e.Y), e.Type.Id);
    }

    private void OnBuildingDestroyed(in BuildingDestroyedEvent e)
    {
        if (!_buildings.Remove(e.BuildingId, out var slot)) return;
        slot.View.Apply(new BuildingViewState(BuildingStage.Ruin), instant: Quiet);
        _ruins.Add(slot);
        if (!Quiet) _presenter.Raise("building_destroyed", W(e.X, e.Y), e.Type.Id);
    }

    private void SyncBuildings(Match match, float gameDt)
    {
        Numbers.BeginTags();
        foreach (var b in match.Buildings)
        {
            if (!_buildings.TryGetValue(b.Id, out var slot)) slot = AddBuilding(b, instant: true);
            if (slot.DefId != b.Def.Id)
            {
                // Morphed (Market -> Guild Hall): same building, new model.
                slot.View.QueueFree();
                slot.DefId = b.Def.Id;
                _defById[b.Id] = b.Def.Id;
                slot.View = MakeView(b);
                if (slot.View.IsPlaceholder) WarnOnce($"no model for building '{b.Def.Id}' in assets/models/buildings - showing a placeholder");
                slot.Shown = StateOf(b);
                slot.View.Apply(slot.Shown, instant: true);
                slot.Height = Mathf.Max(slot.View.OverheadLocal.Y, 2f);
                if (!Quiet) _presenter.Raise("building_completed", slot.View.Position, b.Def.Id);
            }
            var state = StateOf(b);
            if (state != slot.Shown)
            {
                var stageChanged = state.Stage != slot.Shown.Stage;
                slot.Shown = state;
                slot.View.Apply(state, instant: Quiet);
                if (stageChanged)
                {
                    // The finished model is taller than its building site: bars and the click box follow.
                    slot.Height = Mathf.Max(slot.View.OverheadLocal.Y, 2f);
                    if (slot.View.IsPlaceholder) WarnOnce($"no model for building '{b.Def.Id}' in assets/models/buildings - showing a placeholder");
                }
            }

            var top = slot.View.Position + new Vector3(0f, slot.Height + 0.5f, 0f);
            var width = Mathf.Clamp(slot.Rect.Size.X * 0.45f, 1.7f, 3.8f);
            if (!b.IsComplete)
            {
                Bars.Add(top, width, 0.2f, state.Progress, ProgressColor);
                top.Y += 0.3f;
            }
            else if (b.ActiveUpgrade != null && b.ActiveUpgrade.Ticks > 0)
            {
                Bars.Add(top + new Vector3(0f, 0.3f, 0f), width, 0.18f, (float)b.UpgradeProgressTicks / b.ActiveUpgrade.Ticks, ProgressColor);
            }
            if (b.Hp < b.MaxHp && (b.IsComplete || b.Hp < slot.DrainHp))
            {
                if (slot.DrainHp < b.Hp) slot.DrainHp = b.Hp;
                slot.DrainHp = Mathf.MoveToward(slot.DrainHp, b.Hp, b.MaxHp * 0.5f * Mathf.Max(gameDt, 0.001f));
                Bars.Add(top, width, slot.IsCastle ? 0.3f : 0.2f, (float)b.Hp / b.MaxHp, BarColor(b.Player), (slot.DrainHp - b.Hp) / b.MaxHp);
            }
            else slot.DrainHp = b.Hp;
            if (slot.Tag.Length > 0 && _rig.Distance < TagMaxDistance)
                Numbers.Tag(top + new Vector3(0f, 0.55f, 0f), slot.Tag, slot.TagColor);
        }
    }

    /// <summary>Slab test; <paramref name="t"/> is the distance along the ray to the entry point, <paramref name="through"/> the length of the ray inside the box.</summary>
    private static bool RayHitsBox(Vector3 origin, Vector3 dir, Aabb box, out float t, out float through)
    {
        through = 0f;
        var tMin = 0f;
        var tMax = float.MaxValue;
        t = 0f;
        for (var axis = 0; axis < 3; axis++)
        {
            var o = origin[axis];
            var d = dir[axis];
            var lo = box.Position[axis];
            var hi = box.End[axis];
            if (Mathf.Abs(d) < 1e-6f)
            {
                if (o < lo || o > hi) return false;
                continue;
            }
            var t0 = (lo - o) / d;
            var t1 = (hi - o) / d;
            if (t0 > t1) (t0, t1) = (t1, t0);
            tMin = Mathf.Max(tMin, t0);
            tMax = Mathf.Min(tMax, t1);
            if (tMin > tMax) return false;
        }
        t = tMin;
        through = tMax - tMin;
        return true;
    }

    private const float PickInset = 0.06f;
    private const float PickHeight = 0.72f;
    private const float PickThrough = 0.45f; // of the box's smaller side: a shorter way through the box counts as clipping its edge

    /// <summary>
    /// The building under a ray from the camera (the mouse picks roofs, not only floors); null if none.
    /// Each building is a box of its footprint and most of its height, which is fatter than the
    /// model near the roof. So a box the ray only clips at an edge (a short way through compared
    /// with the box's size) does not hide what is behind it: the nearest box the ray really goes
    /// through is taken, and only if there is none, the nearest one it clips.
    /// </summary>
    public BuildingSlot? PickBuilding(Vector3 origin, Vector3 direction)
    {
        BuildingSlot? solid = null, clipped = null;
        float solidT = float.MaxValue, clippedT = float.MaxValue;
        direction = direction.Normalized();
        foreach (var slot in _buildings.Values)
        {
            var inset = slot.Rect.Size * PickInset;
            var box = new Aabb(new Vector3(slot.Rect.Position.X + inset.X, 0f, slot.Rect.Position.Y + inset.Y),
                new Vector3(slot.Rect.Size.X - 2f * inset.X, slot.Height * PickHeight, slot.Rect.Size.Y - 2f * inset.Y));
            if (!RayHitsBox(origin, direction, box, out var t, out var through)) continue;
            if (through >= Mathf.Min(box.Size.X, box.Size.Z) * PickThrough)
            {
                if (t < solidT) { solidT = t; solid = slot; }
            }
            else if (t < clippedT) { clippedT = t; clipped = slot; }
        }
        return solid ?? clipped;
    }
}
