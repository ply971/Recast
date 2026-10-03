using System;

namespace RealityForge.Perception
{
    /// <summary>
    /// Minimum-cost assignment (Hungarian algorithm with potentials, O(n^3)). With many similar objects close together,
    /// greedy best-first matching can take one good pair and force several bad ones; this finds the assignment with the
    /// lowest total cost. Buffers grow to the largest problem seen and are then reused, so solving allocates nothing.
    /// </summary>
    public sealed class HungarianSolver
    {
        float[] _cost = Array.Empty<float>();
        float[] _u = Array.Empty<float>();
        float[] _v = Array.Empty<float>();
        float[] _minv = Array.Empty<float>();
        int[] _p = Array.Empty<int>();
        int[] _way = Array.Empty<int>();
        bool[] _used = Array.Empty<bool>();
        int[] _rowToCol = Array.Empty<int>();
        int _n;

        /// <summary>Prepares an n by n problem. Every cost starts at the given value.</summary>
        public void Reset(int n, float fill)
        {
            _n = n;
            var size = (n + 1) * (n + 1);
            if (_cost.Length < size) _cost = new float[size];
            if (_u.Length < n + 1)
            {
                _u = new float[n + 1];
                _v = new float[n + 1];
                _minv = new float[n + 1];
                _p = new int[n + 1];
                _way = new int[n + 1];
                _used = new bool[n + 1];
                _rowToCol = new int[n + 1];
            }

            for (var i = 0; i < size; i++) _cost[i] = fill;
        }

        /// <summary>Cost of assigning row to column, both zero based.</summary>
        public void Set(int row, int col, float cost) => _cost[(row + 1) * (_n + 1) + col + 1] = cost;

        public float Get(int row, int col) => _cost[(row + 1) * (_n + 1) + col + 1];

        /// <summary>Column assigned to the row after Solve, zero based.</summary>
        public int ColumnOf(int row) => _rowToCol[row + 1] - 1;

        public void Solve()
        {
            var n = _n;
            var stride = n + 1;
            for (var i = 0; i <= n; i++)
            {
                _u[i] = 0f;
                _v[i] = 0f;
                _p[i] = 0;
                _way[i] = 0;
            }

            for (var i = 1; i <= n; i++)
            {
                _p[0] = i;
                var j0 = 0;
                for (var j = 0; j <= n; j++)
                {
                    _minv[j] = float.PositiveInfinity;
                    _used[j] = false;
                }

                do
                {
                    _used[j0] = true;
                    var i0 = _p[j0];
                    var delta = float.PositiveInfinity;
                    var j1 = 0;
                    for (var j = 1; j <= n; j++)
                    {
                        if (_used[j]) continue;
                        var cur = _cost[i0 * stride + j] - _u[i0] - _v[j];
                        if (cur < _minv[j])
                        {
                            _minv[j] = cur;
                            _way[j] = j0;
                        }

                        if (_minv[j] < delta)
                        {
                            delta = _minv[j];
                            j1 = j;
                        }
                    }

                    for (var j = 0; j <= n; j++)
                    {
                        if (_used[j])
                        {
                            _u[_p[j]] += delta;
                            _v[j] -= delta;
                        }
                        else
                        {
                            _minv[j] -= delta;
                        }
                    }

                    j0 = j1;
                }
                while (_p[j0] != 0);

                do
                {
                    var j1 = _way[j0];
                    _p[j0] = _p[j1];
                    j0 = j1;
                }
                while (j0 != 0);
            }

            for (var j = 1; j <= n; j++) _rowToCol[_p[j]] = j;
        }
    }
}
