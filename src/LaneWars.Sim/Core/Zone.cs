namespace LaneWars.Sim;

/// <summary>
/// One player's build zone: which cells are occupied, plus two flow fields over the free cells.
/// The exit field leads the owner's units out to the lane; the castle field leads attackers to the castle.
/// Both are plain breadth-first searches over a few hundred cells and are only redone when a building
/// appears or disappears. Everything here is in the owner's local grid (x grows toward the enemy).
/// </summary>
internal sealed class Zone
{
    public const int Unreachable = int.MaxValue;

    public readonly int Owner;
    public readonly int Cols;
    public readonly int Rows;
    public readonly Building?[] Cells;
    public bool Dirty = true;

    private readonly int[] _exitDist;
    private readonly int[] _castleDist;
    private readonly sbyte[] _exitDirX;
    private readonly sbyte[] _exitDirY;
    private readonly sbyte[] _castleDirX;
    private readonly sbyte[] _castleDirY;
    private readonly int[] _queue;
    private readonly int _exitRowFirst;
    private readonly int _exitRowLast;

    /// <param name="exitRowFirst">First row of the lane mouth: the rows of the front column through which the owner's units leave.</param>
    /// <param name="exitRowLast">Last row of the lane mouth.</param>
    public Zone(int owner, int cols, int rows, int exitRowFirst, int exitRowLast)
    {
        Owner = owner;
        Cols = cols;
        Rows = rows;
        _exitRowFirst = exitRowFirst;
        _exitRowLast = exitRowLast;
        int n = cols * rows;
        Cells = new Building?[n];
        _exitDist = new int[n];
        _castleDist = new int[n];
        _exitDirX = new sbyte[n];
        _exitDirY = new sbyte[n];
        _castleDirX = new sbyte[n];
        _castleDirY = new sbyte[n];
        _queue = new int[n];
    }

    public bool InZone(int cx, int cy) => cx >= 0 && cy >= 0 && cx < Cols && cy < Rows;

    public Building? At(int cx, int cy) => InZone(cx, cy) ? Cells[cy * Cols + cx] : null;

    public bool IsFree(int cx, int cy) => InZone(cx, cy) && Cells[cy * Cols + cx] == null;

    public void Clear()
    {
        Array.Clear(Cells);
        Dirty = true;
    }

    public void Occupy(Building b)
    {
        for (int y = 0; y < b.Def.FootprintH; y++)
            for (int x = 0; x < b.Def.FootprintW; x++)
                Cells[(b.Cell.Y + y) * Cols + b.Cell.X + x] = b;
        Dirty = true;
    }

    public void Free(Building b)
    {
        for (int i = 0; i < Cells.Length; i++)
            if (ReferenceEquals(Cells[i], b)) Cells[i] = null;
        Dirty = true;
    }

    public bool IsAreaFree(Cell cell, int w, int h)
    {
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                if (!IsFree(cell.X + x, cell.Y + y)) return false;
        return true;
    }

    /// <summary>
    /// Direction (in local cells) an owner's unit standing in the given cell should walk to leave the zone.
    /// False when the cell is walled in or occupied; the caller then walks straight ahead.
    /// </summary>
    public bool ExitDirection(int cx, int cy, out int dx, out int dy)
    {
        int i = cy * Cols + cx;
        dx = _exitDirX[i];
        dy = _exitDirY[i];
        return _exitDist[i] != Unreachable;
    }

    /// <summary>Direction for an attacker toward the castle. (0,0) with true means "next to the castle".</summary>
    public bool CastleDirection(int cx, int cy, out int dx, out int dy)
    {
        int i = cy * Cols + cx;
        dx = _castleDirX[i];
        dy = _castleDirY[i];
        return _castleDist[i] != Unreachable;
    }

    public void Rebuild(Building? castle)
    {
        Dirty = false;

        // Exit field: the free cells of the front column that open onto the lane are the goals. The base is wider
        // than the lane, so units from the flanks funnel toward that mouth. If the mouth is built shut, any free
        // cell of the front column will do.
        Array.Fill(_exitDist, Unreachable);
        int tail = 0;
        for (int y = _exitRowFirst; y <= _exitRowLast; y++) AddExitGoal(y, ref tail);
        if (tail == 0)
        {
            for (int y = 0; y < Rows; y++) AddExitGoal(y, ref tail);
        }
        Flood(_exitDist, tail);
        Directions(_exitDist, _exitDirX, _exitDirY, goalDx: 1);

        // Castle field: every free cell that touches the castle is a goal.
        Array.Fill(_castleDist, Unreachable);
        tail = 0;
        if (castle != null && castle.IsAlive)
        {
            for (int y = castle.Cell.Y - 1; y <= castle.Cell.Y + castle.Def.FootprintH; y++)
            {
                for (int x = castle.Cell.X - 1; x <= castle.Cell.X + castle.Def.FootprintW; x++)
                {
                    if (!IsFree(x, y)) continue;
                    bool insideX = x >= castle.Cell.X && x < castle.Cell.X + castle.Def.FootprintW;
                    bool insideY = y >= castle.Cell.Y && y < castle.Cell.Y + castle.Def.FootprintH;
                    if (!insideX && !insideY) continue; // corners do not touch an edge
                    int i = y * Cols + x;
                    _castleDist[i] = 0;
                    _queue[tail++] = i;
                }
            }
        }
        Flood(_castleDist, tail);
        Directions(_castleDist, _castleDirX, _castleDirY, goalDx: 0);
    }

    private void AddExitGoal(int row, ref int tail)
    {
        int i = row * Cols + Cols - 1;
        if (Cells[i] != null) return;
        _exitDist[i] = 0;
        _queue[tail++] = i;
    }

    private void Flood(int[] dist, int tail)
    {
        int head = 0;
        while (head < tail)
        {
            int i = _queue[head++];
            int x = i % Cols;
            int y = i / Cols;
            int next = dist[i] + 1;
            if (x > 0) Visit(dist, i - 1, next, ref tail);
            if (x < Cols - 1) Visit(dist, i + 1, next, ref tail);
            if (y > 0) Visit(dist, i - Cols, next, ref tail);
            if (y < Rows - 1) Visit(dist, i + Cols, next, ref tail);
        }
    }

    private void Visit(int[] dist, int i, int value, ref int tail)
    {
        if (Cells[i] != null || dist[i] != Unreachable) return;
        dist[i] = value;
        _queue[tail++] = i;
    }

    // Neighbour offsets, straight moves first so ties prefer them.
    private static readonly sbyte[] StepX = { 1, 0, 0, -1, 1, 1, -1, -1 };
    private static readonly sbyte[] StepY = { 0, -1, 1, 0, -1, 1, -1, 1 };

    private void Directions(int[] dist, sbyte[] dirX, sbyte[] dirY, sbyte goalDx)
    {
        for (int y = 0; y < Rows; y++)
        {
            for (int x = 0; x < Cols; x++)
            {
                int i = y * Cols + x;
                dirX[i] = goalDx;
                dirY[i] = 0;
                int own = dist[i];
                if (own == Unreachable || own == 0) continue;
                int best = own;
                for (int n = 0; n < 8; n++)
                {
                    int nx = x + StepX[n];
                    int ny = y + StepY[n];
                    if (!IsFree(nx, ny)) continue;
                    // A diagonal step must not cut the corner of a building.
                    if (n >= 4 && (!IsFree(nx, y) || !IsFree(x, ny))) continue;
                    int d = dist[ny * Cols + nx];
                    if (d >= best) continue;
                    best = d;
                    dirX[i] = StepX[n];
                    dirY[i] = StepY[n];
                }
            }
        }
    }
}
