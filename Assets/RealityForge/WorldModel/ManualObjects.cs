using System;
using System.Collections.Generic;
using RealityForge.Core;
using UnityEngine;

namespace RealityForge.WorldModel
{
    /// <summary>
    /// Tap-to-mark (S7-T01): blocks the player puts where a real object stands. They enter the world model like any
    /// tracked object, so proxies, binding and navigation treat them the same. They stay where they are until the
    /// player moves, resizes or deletes them. Registered as a service by <see cref="WorldRuntime"/> so mode UIs can use it.
    /// </summary>
    public sealed class ManualObjects
    {
        /// <summary>Track IDs of marked blocks start here, above the ML tracker's and the marker cards' IDs.</summary>
        public const int TrackIdBase = 2_000_000;

        public const int ClassId = 2000;

        public static readonly Vector3 DefaultSize = new Vector3(0.12f, 0.12f, 0.12f);
        public const float MinSide = 0.03f;
        public const float MaxSide = 1.0f;

        public struct Block
        {
            /// <summary>Stays the same for the block's life. Not the world model's StableId.</summary>
            public int Id;

            public string Label;

            /// <summary>Centre of the block's bottom face, on the desk.</summary>
            public Vector3 Base;

            public float YawDegrees;

            /// <summary>Width, height, depth in meters.</summary>
            public Vector3 Size;
        }

        readonly ObjectRegistry _world;
        readonly List<Block> _blocks = new List<Block>(16);
        readonly List<int> _removed = new List<int>(4);
        int _nextId = 1;
        double _nextFeed;

        public event Action Changed;

        public ManualObjects(ObjectRegistry world)
        {
            _world = world;
        }

        public IReadOnlyList<Block> Blocks => _blocks;

        /// <summary>Observations per second sent to the world model.</summary>
        public float FeedHz { get; set; } = 15f;

        /// <summary>Adds a block standing on the desk at the point. Returns its ID.</summary>
        public int Add(Vector3 basePoint, Vector3 size, float yawDegrees = 0f)
        {
            var id = _nextId++;
            _blocks.Add(new Block { Id = id, Label = "Block " + id, Base = basePoint, YawDegrees = yawDegrees, Size = ClampSize(size) });
            _nextFeed = 0;
            Changed?.Invoke();
            return id;
        }

        public bool TryGet(int id, out Block block)
        {
            var i = IndexOf(id);
            block = i >= 0 ? _blocks[i] : default;
            return i >= 0;
        }

        public bool Move(int id, Vector3 basePoint) => Modify(id, (ref Block b) => b.Base = basePoint);

        public bool Resize(int id, Vector3 size) => Modify(id, (ref Block b) => b.Size = ClampSize(size));

        public bool Rotate(int id, float yawDegrees) => Modify(id, (ref Block b) => b.YawDegrees = yawDegrees);

        public bool Remove(int id)
        {
            var i = IndexOf(id);
            if (i < 0) return false;
            _blocks.RemoveAt(i);
            _removed.Add(id);
            _nextFeed = 0;
            Changed?.Invoke();
            return true;
        }

        /// <summary>Removes every block. Their entities are reported lost on the next Feed.</summary>
        public void Clear()
        {
            if (_blocks.Count == 0) return;
            for (var i = 0; i < _blocks.Count; i++) _removed.Add(_blocks[i].Id);
            _blocks.Clear();
            _nextFeed = 0;
            Changed?.Invoke();
        }

        /// <summary>Track ID the world model knows a block by.</summary>
        public static int TrackIdOf(int blockId) => TrackIdBase + blockId;

        /// <summary>Feeds every block to the world. Call every frame; it throttles itself. Up is the desk normal.</summary>
        public void Feed(Vector3 up, double now)
        {
            for (var i = 0; i < _removed.Count; i++) _world.MarkLost(TrackIdOf(_removed[i]), now);
            _removed.Clear();

            if (now < _nextFeed) return;
            _nextFeed = now + 1.0 / Mathf.Max(1f, FeedHz);
            if (up.sqrMagnitude < 1e-6f) up = Vector3.up;
            up.Normalize();

            for (var i = 0; i < _blocks.Count; i++)
            {
                var b = _blocks[i];
                var rotation = Quaternion.FromToRotation(Vector3.up, up) * Quaternion.Euler(0f, b.YawDegrees, 0f);
                var obs = new ObjectObservation3D
                {
                    TrackId = TrackIdOf(b.Id),
                    ClassId = ClassId,
                    Label = b.Label,
                    Timestamp = now,
                    Position = b.Base + up * (b.Size.y * 0.5f),
                    Orientation = rotation,
                    Extents = b.Size,
                    Confidence3D = 1f,
                    DepthQuality = DepthQuality.Good,
                    UsedDepth = false,
                    ExistenceLogOdds = 6f,
                    PositionSigma = 0.005f,
                    SizeSigma = 0.02f,
                };
                _world.Apply(obs, now);
            }
        }

        delegate void BlockEdit(ref Block block);

        bool Modify(int id, BlockEdit edit)
        {
            var i = IndexOf(id);
            if (i < 0) return false;
            var b = _blocks[i];
            edit(ref b);
            _blocks[i] = b;
            _nextFeed = 0;
            Changed?.Invoke();
            return true;
        }

        int IndexOf(int id)
        {
            for (var i = 0; i < _blocks.Count; i++)
                if (_blocks[i].Id == id) return i;
            return -1;
        }

        static Vector3 ClampSize(Vector3 s) =>
            new Vector3(Mathf.Clamp(Mathf.Abs(s.x), MinSide, MaxSide), Mathf.Clamp(Mathf.Abs(s.y), MinSide, MaxSide), Mathf.Clamp(Mathf.Abs(s.z), MinSide, MaxSide));
    }
}
