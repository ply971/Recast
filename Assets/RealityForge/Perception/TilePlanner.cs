using UnityEngine;

namespace RealityForge.Perception
{
    /// <summary>
    /// Chooses which part of the camera picture the next detection looks at. Squeezing the whole picture into the
    /// model's 416-pixel input makes desk objects a few dozen pixels wide, and small models miss them. Tiles give the
    /// model more pixels per object (the idea behind slicing-aided inference, SAHI). Whole-frame passes stay in the
    /// cycle for large objects and whenever a tracked object is about to expire.
    /// </summary>
    public sealed class TilePlanner
    {
        readonly Rect[] _tiles;
        int _step;
        int _tileIndex;

        /// <param name="columns">Tiles across.</param>
        /// <param name="rows">Tiles down.</param>
        /// <param name="overlap">Share of a tile that overlaps its neighbour, so objects on a seam are whole in one tile.</param>
        /// <param name="tilesBetweenFull">How many tile passes run between two whole-frame passes.</param>
        public TilePlanner(int columns = 2, int rows = 2, float overlap = 0.2f, int tilesBetweenFull = 2)
        {
            columns = Mathf.Max(1, columns);
            rows = Mathf.Max(1, rows);
            TilesBetweenFull = Mathf.Max(0, tilesBetweenFull);
            _tiles = new Rect[columns * rows];
            var w = 1f / (columns - (columns - 1) * overlap);
            var h = 1f / (rows - (rows - 1) * overlap);
            for (var r = 0; r < rows; r++)
            {
                for (var c = 0; c < columns; c++)
                {
                    var x = columns == 1 ? 0f : c * (1f - w) / (columns - 1);
                    var y = rows == 1 ? 0f : r * (1f - h) / (rows - 1);
                    _tiles[r * columns + c] = new Rect(x, y, w, h);
                }
            }
        }

        public static Rect Full => new Rect(0f, 0f, 1f, 1f);

        public int TilesBetweenFull { get; }
        public int TileCount => _tiles.Length;
        public Rect Tile(int index) => _tiles[index];

        /// <summary>The region for the next detection, normalized with y down. forceFull asks for the whole frame.</summary>
        public Rect Next(bool forceFull)
        {
            if (forceFull || TilesBetweenFull == 0 || _step == 0)
            {
                _step = 1;
                return Full;
            }

            var tile = _tiles[_tileIndex];
            _tileIndex = (_tileIndex + 1) % _tiles.Length;
            _step = _step >= TilesBetweenFull ? 0 : _step + 1;
            return tile;
        }

        public void Reset()
        {
            _step = 0;
            _tileIndex = 0;
        }
    }
}
