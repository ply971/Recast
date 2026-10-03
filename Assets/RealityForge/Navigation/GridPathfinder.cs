using System.Collections.Generic;
using UnityEngine;

namespace RealityForge.Navigation
{
    /// <summary>
    /// A* over a NavGrid with eight neighbours and no corner cutting, followed by line-of-sight smoothing so paths are
    /// straight where the desk is open. Every buffer is sized once for the grid, so a search allocates nothing.
    /// </summary>
    public sealed class GridPathfinder
    {
        const float Diagonal = 1.41421356f;

        static readonly int[] StepX = { 1, -1, 0, 0, 1, 1, -1, -1 };
        static readonly int[] StepY = { 0, 0, 1, -1, 1, -1, 1, -1 };

        readonly NavGrid _grid;
        readonly float[] _g;
        readonly int[] _parent;
        readonly int[] _seen;
        readonly int[] _closed;
        readonly int[] _heap;
        readonly float[] _heapKey;
        readonly int[] _heapPos;
        readonly List<int> _cells;
        int _heapCount;
        int _generation;

        public GridPathfinder(NavGrid grid)
        {
            _grid = grid;
            var n = grid.CellCount;
            _g = new float[n];
            _parent = new int[n];
            _seen = new int[n];
            _closed = new int[n];
            _heap = new int[n];
            _heapKey = new float[n];
            _heapPos = new int[n];
            _cells = new List<int>(Mathf.Max(64, grid.Width + grid.Height) * 2);
        }

        public NavGrid Grid => _grid;

        /// <summary>Cells expanded by the last search, for profiling.</summary>
        public int Expanded { get; private set; }

        /// <summary>How far, in cells, a blocked start or goal may be moved to reach free space.</summary>
        public int SnapRadius { get; set; } = 3;

        /// <summary>Largest number of cells one search may expand. Zero means the whole grid.</summary>
        public int MaxExpansions { get; set; }

        /// <summary>Finds a path in surface-local coordinates. The list gets waypoints from start to goal.</summary>
        public PathResult Find(Vector2 start, Vector2 goal, List<Vector2> path)
        {
            path.Clear();
            Expanded = 0;
            if (!_grid.TryCell(start, out var sx, out var sy) || !_grid.TryCell(goal, out var gx, out var gy)) return PathResult.OutsideField;
            var goalBlocked = _grid.IsBlocked(gx, gy);
            if (!Snap(ref sx, ref sy)) return PathResult.StartBlocked;
            if (!Snap(ref gx, ref gy)) return PathResult.GoalBlocked;
            // A snapped goal must remain outside the obstacle, including the same-cell fast path.
            if (goalBlocked) goal = _grid.CellCenter(gx, gy);

            var startIndex = _grid.Index(sx, sy);
            var goalIndex = _grid.Index(gx, gy);
            if (startIndex == goalIndex)
            {
                path.Add(start);
                path.Add(goal);
                return PathResult.Found;
            }

            NextGeneration();
            _heapCount = 0;
            Open(startIndex, 0f, Heuristic(sx, sy, gx, gy), -1);

            var limit = MaxExpansions > 0 ? MaxExpansions : _grid.CellCount;
            while (_heapCount > 0)
            {
                var current = Pop();
                if (current == goalIndex)
                {
                    Build(goalIndex, start, goal, path);
                    return PathResult.Found;
                }

                _closed[current] = _generation;
                if (++Expanded > limit) return PathResult.Budget;

                var cx = current % _grid.Width;
                var cy = current / _grid.Width;
                var baseCost = _g[current];
                for (var k = 0; k < 8; k++)
                {
                    var nx = cx + StepX[k];
                    var ny = cy + StepY[k];
                    if (!_grid.InBounds(nx, ny) || _grid.IsBlocked(nx, ny)) continue;
                    if (k >= 4 && (_grid.IsBlocked(cx + StepX[k], cy) || _grid.IsBlocked(cx, cy + StepY[k]))) continue;

                    var next = _grid.Index(nx, ny);
                    if (_closed[next] == _generation) continue;
                    var cost = baseCost + (k >= 4 ? Diagonal : 1f);
                    if (_seen[next] == _generation && cost >= _g[next]) continue;
                    Open(next, cost, cost + Heuristic(nx, ny, gx, gy), current);
                }
            }

            return PathResult.NoPath;
        }

        /// <summary>
        /// True when a straight line between two surface-local points crosses no blocked cell. Walks exactly the cells the
        /// line passes through. Where it passes through a cell corner, both side cells must be free, like A* diagonals.
        /// </summary>
        public bool LineOfSight(Vector2 a, Vector2 b)
        {
            if (!_grid.TryCell(a, out var x, out var y) || !_grid.TryCell(b, out var tx, out var ty)) return false;
            if (_grid.IsBlocked(x, y) || _grid.IsBlocked(tx, ty)) return false;

            var cell = _grid.CellSize;
            var ax = (a.x - _grid.Min.x) / cell;
            var ay = (a.y - _grid.Min.y) / cell;
            var dx = (b.x - a.x) / cell;
            var dy = (b.y - a.y) / cell;
            var stepX = dx > 0f ? 1 : dx < 0f ? -1 : 0;
            var stepY = dy > 0f ? 1 : dy < 0f ? -1 : 0;
            var tDeltaX = stepX != 0 ? 1f / Mathf.Abs(dx) : float.PositiveInfinity;
            var tDeltaY = stepY != 0 ? 1f / Mathf.Abs(dy) : float.PositiveInfinity;
            var tMaxX = stepX > 0 ? (x + 1 - ax) * tDeltaX : stepX < 0 ? (ax - x) * tDeltaX : float.PositiveInfinity;
            var tMaxY = stepY > 0 ? (y + 1 - ay) * tDeltaY : stepY < 0 ? (ay - y) * tDeltaY : float.PositiveInfinity;

            const float Tie = 1e-5f;
            var guard = Mathf.Abs(tx - x) + Mathf.Abs(ty - y) + 2;
            while ((x != tx || y != ty) && guard-- > 0)
            {
                if (tMaxX < tMaxY - Tie)
                {
                    x += stepX;
                    tMaxX += tDeltaX;
                }
                else if (tMaxY < tMaxX - Tie)
                {
                    y += stepY;
                    tMaxY += tDeltaY;
                }
                else
                {
                    if (!_grid.InBounds(x + stepX, y) || _grid.IsBlocked(x + stepX, y)) return false;
                    if (!_grid.InBounds(x, y + stepY) || _grid.IsBlocked(x, y + stepY)) return false;
                    x += stepX;
                    y += stepY;
                    tMaxX += tDeltaX;
                    tMaxY += tDeltaY;
                }

                if (!_grid.InBounds(x, y) || _grid.IsBlocked(x, y)) return false;
            }

            return true;
        }

        static float Heuristic(int x, int y, int gx, int gy)
        {
            var dx = Mathf.Abs(x - gx);
            var dy = Mathf.Abs(y - gy);
            return dx > dy ? dx - dy + Diagonal * dy : dy - dx + Diagonal * dx;
        }

        /// <summary>Moves a blocked cell to the nearest free cell within the snap radius, ring by ring.</summary>
        bool Snap(ref int x, ref int y)
        {
            if (!_grid.IsBlocked(x, y)) return true;
            for (var r = 1; r <= SnapRadius; r++)
            {
                var bestX = -1;
                var bestY = -1;
                var best = int.MaxValue;
                for (var dy = -r; dy <= r; dy++)
                {
                    for (var dx = -r; dx <= r; dx++)
                    {
                        if (Mathf.Abs(dx) != r && Mathf.Abs(dy) != r) continue;
                        var nx = x + dx;
                        var ny = y + dy;
                        if (!_grid.InBounds(nx, ny) || _grid.IsBlocked(nx, ny)) continue;
                        var d = dx * dx + dy * dy;
                        if (d >= best) continue;
                        best = d;
                        bestX = nx;
                        bestY = ny;
                    }
                }

                if (bestX < 0) continue;
                x = bestX;
                y = bestY;
                return true;
            }

            return false;
        }

        void Build(int goalIndex, Vector2 start, Vector2 goal, List<Vector2> path)
        {
            // Walk back from the goal, keeping only cells where the direction changes. A straight run of cells never
            // needs a waypoint in its middle, so line of sight is only tested between these corners.
            _cells.Clear();
            var lastDx = int.MinValue;
            var lastDy = int.MinValue;
            var prev = goalIndex;
            _cells.Add(goalIndex);
            for (var c = _parent[goalIndex]; c != -1; c = _parent[c])
            {
                var ddx = c % _grid.Width - prev % _grid.Width;
                var ddy = c / _grid.Width - prev / _grid.Width;
                if (ddx != lastDx || ddy != lastDy)
                {
                    if (prev != goalIndex && _cells[_cells.Count - 1] != prev) _cells.Add(prev);
                    lastDx = ddx;
                    lastDy = ddy;
                }

                prev = c;
            }

            if (_cells[_cells.Count - 1] != prev) _cells.Add(prev);
            var n = _cells.Count;

            // _cells now runs goal corner, turns..., start cell. Greedy line of sight from the start forward.
            path.Add(start);
            var anchor = start;
            var startCell = CellCenterOf(_cells[n - 1]);
            if (!LineOfSight(start, startCell))
            {
                anchor = startCell;
                path.Add(anchor);
            }

            for (var i = n - 2; i >= 0; i--)
            {
                if (LineOfSight(anchor, CellCenterOf(_cells[i]))) continue;
                anchor = CellCenterOf(_cells[i + 1]);
                path.Add(anchor);
            }

            var goalCell = CellCenterOf(_cells[0]);
            var goalFree = _grid.TryCell(goal, out var gx, out var gy) && !_grid.IsBlocked(gx, gy);
            if (goalFree && LineOfSight(anchor, goal))
            {
                path.Add(goal);
                return;
            }

            if (anchor != goalCell) path.Add(goalCell);
            if (goalFree && LineOfSight(goalCell, goal)) path.Add(goal);
        }

        Vector2 CellCenterOf(int index) => _grid.CellCenter(index % _grid.Width, index / _grid.Width);

        void NextGeneration()
        {
            _generation++;
            if (_generation != int.MaxValue) return;
            System.Array.Clear(_seen, 0, _seen.Length);
            System.Array.Clear(_closed, 0, _closed.Length);
            _generation = 1;
        }

        // ---- Indexed binary heap keyed by f = g + h ----

        void Open(int cell, float g, float f, int parent)
        {
            _g[cell] = g;
            _parent[cell] = parent;
            if (_seen[cell] == _generation && _heapPos[cell] >= 0)
            {
                _heapKey[_heapPos[cell]] = f;
                Up(_heapPos[cell]);
                return;
            }

            _seen[cell] = _generation;
            var i = _heapCount++;
            _heap[i] = cell;
            _heapKey[i] = f;
            _heapPos[cell] = i;
            Up(i);
        }

        int Pop()
        {
            var top = _heap[0];
            _heapPos[top] = -1;
            _heapCount--;
            if (_heapCount > 0)
            {
                _heap[0] = _heap[_heapCount];
                _heapKey[0] = _heapKey[_heapCount];
                _heapPos[_heap[0]] = 0;
                Down(0);
            }

            return top;
        }

        void Up(int i)
        {
            while (i > 0)
            {
                var p = (i - 1) >> 1;
                if (_heapKey[p] <= _heapKey[i]) break;
                Swap(i, p);
                i = p;
            }
        }

        void Down(int i)
        {
            while (true)
            {
                var l = i * 2 + 1;
                if (l >= _heapCount) return;
                var r = l + 1;
                var m = r < _heapCount && _heapKey[r] < _heapKey[l] ? r : l;
                if (_heapKey[i] <= _heapKey[m]) return;
                Swap(i, m);
                i = m;
            }
        }

        void Swap(int a, int b)
        {
            var ca = _heap[a];
            var cb = _heap[b];
            _heap[a] = cb;
            _heap[b] = ca;
            var k = _heapKey[a];
            _heapKey[a] = _heapKey[b];
            _heapKey[b] = k;
            _heapPos[cb] = a;
            _heapPos[ca] = b;
        }
    }
}
