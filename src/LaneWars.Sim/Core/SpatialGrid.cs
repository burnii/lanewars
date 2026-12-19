namespace LaneWars.Sim;

/// <summary>
/// Uniform grid over the battlefield, rebuilt once per tick with a counting sort (no allocation once warm).
/// Units of one cell are stored in id order, so every query visits units in a fixed order.
/// </summary>
internal sealed class SpatialGrid
{
    private readonly int _cellSize;
    public readonly int Cols;
    public readonly int Rows;
    /// <summary>Start index of each cell in <see cref="Items"/>; one extra entry at the end.</summary>
    public readonly int[] CellStart;
    public Unit[] Items = new Unit[256];
    private readonly int[] _fill;

    public SpatialGrid(int lengthMm, int widthMm, int cellSizeMm)
    {
        _cellSize = cellSizeMm;
        Cols = (lengthMm + cellSizeMm - 1) / cellSizeMm;
        Rows = (widthMm + cellSizeMm - 1) / cellSizeMm;
        CellStart = new int[Cols * Rows + 1];
        _fill = new int[Cols * Rows];
    }

    public int CellX(int x)
    {
        int c = x / _cellSize;
        return c < 0 || x < 0 ? 0 : c >= Cols ? Cols - 1 : c;
    }

    public int CellY(int y)
    {
        int c = y / _cellSize;
        return c < 0 || y < 0 ? 0 : c >= Rows ? Rows - 1 : c;
    }

    public void Build(EntityList<Unit> units)
    {
        int count = units.Count;
        if (Items.Length < count) Items = new Unit[Math.Max(count, Items.Length * 2)];
        Array.Clear(CellStart);

        for (int i = 0; i < count; i++)
        {
            var u = units[i];
            int cell = CellY(u.Y) * Cols + CellX(u.X);
            u.GridCell = cell;
            CellStart[cell + 1]++;
        }
        for (int c = 0; c < CellStart.Length - 1; c++) CellStart[c + 1] += CellStart[c];
        Array.Copy(CellStart, _fill, _fill.Length);
        for (int i = 0; i < count; i++)
        {
            var u = units[i];
            Items[_fill[u.GridCell]++] = u;
        }
    }

    public void Clear() => Array.Clear(CellStart);
}
