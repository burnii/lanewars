using System;
using System.Collections.Generic;
using System.Text.Json;
using Godot;
using LaneWars.App;
using LaneWars.Render;

namespace LaneWars.World;

/// <summary>
/// The environment around and on the battlefield, scattered from the environment kit in
/// assets/models/env following the recipe of each race's theme (config/themes.json).
///
/// Everything is placed once at start from fixed seeds, so the field looks the same on every
/// run, and drawn with one MultiMesh per model: thousands of props cost a few dozen draw calls.
/// The lane and the build zones stay clean; the only things on the field itself are grass tufts
/// and the flat stones that edge the path. Tufts under a building are hidden with
/// <see cref="SetGroundCleared"/>.
///
/// Terms: the "far" edge of the field is the one away from the camera (low Z), where tall props
/// are welcome; the "near" edge (high Z) is at the camera and only takes low props.
/// </summary>
public sealed partial class Dressing : Node3D
{
    /// <summary>One model of the kit: its mesh parts and how much ground it covers.</summary>
    private sealed class Prop
    {
        public string Id = "";
        public readonly List<(Mesh Mesh, Transform3D Local)> Parts = new();
        public float Radius = 0.5f;
        public float Height = 1f;
        public bool Missing;
    }

    /// <summary>All instances of one model with the same drawing options.</summary>
    private sealed class Batch
    {
        public Prop Prop = null!;
        public bool Thinnable;
        public bool Shadows = true;
        public bool Sway;
        public readonly List<Transform3D> Transforms = new();
        public readonly List<MultiMesh> Meshes = new();
    }

    /// <summary>An edge that layers are laid out along. Mirror is -1 where "along" runs against +X.</summary>
    private readonly record struct Frame(Vector2 Origin, Vector2 Along, Vector2 Outward, float Length, float Mirror);

    /// <summary>Stretches of an edge already taken by a fixed arrangement.</summary>
    private sealed class Reserved
    {
        public readonly List<Vector2> Spans = new();

        public bool Hits(float s, float margin)
        {
            foreach (var span in Spans)
                if (s > span.X - margin && s < span.Y + margin) return true;
            return false;
        }
    }

    private const int Seed = 90417;
    private const float FieldMargin = 0.35f;

    private BattlefieldLayout _layout = null!;
    private RaceTheme[] _themes = null!;
    private Rect2 _field;
    private readonly Dictionary<string, Prop> _props = new();
    private readonly Dictionary<string, Batch> _batches = new();
    private readonly List<(Batch Batch, int Index, Vector2 Position)> _zoneTufts = new();
    private readonly HashSet<(Batch, int)> _hiddenTufts = new();
    private float _density = 1f;
    private ShaderMaterial? _swayMaterial;

    public int PropCount { get; private set; }
    public int BatchCount => _batches.Count;

    public void Build(BattlefieldLayout layout, RaceTheme[] themes)
    {
        Name = "Dressing";
        _layout = layout;
        _themes = themes;
        _field = layout.Playable;
        var midline = RaceTheme.Midline;

        ScatterTufts(ClientConfig.Num(midline, "tuft_blend", 6f));
        LaneRows();
        var farReserved = new[] { new Reserved(), new Reserved() };
        Landmark(midline, farReserved);

        for (var player = 0; player < 2; player++)
        {
            var dressing = themes[player].Dressing;
            if (dressing.ValueKind != JsonValueKind.Object) continue;
            var dir = player == 0 ? 1f : -1f;
            var back = player == 0 ? _field.Position.X : _field.End.X;
            var half = Mathf.Abs(layout.MidX - back);
            var far = new Frame(new Vector2(back, _field.Position.Y), new Vector2(dir, 0), new Vector2(0, -1), half, dir);
            var near = new Frame(new Vector2(back, _field.End.Y), new Vector2(dir, 0), new Vector2(0, 1), half, dir);
            const float overhang = 5f;
            var behind = new Frame(new Vector2(back, _field.Position.Y - overhang), new Vector2(0, 1), new Vector2(-dir, 0),
                _field.Size.Y + overhang * 2f, 1f);

            Layers(dressing, "far", far, farReserved[player], Rng("far", player));
            Layers(dressing, "near", near, new Reserved(), Rng("near", player));
            Layers(dressing, "behind", behind, new Reserved(), Rng("behind", player));
        }
        Backdrop();
        Commit();
    }

    /// <summary>A generator that gives the same numbers on every run and machine (string.GetHashCode does not).</summary>
    private static Random Rng(string section, int player)
    {
        var h = Seed;
        foreach (var c in section) h = unchecked(h * 31 + c);
        return new Random(unchecked(h * 31 + player));
    }

    // ------------------------------------------------------------------ the kit

    private Prop PropOf(string id)
    {
        if (_props.TryGetValue(id, out var prop)) return prop;
        prop = new Prop { Id = id };
        _props[id] = prop;
        var node = ModelLibrary.Instantiate(ModelKind.Env, id);
        if (node == null)
        {
            prop.Missing = true;
            GD.PushWarning($"[dressing] model '{id}' is named in config/themes.json but is not in assets/models/env");
            return prop;
        }
        Aabb? box = null;
        foreach (var mi in TeamColors.FindMeshes(node))
        {
            if (mi.Mesh == null) continue;
            var local = RelativeTransform(mi, node);
            prop.Parts.Add((mi.Mesh, local));
            var b = local * mi.Mesh.GetAabb();
            box = box.HasValue ? box.Value.Merge(b) : b;
        }
        node.Free();
        if (prop.Parts.Count == 0) prop.Missing = true;
        var bounds = ModelLibrary.MetaOf(ModelKind.Env, id)?.Bounds ?? box ?? new Aabb(Vector3.Zero, Vector3.One);
        prop.Radius = Mathf.Max(Mathf.Max(Mathf.Abs(bounds.Position.X), Mathf.Abs(bounds.End.X)),
            Mathf.Max(Mathf.Abs(bounds.Position.Z), Mathf.Abs(bounds.End.Z)));
        prop.Height = Mathf.Max(bounds.End.Y, 0.01f);
        return prop;
    }

    private static Transform3D RelativeTransform(Node3D node, Node3D root)
    {
        var t = Transform3D.Identity;
        Node? n = node;
        while (n != null && n != root)
        {
            if (n is Node3D n3) t = n3.Transform * t;
            n = n.GetParent();
        }
        return t;
    }

    private Batch BatchOf(string id, bool thinnable, bool shadows, bool sway)
    {
        var key = $"{id}|{(thinnable ? 1 : 0)}{(shadows ? 1 : 0)}{(sway ? 1 : 0)}";
        if (_batches.TryGetValue(key, out var batch)) return batch;
        batch = new Batch { Prop = PropOf(id), Thinnable = thinnable, Shadows = shadows, Sway = sway };
        _batches[key] = batch;
        return batch;
    }

    /// <summary>Places one prop; returns its index in its batch, or -1 if the model is missing.</summary>
    private int Place(string id, Vector2 position, float yawDegrees, float scale, bool thinnable = false, bool shadows = true, bool sway = false)
    {
        var batch = BatchOf(id, thinnable, shadows, sway);
        if (batch.Prop.Missing) return -1;
        var basis = new Basis(Vector3.Up, Mathf.DegToRad(yawDegrees)).Scaled(Vector3.One * scale);
        batch.Transforms.Add(new Transform3D(basis, new Vector3(position.X, 0f, position.Y)));
        PropCount++;
        return batch.Transforms.Count - 1;
    }

    /// <summary>Moves a point out of the field if a prop of this size would reach into it.</summary>
    private Vector2 KeepOut(Vector2 p, float radius)
    {
        var grown = _field.Grow(radius + FieldMargin);
        if (!grown.HasPoint(p)) return p;
        var toLeft = p.X - grown.Position.X;
        var toRight = grown.End.X - p.X;
        var toFar = p.Y - grown.Position.Y;
        var toNear = grown.End.Y - p.Y;
        var min = Mathf.Min(Mathf.Min(toLeft, toRight), Mathf.Min(toFar, toNear));
        if (Mathf.IsEqualApprox(min, toFar)) p.Y = grown.Position.Y;
        else if (Mathf.IsEqualApprox(min, toNear)) p.Y = grown.End.Y;
        else if (Mathf.IsEqualApprox(min, toLeft)) p.X = grown.Position.X;
        else p.X = grown.End.X;
        return p;
    }

    private static string Pick(List<(string Id, float Weight)> models, Random rng)
    {
        var total = 0f;
        foreach (var m in models) total += m.Weight;
        var roll = (float)rng.NextDouble() * total;
        foreach (var m in models)
        {
            roll -= m.Weight;
            if (roll <= 0f) return m.Id;
        }
        return models[^1].Id;
    }

    /// <summary>A layer's "max_height" (metres) shrinks any prop that would stand taller; 0 = no limit.</summary>
    private float Capped(string id, float scale, float maxHeight) =>
        maxHeight > 0f ? Mathf.Min(scale, maxHeight / PropOf(id).Height) : scale;

    private static float Between(Vector2 range, Random rng) => Mathf.Lerp(range.X, range.Y, (float)rng.NextDouble());

    private static float YawOf(JsonElement e, Random rng)
    {
        var roll = (float)rng.NextDouble();
        if (e.ValueKind == JsonValueKind.Object && e.TryGetProperty("yaw", out var yaw))
        {
            if (yaw.ValueKind == JsonValueKind.Number) return (roll * 2f - 1f) * yaw.GetSingle();
            if (yaw.ValueKind == JsonValueKind.String && yaw.GetString() == "random") return roll * 360f;
        }
        return 0f;
    }

    // ------------------------------------------------------------------ layers along an edge

    private void Layers(JsonElement dressing, string section, Frame frame, Reserved reserved, Random rng)
    {
        if (!dressing.TryGetProperty(section, out var layers) || layers.ValueKind != JsonValueKind.Array) return;
        // Fixed arrangements first: they reserve their stretch of the edge; rows and clumps fill the rest.
        foreach (var layer in layers.EnumerateArray())
        {
            var type = ClientConfig.Str(layer, "type");
            if (type == "group") Groups(layer, frame, reserved);
            else if (type == "wall") Walls(layer, frame, reserved, rng);
        }
        foreach (var layer in layers.EnumerateArray())
        {
            var type = ClientConfig.Str(layer, "type");
            if (type == "row") Row(layer, frame, reserved, rng);
            else if (type == "clumps") Clumps(layer, frame, reserved, rng);
        }
    }

    private static Vector2 At(Frame f, float along, float outward) => f.Origin + f.Along * along + f.Outward * outward;

    private void Row(JsonElement layer, Frame f, Reserved reserved, Random rng)
    {
        var models = ClientConfig.Weights(layer, "models");
        if (models.Count == 0) return;
        var spacing = ClientConfig.Range(layer, "spacing", new Vector2(4f, 6f));
        var depth = ClientConfig.Range(layer, "depth", new Vector2(1.5f, 7f));
        var scaleRange = ClientConfig.Range(layer, "scale", Vector2.One);
        var maxHeight = ClientConfig.Num(layer, "max_height", 0f);
        for (var s = Between(spacing, rng) * 0.5f; s < f.Length; s += Between(spacing, rng))
        {
            var id = Pick(models, rng);
            var scale = Capped(id, Between(scaleRange, rng), maxHeight);
            var radius = PropOf(id).Radius * scale;
            var d = Between(depth, rng);
            var yaw = YawOf(layer, rng);
            if (reserved.Hits(s, radius * 0.6f)) continue;
            Place(id, KeepOut(At(f, s, d + radius), radius), yaw, scale);
        }
    }

    private void Clumps(JsonElement layer, Frame f, Reserved reserved, Random rng)
    {
        var models = ClientConfig.Weights(layer, "models");
        if (models.Count == 0) return;
        var size = ClientConfig.Range(layer, "size", new Vector2(2f, 6f));
        var gap = ClientConfig.Range(layer, "gap", new Vector2(2.5f, 6f));
        var depth = ClientConfig.Range(layer, "depth", new Vector2(0.8f, 3.5f));
        var scaleRange = ClientConfig.Range(layer, "scale", Vector2.One);
        var spread = ClientConfig.Num(layer, "spread", 2.4f);
        var maxHeight = ClientConfig.Num(layer, "max_height", 0f);
        for (var s = Between(gap, rng) * 0.5f; s < f.Length;)
        {
            var count = Mathf.RoundToInt(Between(size, rng));
            var d0 = Between(depth, rng);
            for (var i = 0; i < count; i++)
            {
                var id = Pick(models, rng);
                var scale = Capped(id, Between(scaleRange, rng), maxHeight);
                var radius = PropOf(id).Radius * scale;
                var along = s + ((float)rng.NextDouble() - 0.5f) * spread;
                var d = Mathf.Clamp(d0 + ((float)rng.NextDouble() - 0.5f) * spread, depth.X, depth.Y);
                var yaw = YawOf(layer, rng);
                if (along < 0f || along > f.Length || reserved.Hits(along, radius)) continue;
                Place(id, KeepOut(At(f, along, d + radius), radius), yaw, scale, thinnable: i > 1);
            }
            s += spread + Between(gap, rng);
        }
    }

    private void Groups(JsonElement layer, Frame f, Reserved reserved)
    {
        if (!layer.TryGetProperty("at", out var at) || at.ValueKind != JsonValueKind.Array) return;
        if (!layer.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array) return;
        var depth = ClientConfig.Num(layer, "depth", 2f);
        var width = ClientConfig.Num(layer, "width", 4f);
        foreach (var position in at.EnumerateArray())
        {
            var s = position.GetSingle() * f.Length;
            if (reserved.Hits(s, width / 2f)) continue;
            reserved.Spans.Add(new Vector2(s - width / 2f, s + width / 2f));
            foreach (var item in items.EnumerateArray())
            {
                var id = ClientConfig.Str(item, "model");
                if (id.Length == 0) continue;
                var offset = ClientConfig.Range(item, "offset", Vector2.Zero);
                // The arrangement is mirrored on the half that runs against +X, so is each prop's turn.
                var yaw = ClientConfig.Num(item, "yaw", 0f) * f.Mirror;
                var radius = PropOf(id).Radius;
                var cols = 1;
                var rows = 1;
                var step = Vector2.Zero;
                if (item.TryGetProperty("grid", out var grid))
                {
                    cols = Mathf.Max((int)ClientConfig.Num(grid, "cols", 1f), 1);
                    rows = Mathf.Max((int)ClientConfig.Num(grid, "rows", 1f), 1);
                    step = ClientConfig.Range(grid, "step", Vector2.Zero);
                }
                for (var r = 0; r < rows; r++)
                    for (var c = 0; c < cols; c++)
                    {
                        var p = At(f, s + offset.X + c * step.X, depth + Mathf.Min(radius, 1.6f) + offset.Y + r * step.Y);
                        Place(id, KeepOut(p, Mathf.Min(radius, 1.0f)), yaw, 1f);
                    }
            }
        }
    }

    /// <summary>
    /// A field wall along an edge that runs in X: pieces end to end, closed by a corner piece at
    /// each end that turns away from the field. The corner model is a pier with arms along +X
    /// and -Z.
    /// </summary>
    private void Walls(JsonElement layer, Frame f, Reserved reserved, Random rng)
    {
        if (!layer.TryGetProperty("at", out var at) || at.ValueKind != JsonValueKind.Array || Mathf.Abs(f.Along.X) < 0.5f) return;
        var models = ClientConfig.Weights(layer, "models");
        if (models.Count == 0) return;
        var segments = ClientConfig.Range(layer, "segments", new Vector2(3f, 5f));
        var depth = ClientConfig.Num(layer, "depth", 1.2f) + 0.3f;
        var end = ClientConfig.Str(layer, "end");
        var length = PropOf(models[0].Id).Radius * 2f;
        var arm = end.Length > 0 ? PropOf(end).Radius : 0f;
        foreach (var position in at.EnumerateArray())
        {
            var count = Mathf.RoundToInt(Between(segments, rng));
            var total = count * length;
            var start = position.GetSingle() * f.Length - total / 2f;
            if (start < arm + 0.5f || start + total > f.Length - arm - 0.5f) continue;
            reserved.Spans.Add(new Vector2(start - arm, start + total + arm));
            for (var i = 0; i < count; i++)
                Place(Pick(models, rng), At(f, start + (i + 0.5f) * length, depth), 0f, 1f);
            if (end.Length == 0) continue;
            var a = At(f, start, depth);
            var b = At(f, start + total, depth);
            var low = a.X < b.X ? a : b;
            var high = a.X < b.X ? b : a;
            var awayIsNear = f.Outward.Y > 0f;
            Place(end, low + new Vector2(-arm + 0.05f, 0f), awayIsNear ? 270f : 0f, 1f);
            Place(end, high + new Vector2(arm - 0.05f, 0f), awayIsNear ? 180f : 90f, 1f);
        }
    }

    // ------------------------------------------------------------------ whole-field layers

    /// <summary>The theme at a world X; around the middle the two are mixed over +/- blend metres.</summary>
    private int SideAt(float x, float blend, Random rng)
    {
        var roll = rng.NextDouble();
        var t = blend <= 0f ? (x < _layout.MidX ? 0f : 1f) : Mathf.SmoothStep(-blend, blend, x - _layout.MidX);
        return roll < t ? 1 : 0;
    }

    private void ScatterTufts(float blend)
    {
        var rng = Rng("tufts", 0);
        const float apron = 26f;
        var area = _field.Grow(apron);
        var per = new float[2];
        var models = new[] { new List<(string, float)>(), new List<(string, float)>() };
        var scales = new[] { Vector2.One, Vector2.One };
        for (var i = 0; i < 2; i++)
        {
            if (_themes[i].Dressing.ValueKind != JsonValueKind.Object || !_themes[i].Dressing.TryGetProperty("tufts", out var tufts)) continue;
            per[i] = ClientConfig.Num(tufts, "per_m2", 0.1f);
            models[i] = ClientConfig.Weights(tufts, "models");
            scales[i] = ClientConfig.Range(tufts, "scale", new Vector2(0.8f, 1.3f));
        }
        var density = Mathf.Max(per[0], per[1]);
        if (density <= 0f) return;
        var cell = 1f / Mathf.Sqrt(density);
        for (var z = area.Position.Y; z < area.End.Y; z += cell)
            for (var x = area.Position.X; x < area.End.X; x += cell)
            {
                var p = new Vector2(x + (float)rng.NextDouble() * cell, z + (float)rng.NextDouble() * cell);
                var side = SideAt(p.X, blend, rng);
                var yaw = (float)rng.NextDouble() * 360f;
                var scale = Between(scales[side], rng);
                var keep = rng.NextDouble() <= per[side] / density;
                if (models[side].Count == 0 || !keep) continue;
                var onField = _field.HasPoint(p);
                var id = Pick(models[side], rng);
                var index = Place(id, p, yaw, scale, thinnable: !onField, shadows: false, sway: true);
                if (index >= 0 && onField && (_layout.BuildZones[0].HasPoint(p) || _layout.BuildZones[1].HasPoint(p)))
                    _zoneTufts.Add((BatchOf(id, false, false, true), index, p));
            }
    }

    private void LaneRows()
    {
        if (_layout.LaneHalfWidth <= 0f) return;
        var path = _layout.LanePath;
        for (var edge = 0; edge < 2; edge++)
        {
            var rng = Rng("lane_row", edge);
            var sign = edge == 0 ? -1f : 1f;
            for (var x = path.Position.X + 0.8f; x < path.End.X - 0.5f;)
            {
                var theme = _themes[SideAt(x, 3f, rng)];
                if (theme.Dressing.ValueKind != JsonValueKind.Object || !theme.Dressing.TryGetProperty("lane_row", out var row))
                {
                    x += 2f;
                    continue;
                }
                var models = ClientConfig.Weights(row, "models");
                var offset = Between(ClientConfig.Range(row, "offset", new Vector2(1.3f, 1.8f)), rng);
                var scale = Between(ClientConfig.Range(row, "scale", Vector2.One), rng);
                var yaw = (float)rng.NextDouble() * 360f;
                if (models.Count > 0)
                {
                    var z = _layout.Lane.GetCenter().Y + sign * (_layout.LaneHalfWidth + offset);
                    Place(Pick(models, rng), new Vector2(x, z), yaw, scale, shadows: false);
                }
                x += Between(ClientConfig.Range(row, "spacing", new Vector2(1.6f, 2.8f)), rng);
            }
        }
    }

    private void Landmark(JsonElement midline, Reserved[] farReserved)
    {
        if (midline.ValueKind != JsonValueKind.Object || !midline.TryGetProperty("landmark", out var landmark)) return;
        var rng = Rng("midline", 0);
        var id = ClientConfig.Str(landmark, "model");
        if (id.Length == 0) return;
        var prop = PropOf(id);
        var depth = Between(ClientConfig.Range(landmark, "depth", new Vector2(2f, 3f)), rng);
        var centre = new Vector2(_layout.MidX, _field.Position.Y - depth - prop.Radius);
        Place(id, centre, ClientConfig.Num(landmark, "yaw", 0f), 1f);
        // Keep both halves' far rows away from it.
        var clear = prop.Radius + 2.5f;
        for (var player = 0; player < 2; player++)
        {
            var half = Mathf.Abs(_layout.MidX - (player == 0 ? _field.Position.X : _field.End.X));
            farReserved[player].Spans.Add(new Vector2(half - clear, half + clear));
        }
        if (!midline.TryGetProperty("around", out var around)) return;
        var models = ClientConfig.Weights(around, "models");
        var count = (int)ClientConfig.Num(around, "count", 6f);
        var radius = ClientConfig.Range(around, "radius", new Vector2(3f, 6f));
        var scales = ClientConfig.Range(around, "scale", Vector2.One);
        for (var i = 0; i < count && models.Count > 0; i++)
        {
            var rockId = Pick(models, rng);
            var scale = Between(scales, rng);
            var angle = Mathf.Tau * (i + (float)rng.NextDouble() * 0.7f) / count;
            var p = centre + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle) * 0.7f) * Between(radius, rng);
            Place(rockId, KeepOut(p, PropOf(rockId).Radius * scale), (float)rng.NextDouble() * 360f, scale);
        }
    }

    /// <summary>The forest and undergrowth outside the bands, thickening with distance from the field.</summary>
    private void Backdrop()
    {
        var rng = Rng("backdrop", 0);
        var trees = new[] { new List<(string, float)>(), new List<(string, float)>() };
        var low = new[] { new List<(string, float)>(), new List<(string, float)>() };
        var startFar = new float[2];
        var startNear = new float[2];
        var treesNear = new float[2];
        var depth = new float[2];
        var treeDensity = new Vector2[2];
        var lowDensity = new float[2];
        var scales = new Vector2[2];
        var maxDensity = 0f;
        var maxDepth = 0f;
        for (var i = 0; i < 2; i++)
        {
            JsonElement b = default;
            if (_themes[i].Dressing.ValueKind == JsonValueKind.Object) _themes[i].Dressing.TryGetProperty("backdrop", out b);
            trees[i] = ClientConfig.Weights(b, "trees");
            low[i] = ClientConfig.Weights(b, "low");
            startFar[i] = ClientConfig.Num(b, "start_far", 7f);
            startNear[i] = ClientConfig.Num(b, "start_near", 9f);
            treesNear[i] = ClientConfig.Num(b, "trees_start_near", startNear[i]);
            depth[i] = ClientConfig.Num(b, "depth", 50f);
            treeDensity[i] = ClientConfig.Range(b, "trees_per_m2", new Vector2(0.01f, 0.04f));
            lowDensity[i] = ClientConfig.Num(b, "low_per_m2", 0.02f);
            scales[i] = ClientConfig.Range(b, "scale", Vector2.One);
            if (b.ValueKind != JsonValueKind.Object) continue;
            maxDensity = Mathf.Max(maxDensity, treeDensity[i].Y + lowDensity[i]);
            maxDepth = Mathf.Max(maxDepth, depth[i]);
        }
        if (maxDensity <= 0f) return;
        var cell = 1f / Mathf.Sqrt(maxDensity);
        var area = _field.Grow(maxDepth);
        const float behindStart = 7.5f;
        for (var z = area.Position.Y; z < area.End.Y; z += cell)
            for (var x = area.Position.X; x < area.End.X; x += cell)
            {
                var p = new Vector2(x + (float)rng.NextDouble() * cell, z + (float)rng.NextDouble() * cell);
                var roll = (float)rng.NextDouble() * maxDensity;
                var scaleRoll = (float)rng.NextDouble();
                var yaw = (float)rng.NextDouble() * 360f;
                var s = SideAt(p.X, 7f, rng);
                var outside = new Vector2(Mathf.Max(Mathf.Max(_field.Position.X - p.X, p.X - _field.End.X), 0f),
                    Mathf.Max(Mathf.Max(_field.Position.Y - p.Y, p.Y - _field.End.Y), 0f)).Length();
                var start = p.Y < _field.Position.Y ? startFar[s] : p.Y > _field.End.Y ? startNear[s] : behindStart;
                if (outside < start || outside > depth[s]) continue;
                var deep = Mathf.SmoothStep(0f, 26f, outside - start);
                var treeShare = Mathf.Lerp(treeDensity[s].X, treeDensity[s].Y, deep);
                var scale = Mathf.Lerp(scales[s].X, scales[s].Y, scaleRoll * (0.4f + 0.6f * deep));
                // At the camera's edge tall props stay further out than the undergrowth, so that
                // no crown stands in the foreground when the view is zoomed in on that edge.
                var tall = p.Y <= _field.End.Y || outside >= treesNear[s];
                if (roll < treeShare && trees[s].Count > 0 && tall)
                    Place(Pick(trees[s], rng), p, yaw, scale, thinnable: outside - start > 4f);
                else if (roll < treeShare + lowDensity[s] && low[s].Count > 0)
                    Place(Pick(low[s], rng), p, yaw, Mathf.Min(scale, 1.2f), thinnable: true);
            }
    }

    // ------------------------------------------------------------------ drawing

    private void Commit()
    {
        var shuffle = new Random(Seed);
        foreach (var batch in _batches.Values)
        {
            if (batch.Transforms.Count == 0 || batch.Prop.Missing) continue;
            if (batch.Thinnable)
            {
                // Random order, so that drawing only the first part thins the scatter evenly.
                for (var i = batch.Transforms.Count - 1; i > 0; i--)
                {
                    var j = shuffle.Next(i + 1);
                    (batch.Transforms[i], batch.Transforms[j]) = (batch.Transforms[j], batch.Transforms[i]);
                }
            }
            foreach (var (mesh, local) in batch.Prop.Parts)
            {
                var mm = new MultiMesh
                {
                    TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                    Mesh = mesh,
                    InstanceCount = batch.Transforms.Count,
                };
                for (var i = 0; i < batch.Transforms.Count; i++) mm.SetInstanceTransform(i, batch.Transforms[i] * local);
                var node = new MultiMeshInstance3D
                {
                    Name = $"{batch.Prop.Id}{(batch.Thinnable ? "_scatter" : "")}",
                    Multimesh = mm,
                    CastShadow = batch.Shadows ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off,
                };
                if (batch.Sway) node.MaterialOverride = SwayMaterial();
                AddChild(node);
                batch.Meshes.Add(mm);
            }
        }
        ApplyDensity();
    }

    /// <summary>Grass blades: lit like the ground they stand on, moving a little in the wind.</summary>
    private ShaderMaterial SwayMaterial()
    {
        if (_swayMaterial != null) return _swayMaterial;
        _swayMaterial = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/prop.gdshader") };
        _swayMaterial.SetShaderParameter("sway_amount", 0.12f);
        _swayMaterial.SetShaderParameter("sway_speed", 1.3f);
        _swayMaterial.SetShaderParameter("normal_up", 0.85f);
        _swayMaterial.SetShaderParameter("vertex_color_srgb", 0f);
        return _swayMaterial;
    }

    /// <summary>1 = everything, lower values thin the scattered part (low quality preset).</summary>
    public void SetDensity(float density)
    {
        _density = Mathf.Clamp(density, 0.05f, 1f);
        ApplyDensity();
    }

    private void ApplyDensity()
    {
        foreach (var batch in _batches.Values)
        {
            if (!batch.Thinnable) continue;
            foreach (var mm in batch.Meshes)
                mm.VisibleInstanceCount = _density >= 0.999f ? -1 : Mathf.CeilToInt(mm.InstanceCount * _density);
        }
    }

    /// <summary>
    /// Hides (or shows again) the grass tufts inside a rectangle of a build zone (world X/Z,
    /// metres). The building view calls this with its footprint when a building appears or goes.
    /// </summary>
    public void SetGroundCleared(Rect2 rect, bool cleared)
    {
        var grown = rect.Grow(0.25f);
        foreach (var (batch, index, position) in _zoneTufts)
        {
            if (!grown.HasPoint(position)) continue;
            var key = (batch, index);
            if (cleared == _hiddenTufts.Contains(key)) continue;
            if (cleared) _hiddenTufts.Add(key);
            else _hiddenTufts.Remove(key);
            var t = batch.Transforms[index];
            if (cleared) t = new Transform3D(t.Basis.Scaled(Vector3.One * 0.0001f), t.Origin + Vector3.Down * 5f);
            for (var part = 0; part < batch.Meshes.Count; part++)
                batch.Meshes[part].SetInstanceTransform(index, t * batch.Prop.Parts[part].Local);
        }
    }
}
