using System;
using UnityEngine;

namespace RealityForge.Navigation
{
    /// <summary>An oriented rectangle on the surface plane: where a real object blocks the way.</summary>
    public struct Footprint
    {
        public Vector2 Center;
        public Vector2 HalfSize;

        /// <summary>Rotation around the surface normal, in radians.</summary>
        public float Angle;

        public Footprint(Vector2 center, Vector2 halfSize, float angle)
        {
            Center = center;
            HalfSize = halfSize;
            Angle = angle;
        }
    }

    /// <summary>Inclusive cell range. Empty when MaxX is below MinX.</summary>
    public struct CellRect
    {
        public int MinX;
        public int MinY;
        public int MaxX;
        public int MaxY;

        public static CellRect Empty => new CellRect { MinX = 0, MinY = 0, MaxX = -1, MaxY = -1 };

        public bool IsEmpty => MaxX < MinX || MaxY < MinY;

        public int CellCount => IsEmpty ? 0 : (MaxX - MinX + 1) * (MaxY - MinY + 1);
    }

    /// <summary>
    /// A walkability grid over a rectangle of the surface, in the surface's own 2D frame (x right, y forward).
    /// Each cell counts how many obstacles cover it, so obstacles can overlap and be added or removed one at a time
    /// without rebuilding the grid. Pure C#, no Unity objects.
    /// </summary>
    public sealed class NavGrid
    {
        readonly ushort[] _cover;

        public NavGrid(Vector2 size, float cellSize)
        {
            if (cellSize <= 0f) throw new ArgumentOutOfRangeException(nameof(cellSize));
            CellSize = cellSize;
            Width = Mathf.Max(1, Mathf.CeilToInt(size.x / cellSize));
            Height = Mathf.Max(1, Mathf.CeilToInt(size.y / cellSize));
            Min = new Vector2(-Width * cellSize * 0.5f, -Height * cellSize * 0.5f);
            _cover = new ushort[Width * Height];
        }

        public int Width { get; }
        public int Height { get; }
        public float CellSize { get; }

        /// <summary>Surface-local position of the outer corner of cell (0, 0). The grid is centred on the surface.</summary>
        public Vector2 Min { get; }

        public int CellCount => _cover.Length;

        /// <summary>Increases whenever any cell changes between blocked and free.</summary>
        public int Version { get; private set; }

        public int BlockedCells { get; private set; }

        public int Index(int x, int y) => y * Width + x;

        public bool InBounds(int x, int y) => x >= 0 && y >= 0 && x < Width && y < Height;

        public bool IsBlocked(int x, int y) => _cover[y * Width + x] > 0;

        public bool IsBlocked(int index) => _cover[index] > 0;

        public bool TryCell(Vector2 local, out int x, out int y)
        {
            x = Mathf.FloorToInt((local.x - Min.x) / CellSize);
            y = Mathf.FloorToInt((local.y - Min.y) / CellSize);
            return InBounds(x, y);
        }

        public Vector2 CellCenter(int x, int y) => new Vector2(Min.x + (x + 0.5f) * CellSize, Min.y + (y + 0.5f) * CellSize);

        /// <summary>Adds the footprint as an obstacle. Returns the cells it touched.</summary>
        public CellRect Add(in Footprint f) => Stamp(f, +1);

        /// <summary>Removes a footprint that was added before. Must be the same footprint.</summary>
        public CellRect Remove(in Footprint f) => Stamp(f, -1);

        public void Clear()
        {
            Array.Clear(_cover, 0, _cover.Length);
            BlockedCells = 0;
            Version++;
        }

        public CellRect Bounds(in Footprint f)
        {
            var cos = Mathf.Cos(f.Angle);
            var sin = Mathf.Sin(f.Angle);
            var ex = Mathf.Abs(cos) * f.HalfSize.x + Mathf.Abs(sin) * f.HalfSize.y;
            var ey = Mathf.Abs(sin) * f.HalfSize.x + Mathf.Abs(cos) * f.HalfSize.y;
            var r = new CellRect
            {
                MinX = Mathf.Max(0, Mathf.FloorToInt((f.Center.x - ex - Min.x) / CellSize)),
                MinY = Mathf.Max(0, Mathf.FloorToInt((f.Center.y - ey - Min.y) / CellSize)),
                MaxX = Mathf.Min(Width - 1, Mathf.FloorToInt((f.Center.x + ex - Min.x) / CellSize)),
                MaxY = Mathf.Min(Height - 1, Mathf.FloorToInt((f.Center.y + ey - Min.y) / CellSize)),
            };
            return r;
        }

        CellRect Stamp(in Footprint f, int delta)
        {
            var r = Bounds(f);
            if (r.IsEmpty) return r;

            var cos = Mathf.Cos(f.Angle);
            var sin = Mathf.Sin(f.Angle);
            var changed = false;
            for (var y = r.MinY; y <= r.MaxY; y++)
            {
                var cy = Min.y + (y + 0.5f) * CellSize - f.Center.y;
                for (var x = r.MinX; x <= r.MaxX; x++)
                {
                    var cx = Min.x + (x + 0.5f) * CellSize - f.Center.x;
                    var u = cx * cos + cy * sin;
                    var v = -cx * sin + cy * cos;
                    if (Mathf.Abs(u) > f.HalfSize.x || Mathf.Abs(v) > f.HalfSize.y) continue;

                    var i = y * Width + x;
                    var before = _cover[i];
                    if (delta > 0)
                    {
                        if (before == ushort.MaxValue) continue;
                        _cover[i] = (ushort)(before + 1);
                        if (before == 0)
                        {
                            BlockedCells++;
                            changed = true;
                        }
                    }
                    else
                    {
                        if (before == 0) continue;
                        _cover[i] = (ushort)(before - 1);
                        if (before == 1)
                        {
                            BlockedCells--;
                            changed = true;
                        }
                    }
                }
            }

            if (changed) Version++;
            return r;
        }
    }
}
