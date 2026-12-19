using System;
using System.Collections.Generic;
using Godot;
using LaneWars.Ui;

namespace LaneWars.Game;

public enum NumberKind { Damage, DamageStrong, DamageWeak, Heal, Gold }

/// <summary>
/// Numbers that rise from a spot in the world: damage, healing, bounty gold. Drawn in screen
/// space so they stay readable at any zoom. To stay readable in big fights the numbers for one
/// target are summed into one entry while it is fresh, the count is capped, and from far away
/// only large numbers are shown. Limits come from config/client.json ("numbers").
/// </summary>
public sealed partial class FloatingNumbers : Control
{
    private sealed class Entry
    {
        public long Key;
        public Vector3 World;
        public int Amount;
        public NumberKind Kind;
        public float Age;
        public float Pop;
        public float Jitter;
    }

    private readonly List<Entry> _entries = new();
    private readonly Dictionary<long, Entry> _fresh = new();
    private readonly Stack<Entry> _pool = new();
    private Camera3D? _camera;
    private readonly Random _rng = new(7);
    private const int TagSize = 17;

    /// <summary>Switches damage and healing numbers on or off; gold pops stay.</summary>
    public bool ShowDamage = true;
    public int MaxEntries = 70;
    public float Lifetime = 0.95f;
    public float MergeWindow = 0.45f;
    /// <summary>Beyond this camera distance, damage below <see cref="FarMinimum"/> is not shown.</summary>
    public float FarDistance = 75f;
    public int FarMinimum = 40;
    /// <summary>Game speed: numbers age with game time.</summary>
    public float TimeScale = 1f;

    public int Count => _entries.Count;

    private readonly List<(Vector3 World, string Text, Color Color)> _tags = new();
    /// <summary>Small standing labels above buildings ("+20%", "needs a Farm"); filled anew every frame.</summary>
    public int TagCount => _tags.Count;

    public void BeginTags()
    {
        if (_tags.Count > 0) QueueRedraw();
        _tags.Clear();
    }

    public void Tag(Vector3 world, string text, Color color)
    {
        _tags.Add((world, text, color));
        QueueRedraw();
    }

    public override void _Ready()
    {
        Name = "FloatingNumbers";
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        var config = App.ClientConfig.Section("numbers");
        ShowDamage = App.ClientConfig.Flag(config, "damage", true);
        MaxEntries = (int)App.ClientConfig.Num(config, "max", MaxEntries);
        Lifetime = App.ClientConfig.Num(config, "seconds", Lifetime);
        MergeWindow = App.ClientConfig.Num(config, "merge_seconds", MergeWindow);
        FarDistance = App.ClientConfig.Num(config, "far_distance", FarDistance);
        FarMinimum = (int)App.ClientConfig.Num(config, "far_minimum", FarMinimum);
    }

    public void SetCamera(Camera3D camera) => _camera = camera;

    public void Clear()
    {
        foreach (var e in _entries) _pool.Push(e);
        _entries.Clear();
        _fresh.Clear();
    }

    /// <param name="key">What the number belongs to (an entity id); numbers of one key and kind are summed.</param>
    /// <param name="cameraDistance">Current zoom, for the far-away filter.</param>
    /// <param name="follow">A merged number moves to the newest hit (one target); false keeps it where it first appeared (an area hit).</param>
    public void Add(int key, Vector3 world, int amount, NumberKind kind, float cameraDistance, bool follow = true)
    {
        if (amount <= 0) return;
        var isGold = kind == NumberKind.Gold;
        if (!isGold && !ShowDamage) return;
        var group = kind is NumberKind.Heal ? 1 : isGold ? 2 : 0;
        var k = ((long)key << 2) | (uint)group;
        if (_fresh.TryGetValue(k, out var e) && e.Age < MergeWindow)
        {
            e.Amount += amount;
            if (follow) e.World = world;
            e.Pop = 1f;
            // The strongest verdict wins the colour.
            if (kind == NumberKind.DamageStrong || (kind == NumberKind.Damage && e.Kind == NumberKind.DamageWeak)) e.Kind = kind;
            return;
        }
        if (!isGold && cameraDistance > FarDistance && amount < FarMinimum) return;
        if (_entries.Count >= MaxEntries)
        {
            if (!isGold) return; // gold is rare and matters; damage in a crowd does not
            Recycle(0);
        }
        e = _pool.Count > 0 ? _pool.Pop() : new Entry();
        e.Key = k; e.World = world; e.Amount = amount; e.Kind = kind; e.Age = 0f; e.Pop = 1f;
        e.Jitter = ((float)_rng.NextDouble() - 0.5f) * 26f;
        _entries.Add(e);
        _fresh[k] = e;
    }

    private void Recycle(int index)
    {
        var e = _entries[index];
        if (_fresh.TryGetValue(e.Key, out var f) && f == e) _fresh.Remove(e.Key);
        _entries.RemoveAt(index);
        _pool.Push(e);
    }

    public override void _Process(double delta)
    {
        if (_entries.Count == 0) return;
        var dt = (float)delta * Mathf.Max(TimeScale, 0f);
        for (var i = _entries.Count - 1; i >= 0; i--)
        {
            var e = _entries[i];
            e.Age += dt;
            e.Pop = Mathf.Max(0f, e.Pop - (float)delta * 6f);
            if (e.Age >= Lifetime) Recycle(i);
        }
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_camera == null) return;
        var font = UiTheme.BodyBold;
        foreach (var tag in _tags)
        {
            if (_camera.IsPositionBehind(tag.World)) continue;
            var at = _camera.UnprojectPosition(tag.World);
            var w = font.GetStringSize(tag.Text, HorizontalAlignment.Left, -1, TagSize).X;
            var p = new Vector2(at.X - w / 2f, at.Y);
            DrawStringOutline(font, p, tag.Text, HorizontalAlignment.Left, -1, TagSize, 5, new Color(0.04f, 0.05f, 0.08f, 0.85f * tag.Color.A));
            DrawString(font, p, tag.Text, HorizontalAlignment.Left, -1, TagSize, tag.Color);
        }
        foreach (var e in _entries)
        {
            if (_camera.IsPositionBehind(e.World)) continue;
            var t = e.Age / Lifetime;
            var screen = _camera.UnprojectPosition(e.World);
            var rise = 46f * (1f - (1f - t) * (1f - t));
            var gold = e.Kind == NumberKind.Gold;
            var size = gold ? 24 : e.Kind == NumberKind.DamageStrong ? 24 : e.Kind == NumberKind.DamageWeak ? 17 : 20;
            if (!gold && e.Amount >= 150) size += 5;
            size = (int)(size * (1f + 0.35f * e.Pop));
            var color = e.Kind switch
            {
                NumberKind.DamageStrong => new Color("ffd75a"),
                NumberKind.DamageWeak => new Color("b9bfcc"),
                NumberKind.Heal => new Color("7fe58a"),
                NumberKind.Gold => new Color("ffd24a"),
                _ => new Color("fff6e6"),
            };
            var alpha = t < 0.7f ? 1f : 1f - (t - 0.7f) / 0.3f;
            color.A = alpha;
            var text = e.Kind is NumberKind.Heal or NumberKind.Gold ? $"+{e.Amount}" : e.Amount.ToString();
            var width = font.GetStringSize(text, HorizontalAlignment.Left, -1, size).X;
            var pos = new Vector2(screen.X - width / 2f + e.Jitter, screen.Y - rise);
            DrawStringOutline(font, pos, text, HorizontalAlignment.Left, -1, size, 6, new Color(0.04f, 0.05f, 0.08f, alpha * 0.9f));
            DrawString(font, pos, text, HorizontalAlignment.Left, -1, size, color);
        }
    }
}
