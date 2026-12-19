using System.Collections.Generic;
using Godot;
using LaneWars.Render;
using LaneWars.Sim;
using LaneWars.World;

namespace LaneWars.Game;

public sealed partial class MatchView
{
    private sealed class ShotView
    {
        public int Id;
        public string Key = "";
        public Node3D Node = null!;
        public Vector3 OriginOffset;   // from the ground point of the shooter to where the projectile leaves it
        public float TargetHeight;     // where it lands on the target
        public float Arc;              // metres at the top of the flight
        public string AttackType = "";
        public string SourceDef = "";
        public Vector3 Last;
        public bool Placed;
    }

    private readonly Dictionary<int, ShotView> _shots = new();
    private readonly Dictionary<string, Stack<Node3D>> _shotPool = new();
    private readonly List<int> _shotsGone = new();
    private Node3D _shotRoot = null!;

    private void ClearProjectiles()
    {
        foreach (var shot in _shots.Values) Release(shot);
        _shots.Clear();
    }

    private Node3D AcquireShot(string typeId, int player, out string key)
    {
        key = $"{typeId}|{player}";
        if (_shotPool.TryGetValue(key, out var pool) && pool.Count > 0)
        {
            var reused = pool.Pop();
            reused.Visible = true;
            return reused;
        }
        var node = ModelLibrary.Instantiate(ModelKind.Projectile, typeId, TeamColors.OfPlayer(player));
        if (node == null)
        {
            WarnOnce($"no model for projectile '{typeId}' in assets/models/projectiles - showing a ball");
            node = new MeshInstance3D
            {
                Mesh = new SphereMesh { Radius = 0.16f, Height = 0.32f, RadialSegments = 8, Rings = 4 },
                MaterialOverride = new StandardMaterial3D { AlbedoColor = Palette.Parchment },
            };
        }
        node.Name = typeId;
        _shotRoot.AddChild(node);
        return node;
    }

    private void Release(ShotView shot)
    {
        shot.Node.Visible = false;
        if (!_shotPool.TryGetValue(shot.Key, out var pool)) _shotPool[shot.Key] = pool = new Stack<Node3D>();
        pool.Push(shot.Node);
    }

    private void OnProjectileFired(Match match, in ProjectileFiredEvent e)
    {
        if (_shots.ContainsKey(e.ProjectileId)) return;
        var shot = new ShotView
        {
            Id = e.ProjectileId,
            Arc = e.Type.ArcHeightMm * 0.001f,
            SourceDef = _defById.GetValueOrDefault(e.SourceId, ""),
            TargetHeight = 1.0f,
        };
        shot.Node = AcquireShot(e.Type.Id, e.Player, out shot.Key);
        shot.Node.Visible = false; // placed by the next frame
        if (e.SourceIsBuilding)
        {
            var h = _buildings.TryGetValue(e.SourceId, out var slot) ? slot.Height * 0.75f : 4f;
            shot.OriginOffset = new Vector3(0f, h, 0f);
            shot.AttackType = _data.FindBuilding(shot.SourceDef)?.Attack?.AttackTypeId ?? "";
        }
        else
        {
            if (_unitViews.TryGetValue(e.SourceId, out var v))
                shot.OriginOffset = new Basis(Vector3.Up, v.Yaw) * v.Kind.Origin;
            else shot.OriginOffset = new Vector3(0f, 1.2f, 0f);
            shot.AttackType = _data.FindUnit(shot.SourceDef)?.Attack?.AttackTypeId ?? "";
        }
        if (e.TargetIsBuilding) shot.TargetHeight = _buildings.TryGetValue(e.TargetId, out var target) ? Mathf.Min(target.Height * 0.45f, 2.4f) : 1.5f;
        else if (_unitViews.TryGetValue(e.TargetId, out var tv)) shot.TargetHeight = tv.Kind.Overhead * 0.55f;
        _shots[e.ProjectileId] = shot;
        if (!e.SourceIsBuilding) CheckTiming(e.SourceId, match.Tick);
        if (!Quiet) _presenter.Raise("projectile_fired", W(e.X, e.Y) + shot.OriginOffset, shot.SourceDef);
    }

    private void OnProjectileHit(in ProjectileHitEvent e)
    {
        var attackType = "";
        var sourceDef = "";
        var height = 1.0f;
        if (_shots.Remove(e.ProjectileId, out var shot))
        {
            attackType = shot.AttackType;
            sourceDef = shot.SourceDef;
            height = shot.TargetHeight;
            Release(shot);
        }
        if (Quiet) return;
        var targetDef = _defById.GetValueOrDefault(e.TargetId, "");
        var armor = e.TargetId == 0 ? "" : e.TargetIsBuilding
            ? _data.FindBuilding(targetDef)?.ArmorTypeId ?? ""
            : _data.FindUnit(targetDef)?.ArmorTypeId ?? "";
        if (e.TargetId == 0) height = 0.1f;
        _presenter.Raise("projectile_hit", W(e.X, e.Y) + new Vector3(0f, height, 0f), attackType, armor, attacker: sourceDef, target: targetDef);
    }

    private void SyncProjectiles(Match match, float alpha)
    {
        if (_shots.Count == 0) return;
        _shotsGone.Clear();
        foreach (var shot in _shots.Values)
        {
            if (!match.Projectiles.TryGet(shot.Id, out var p))
            {
                // Gone without a hit event: the round ended under it.
                _shotsGone.Add(shot.Id);
                continue;
            }
            var x = Mathf.Lerp(p.PrevX, p.X, alpha);
            var y = Mathf.Lerp(p.PrevY, p.Y, alpha);
            float tx = p.TargetX - p.StartX, ty = p.TargetY - p.StartY;
            var total = Mathf.Sqrt(tx * tx + ty * ty);
            float cx = x - p.StartX, cy = y - p.StartY;
            var f = total > 1f ? Mathf.Clamp(Mathf.Sqrt(cx * cx + cy * cy) / total, 0f, 1f) : 1f;
            var pos = new Vector3(x * 0.001f, 0f, y * 0.001f)
                      + shot.OriginOffset * (1f - f)
                      + new Vector3(0f, shot.TargetHeight * f + shot.Arc * 4f * f * (1f - f), 0f);
            var node = shot.Node;
            if (!shot.Placed)
            {
                // First frame: point it at the target; afterwards it follows its own path.
                shot.Placed = true;
                shot.Last = pos - new Vector3(tx, 0f, ty).Normalized() * 0.1f;
                node.Visible = true;
            }
            var step = pos - shot.Last;
            if (step.LengthSquared() > 1e-6f)
            {
                var dir = step.Normalized();
                var up = Mathf.Abs(dir.Y) > 0.98f ? Vector3.Forward : Vector3.Up;
                node.Basis = Basis.LookingAt(dir, up, useModelFront: true);
            }
            node.Position = pos;
            shot.Last = pos;
        }
        foreach (var id in _shotsGone)
        {
            if (_shots.Remove(id, out var shot)) Release(shot);
        }
    }
}
