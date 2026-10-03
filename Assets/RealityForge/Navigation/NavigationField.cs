using System;
using System.Collections.Generic;
using System.Diagnostics;
using RealityForge.Core;
using RealityForge.WorldModel;
using UnityEngine;

namespace RealityForge.Navigation
{
    /// <summary>
    /// The tabletop navigation field of a mode scene (S3-T06). A grid lies over the primary surface. Real objects with
    /// an obstacle role are stamped into it. When the world reports that an object moved, only that object is
    /// restamped, within a per-frame time budget. If the surface is lost the field goes empty; if it moves or changes
    /// size the grid is rebuilt. Registered as INavigationField for games.
    /// </summary>
    [DefaultExecutionOrder(90)]
    public sealed class NavigationField : MonoBehaviour, INavigationField
    {
        struct Stamp
        {
            public Footprint Footprint;
            public bool Active;
        }

        [SerializeField] float _cellSize = 0.025f;
        [SerializeField] float _agentRadius = 0.03f;
        [SerializeField] float _budgetMs = 1f;
        [SerializeField] int _maxExpansions = 30000;
        [SerializeField] string[] _blockingTags = { "obstacle", "cover", "blocker" };

        /// <summary>Objects whose base is higher than this above the surface, such as one held in the air, do not block.</summary>
        [SerializeField] float _maxBaseHeight = 0.15f;

        const float SurfaceMoveTolerance = 0.02f;
        const float SurfaceAngleTolerance = 2f;

        readonly Dictionary<int, Stamp> _stamps = new Dictionary<int, Stamp>(32);
        readonly Queue<int> _queue = new Queue<int>(64);
        readonly HashSet<int> _queued = new HashSet<int>();
        readonly List<Vector2> _local = new List<Vector2>(64);
        readonly List<Vector3> _scratchPath = new List<Vector3>(64);
        readonly List<RealWorldObjectEntity> _entities = new List<RealWorldObjectEntity>(32);
        readonly List<Vector3> _lastPath = new List<Vector3>(64);
        readonly Stopwatch _budget = new Stopwatch();

        IRealityWorld _world;
        NavGrid _grid;
        GridPathfinder _finder;
        int _surfaceId = -1;
        Vector3 _surfaceCenter;
        Quaternion _surfaceRotation = Quaternion.identity;
        Quaternion _surfaceInverse = Quaternion.identity;
        Vector2 _surfaceSize;
        int _publishedGridVersion = -1;
        bool _surfaceChanged;
        bool _registered;

        public event Action<NavigationChange> ObstaclesChanged;

        public bool IsReady => _grid != null;
        public int Version { get; private set; }
        public NavGrid Grid => _grid;
        public int PendingUpdates => _queue.Count;
        public int ObstacleCount { get; private set; }

        /// <summary>The last path handed out, for the debug view.</summary>
        public IReadOnlyList<Vector3> LastPath => _lastPath;

        public float CellSize
        {
            get => _cellSize;
            set => _cellSize = Mathf.Max(0.005f, value);
        }

        public float AgentRadius
        {
            get => _agentRadius;
            set => _agentRadius = Mathf.Max(0f, value);
        }

        public float BudgetMs
        {
            get => _budgetMs;
            set => _budgetMs = value;
        }

        void OnEnable()
        {
            var services = Services.Current;
            services.Unregister<INavigationField>();
            services.Register<INavigationField>(this);
            _registered = true;
        }

        void OnDisable()
        {
            Bind(null);
            DropGrid();
            if (_registered)
            {
                var services = Services.Current;
                if (services.TryGet<INavigationField>(out var current) && ReferenceEquals(current, this)) services.Unregister<INavigationField>();
                _registered = false;
            }
        }

        void Update()
        {
            Services.Current.TryGet(out IRealityWorld world);
            if (!ReferenceEquals(world, _world)) Bind(world);
            Step();
        }

        /// <summary>One update: follow the surface, then restamp moved obstacles within the budget. Tests call it directly.</summary>
        public void Step()
        {
            if (_world == null) return;
            SyncSurface();
            if (_grid != null) ProcessQueue();
            Publish();
        }

        public void Bind(IRealityWorld world)
        {
            if (_world != null)
            {
                _world.NavigationDirty -= OnDirty;
                _world.ObjectAdded -= OnEntity;
                _world.ObjectLost -= OnEntity;
                _world.ObjectRemoved -= OnEntity;
            }

            _world = world;
            DropGrid();
            if (_world == null) return;
            _world.NavigationDirty += OnDirty;
            _world.ObjectAdded += OnEntity;
            _world.ObjectLost += OnEntity;
            _world.ObjectRemoved += OnEntity;
        }

        // ---- Queries ----

        public PathResult RequestPath(Vector3 start, Vector3 goal, List<Vector3> path)
        {
            path.Clear();
            if (_grid == null) return PathResult.NoSurface;

            var result = _finder.Find(ToLocal(start), ToLocal(goal), _local);
            for (var i = 0; i < _local.Count; i++) path.Add(ToWorld(_local[i]));

            _lastPath.Clear();
            for (var i = 0; i < path.Count; i++) _lastPath.Add(path[i]);
            return result;
        }

        public bool HasPath(Vector3 start, Vector3 goal) => RequestPath(start, goal, _scratchPath) == PathResult.Found;

        public bool IsWalkable(Vector3 point)
        {
            if (_grid == null || !_grid.TryCell(ToLocal(point), out var x, out var y)) return false;
            return !_grid.IsBlocked(x, y);
        }

        /// <summary>The footprint an entity currently occupies in the grid. False when it does not block.</summary>
        public bool TryGetFootprint(int stableId, out Footprint footprint)
        {
            if (_stamps.TryGetValue(stableId, out var stamp) && stamp.Active)
            {
                footprint = stamp.Footprint;
                return true;
            }

            footprint = default;
            return false;
        }

        /// <summary>Copies every obstacle footprint into the list, for the debug view. Allocates nothing.</summary>
        public void GetFootprints(List<Footprint> results)
        {
            results.Clear();
            foreach (var pair in _stamps)
                if (pair.Value.Active) results.Add(pair.Value.Footprint);
        }

        public Vector3 SurfaceNormal => _surfaceRotation * Vector3.up;

        public Vector2 ToLocal(Vector3 world)
        {
            var local = _surfaceInverse * (world - _surfaceCenter);
            return new Vector2(local.x, local.z);
        }

        public Vector3 ToWorld(Vector2 local) => _surfaceCenter + _surfaceRotation * new Vector3(local.x, 0f, local.y);

        // ---- Surface ----

        void SyncSurface()
        {
            var surface = _world.GetPrimarySurface();
            if (surface == null)
            {
                if (_grid != null)
                {
                    DropGrid();
                    _surfaceChanged = true;
                }

                return;
            }

            if (_grid != null && surface.SurfaceId == _surfaceId && !Moved(surface)) return;

            _surfaceId = surface.SurfaceId;
            _surfaceCenter = surface.Center;
            _surfaceRotation = surface.Rotation;
            _surfaceInverse = Quaternion.Inverse(surface.Rotation);
            _surfaceSize = surface.Size;

            var width = Mathf.Max(1, Mathf.CeilToInt(surface.Size.x / _cellSize));
            var height = Mathf.Max(1, Mathf.CeilToInt(surface.Size.y / _cellSize));
            if (_grid == null || _grid.Width != width || _grid.Height != height || !Mathf.Approximately(_grid.CellSize, _cellSize))
            {
                _grid = new NavGrid(surface.Size, _cellSize);
                _finder = new GridPathfinder(_grid) { MaxExpansions = _maxExpansions };
            }
            else
            {
                _grid.Clear();
            }

            _stamps.Clear();
            ObstacleCount = 0;
            _queue.Clear();
            _queued.Clear();
            _world.GetObjects(_entities, ObjectQuery.Active);
            for (var i = 0; i < _entities.Count; i++) Enqueue(_entities[i].StableId);
            _surfaceChanged = true;
        }

        bool Moved(SurfaceEntity s)
        {
            if (Vector3.Distance(s.Center, _surfaceCenter) > SurfaceMoveTolerance) return true;
            if (Quaternion.Angle(s.Rotation, _surfaceRotation) > SurfaceAngleTolerance) return true;
            return Mathf.Abs(s.Size.x - _surfaceSize.x) > SurfaceMoveTolerance || Mathf.Abs(s.Size.y - _surfaceSize.y) > SurfaceMoveTolerance;
        }

        void DropGrid()
        {
            _grid = null;
            _finder = null;
            _surfaceId = -1;
            _stamps.Clear();
            _queue.Clear();
            _queued.Clear();
            _lastPath.Clear();
            ObstacleCount = 0;
            _publishedGridVersion = -1;
        }

        // ---- Obstacles ----

        void OnDirty(NavigationDirtyEvent e) => Enqueue(e.StableId);

        void OnEntity(RealWorldObjectEntity e) => Enqueue(e.StableId);

        void Enqueue(int stableId)
        {
            if (_queued.Add(stableId)) _queue.Enqueue(stableId);
        }

        void ProcessQueue()
        {
            if (_queue.Count == 0) return;
            _budget.Restart();
            var budgetTicks = (long)(_budgetMs * Stopwatch.Frequency / 1000.0);

            // Always make progress, even with a zero budget, so a busy frame cannot starve the field forever.
            do
            {
                var id = _queue.Dequeue();
                _queued.Remove(id);
                Restamp(id);
            }
            while (_queue.Count > 0 && _budget.ElapsedTicks < budgetTicks);
        }

        void Restamp(int stableId)
        {
            var had = _stamps.TryGetValue(stableId, out var old) && old.Active;
            var footprint = default(Footprint);
            var wants = _world.TryGetObject(stableId, out var e) && Blocks(e) && TryFootprint(e, out footprint);
            if (had && wants && Same(old.Footprint, footprint)) return;

            if (had)
            {
                _grid.Remove(old.Footprint);
                ObstacleCount--;
            }

            if (wants)
            {
                _grid.Add(footprint);
                _stamps[stableId] = new Stamp { Footprint = footprint, Active = true };
                ObstacleCount++;
            }
            else
            {
                _stamps.Remove(stableId);
            }
        }

        static bool Same(in Footprint a, in Footprint b) =>
            a.Center == b.Center && a.HalfSize == b.HalfSize && Mathf.Approximately(a.Angle, b.Angle);

        bool Blocks(RealWorldObjectEntity e)
        {
            if (!e.IsActive) return false;
            for (var i = 0; i < _blockingTags.Length; i++)
                if (e.HasTag(_blockingTags[i])) return true;
            return false;
        }

        bool TryFootprint(RealWorldObjectEntity e, out Footprint footprint)
        {
            var local = _surfaceInverse * (e.Position - _surfaceCenter);
            footprint = default;
            if (local.y - e.Extents.y * 0.5f > _maxBaseHeight) return false;

            var right = _surfaceInverse * e.Rotation * Vector3.right;
            footprint = new Footprint(
                new Vector2(local.x, local.z),
                new Vector2(Mathf.Abs(e.Extents.x) * 0.5f + _agentRadius, Mathf.Abs(e.Extents.z) * 0.5f + _agentRadius),
                Mathf.Atan2(right.z, right.x));
            return true;
        }

        void Publish()
        {
            var gridVersion = _grid?.Version ?? -1;
            if (!_surfaceChanged && gridVersion == _publishedGridVersion) return;

            var surfaceChanged = _surfaceChanged;
            _surfaceChanged = false;
            _publishedGridVersion = gridVersion;
            Version++;
            ObstaclesChanged?.Invoke(new NavigationChange(Version, surfaceChanged));
        }
    }
}
