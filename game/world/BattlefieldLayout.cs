using System.Collections.Generic;
using Godot;

namespace LaneWars.World;

/// <summary>
/// Where things are on the battlefield, in world metres (sim X → world X, sim Y → world Z,
/// 1 m = 1 unit; see ARCHITECTURE.md §2). Everything visual about the field (ground shader,
/// dressing, camera bounds, castle positions, grid) is derived from this one object.
///
/// The layout comes from game/data/map.json (<see cref="FromData"/>), read with the same
/// geometry rules as the simulation's MapDef: player 0's build zone starts at X = 0, the lane
/// lies between the two zones, sim Y runs from 0 to the field width, and a player's grid
/// columns are counted from that player's own back edge (so player 1 is mirrored along X).
/// <see cref="Provisional"/> is only the fallback when the data file is missing or broken.
/// </summary>
public sealed class BattlefieldLayout
{
    /// <summary>The strip units walk and fight on. X = along the lane, Y = world Z (across).</summary>
    public Rect2 Lane { get; init; }

    /// <summary>
    /// Half the width of the band in the middle of the lane that marching units keep to
    /// (map.json steering.laneHalfWidthMm). The whole <see cref="Lane"/> can be walked on; this
    /// band is where the worn path is drawn. Zero means the full width.
    /// </summary>
    public float LaneHalfWidth { get; init; }

    /// <summary>The worn path: the marching band plus a little air, never wider than the lane.</summary>
    public Rect2 LanePath
    {
        get
        {
            if (LaneHalfWidth <= 0f) return Lane;
            var half = Mathf.Min(LaneHalfWidth + 1f, Lane.Size.Y / 2f);
            return new Rect2(Lane.Position.X, Lane.GetCenter().Y - half, Lane.Size.X, half * 2f);
        }
    }

    /// <summary>True if buildings.json lists a footprint for this id.</summary>
    public bool HasFootprint(string buildingId) => _footprints.ContainsKey(buildingId);

    /// <summary>Build zone of player 0 (low X, left on screen) and player 1 (high X).</summary>
    public Rect2[] BuildZones { get; init; } = new Rect2[2];

    /// <summary>Castle ground-centre per player, on the XZ plane (Y of the vector = world Z).</summary>
    public Vector2[] Castles { get; init; } = new Vector2[2];

    /// <summary>Castle footprint in metres (X along lane, Y across); used by the placeholder only.</summary>
    public Vector2 CastleFootprint { get; private set; } = new(8f, 8f);

    /// <summary>Edge length of one build-grid cell in metres.</summary>
    public float CellSize { get; init; } = 2f;

    /// <summary>Race id per player ("highmark", "verdant"); drives the look of each half.</summary>
    public string[] Races { get; init; } = { "highmark", "verdant" };

    /// <summary>Bounding rectangle of everything playable (lane + both build zones).</summary>
    public Rect2 Playable => Lane.Merge(BuildZones[0]).Merge(BuildZones[1]);

    public Vector2 Centre => Playable.GetCenter();

    /// <summary>World X where the look of one half blends into the other.</summary>
    public float MidX => Lane.GetCenter().X;

    public Vector3 CastleWorld(int player) => new(Castles[player].X, 0f, Castles[player].Y);

    public Vector3 BaseCentreWorld(int player)
    {
        var c = BuildZones[player].GetCenter();
        return new Vector3(c.X, 0f, c.Y);
    }

    public Vector3 CentreWorld => new(Centre.X, 0f, Centre.Y);

    /// <summary>
    /// World position of the centre of a build cell. Columns are counted from the player's own
    /// back edge (the simulation's local grid), rows from low Z.
    /// </summary>
    public Vector3 CellCentreWorld(int player, int col, int row) => FootprintCentreWorld(player, col, row, 1, 1);

    /// <summary>World position of the centre of a footprint whose lowest local cell is (col, row).</summary>
    public Vector3 FootprintCentreWorld(int player, int col, int row, int width, int height)
    {
        var z = BuildZones[player];
        var along = (col + width / 2f) * CellSize;
        var x = player == 0 ? z.Position.X + along : z.End.X - along;
        return new Vector3(x, 0f, z.Position.Y + (row + height / 2f) * CellSize);
    }

    /// <summary>World rectangle (X/Z) covered by a footprint; for the placement preview.</summary>
    public Rect2 FootprintRect(int player, int col, int row, int width, int height)
    {
        var c = FootprintCentreWorld(player, col, row, width, height);
        var size = new Vector2(width, height) * CellSize;
        return new Rect2(new Vector2(c.X, c.Z) - size / 2f, size);
    }

    /// <summary>Footprint of a building in cells, from buildings.json; 2 × 2 when unknown.</summary>
    public Vector2I FootprintCells(string buildingId)
        => _footprints.TryGetValue(buildingId, out var f) ? f : new Vector2I(2, 2);

    private readonly Dictionary<string, Vector2I> _footprints = new();

    public Vector2I GridSize(int player)
    {
        var z = BuildZones[player];
        return new Vector2I(Mathf.RoundToInt(z.Size.X / CellSize), Mathf.RoundToInt(z.Size.Y / CellSize));
    }

    /// <summary>
    /// Reads the layout from the game data directory (map.json for the geometry, buildings.json
    /// for footprints). Returns <see cref="Provisional"/> and prints one warning if map.json
    /// cannot be used. This is the only place in the client that knows the file's field names.
    /// </summary>
    public static BattlefieldLayout FromData(string dataDir = "res://data", string race0 = "highmark", string race1 = "verdant")
    {
        var map = ReadObject($"{dataDir}/map.json");
        if (map is null || !map.ContainsKey("cellSizeMm") || !map.ContainsKey("zoneCols") || !map.ContainsKey("zoneRows")
            || !map.ContainsKey("laneLengthMm"))
        {
            GD.PushWarning($"[layout] {dataDir}/map.json is missing or incomplete; using the provisional battlefield.");
            return Provisional(race0, race1);
        }

        var cell = (float)map["cellSizeMm"].AsDouble() / 1000f;
        var zoneDepth = map["zoneCols"].AsInt32() * cell;
        var width = map["zoneRows"].AsInt32() * cell;
        var laneLength = (float)map["laneLengthMm"].AsDouble() / 1000f;
        var length = 2f * zoneDepth + laneLength;

        var layout = new BattlefieldLayout
        {
            Lane = new Rect2(zoneDepth, 0f, laneLength, width),
            BuildZones = new[] { new Rect2(0f, 0f, zoneDepth, width), new Rect2(length - zoneDepth, 0f, zoneDepth, width) },
            CellSize = cell,
            Races = new[] { race0, race1 },
            LaneHalfWidth = map.TryGetValue("steering", out var steering) && steering.VariantType == Variant.Type.Dictionary
                            && steering.AsGodotDictionary().TryGetValue("laneHalfWidthMm", out var halfWidth)
                ? (float)halfWidth.AsDouble() / 1000f : 0f,
        };

        if (ReadObject($"{dataDir}/buildings.json") is { } buildings && buildings.TryGetValue("buildings", out var list)
            && list.VariantType == Variant.Type.Array)
        {
            foreach (var entry in list.AsGodotArray())
            {
                if (entry.VariantType != Variant.Type.Dictionary) continue;
                var b = entry.AsGodotDictionary();
                if (!b.ContainsKey("id") || !b.ContainsKey("footprint") || b["footprint"].VariantType != Variant.Type.Dictionary) continue;
                var f = b["footprint"].AsGodotDictionary();
                if (f.ContainsKey("w") && f.ContainsKey("h"))
                    layout._footprints[b["id"].AsString()] = new Vector2I(f["w"].AsInt32(), f["h"].AsInt32());
            }
        }

        var castleCell = Vector2I.Zero;
        if (map.TryGetValue("castleCell", out var cc) && cc.VariantType == Variant.Type.Dictionary)
        {
            var d = cc.AsGodotDictionary();
            castleCell = new Vector2I(d.ContainsKey("x") ? d["x"].AsInt32() : 0, d.ContainsKey("y") ? d["y"].AsInt32() : 0);
        }
        for (var player = 0; player < 2; player++)
        {
            var cells = layout.FootprintCells($"{layout.Races[player]}_castle");
            if (!layout._footprints.ContainsKey($"{layout.Races[player]}_castle")) cells = new Vector2I(4, 4);
            var c = layout.FootprintCentreWorld(player, castleCell.X, castleCell.Y, cells.X, cells.Y);
            layout.Castles[player] = new Vector2(c.X, c.Z);
            if (player == 0) layout.CastleFootprint = new Vector2(cells.X, cells.Y) * cell;
        }
        return layout;
    }

    private static Godot.Collections.Dictionary? ReadObject(string path)
    {
        if (!FileAccess.FileExists(path)) return null;
        var parsed = Json.ParseString(FileAccess.GetFileAsString(path));
        return parsed.VariantType == Variant.Type.Dictionary ? parsed.AsGodotDictionary() : null;
    }

    /// <summary>
    /// Fallback numbers, used only without map.json: 80 m lane, 16 m wide; a 24 × 16 m build zone behind each castle;
    /// castles just inside the lane ends. Lane starts at X = 0 like the simulation's low-X side.
    /// </summary>
    public static BattlefieldLayout Provisional(string race0 = "highmark", string race1 = "verdant")
    {
        const float laneLength = 80f, laneWidth = 16f, zoneLength = 24f, zoneWidth = 16f, castleInset = 5f;
        return new BattlefieldLayout
        {
            Lane = new Rect2(0f, -laneWidth / 2f, laneLength, laneWidth),
            BuildZones = new[]
            {
                new Rect2(-zoneLength, -zoneWidth / 2f, zoneLength, zoneWidth),
                new Rect2(laneLength, -zoneWidth / 2f, zoneLength, zoneWidth),
            },
            Castles = new[] { new Vector2(castleInset, 0f), new Vector2(laneLength - castleInset, 0f) },
            CastleFootprint = new Vector2(8f, 8f),
            CellSize = 2f,
            Races = new[] { race0, race1 },
        };
    }

}
