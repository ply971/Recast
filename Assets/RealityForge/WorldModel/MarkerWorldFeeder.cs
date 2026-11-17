using System.Collections.Generic;
using RealityForge.Core;
using UnityEngine;

namespace RealityForge.WorldModel
{
    /// <summary>Shape of the block a marker card stands for (S7-T01).</summary>
    [System.Serializable]
    public sealed class MarkerBlockSettings
    {
        /// <summary>A card lower than this above the desk (for example lying on it) still makes a block this tall.</summary>
        public float MinHeight = 0.05f;

        /// <summary>Taller is clamped. A card held high in the air does not make a wall to the ceiling.</summary>
        public float MaxHeight = 0.5f;

        /// <summary>Smallest footprint side, in meters. Objects are usually wider than the card on top of them.</summary>
        public float MinFootprint = 0.12f;

        /// <summary>Added on every side of the footprint.</summary>
        public float FootprintMargin = 0.01f;

        /// <summary>Observations per second sent to the world model. The registry was tuned for a few updates per second.</summary>
        public float FeedHz = 15f;
    }

    /// <summary>
    /// Turns printed marker cards into world entities (S7-T01). A card on top of a book or box stands for a block that
    /// reaches from the card down to the desk, so any object height works without depth or ML. A card that is out of
    /// view keeps its last pose: image tracking cannot tell a hidden card from a removed one, and a game obstacle that
    /// vanished whenever the phone looked away would be worse.
    /// </summary>
    public sealed class MarkerWorldFeeder
    {
        /// <summary>Track IDs of marker cards start here, far above the ML tracker's IDs.</summary>
        public const int TrackIdBase = 1_000_000;

        /// <summary>Class IDs of marker cards start here, outside the detector's class range.</summary>
        public const int ClassIdBase = 1000;

        struct Known
        {
            public int TrackId;
            public int ClassId;
            public string Label;
            public Vector3 Center;
            public Quaternion Rotation;
            public Vector3 Extents;
        }

        readonly ObjectRegistry _world;
        readonly MarkerBlockSettings _s;
        readonly List<MarkerSighting> _sightings = new List<MarkerSighting>(8);
        readonly List<Known> _known = new List<Known>(8);
        double _nextFeed;

        public MarkerWorldFeeder(ObjectRegistry world, MarkerBlockSettings settings = null)
        {
            _world = world;
            _s = settings ?? new MarkerBlockSettings();
        }

        /// <summary>Cards seen at least once since the last Clear.</summary>
        public int KnownCount => _known.Count;

        /// <summary>Cards the platform tracks right now.</summary>
        public int TrackingCount { get; private set; }

        /// <summary>Reads the cards from the provider and feeds the world. Call every frame; it throttles itself.</summary>
        public void Feed(IImageMarkerProvider provider, bool hasDesk, Plane desk, double now)
        {
            if (now < _nextFeed) return;
            _nextFeed = now + 1.0 / Mathf.Max(1f, _s.FeedHz);

            _sightings.Clear();
            provider?.GetMarkers(_sightings);
            TrackingCount = 0;
            for (var i = 0; i < _sightings.Count; i++)
            {
                var m = _sightings[i];
                if (string.IsNullOrEmpty(m.Name)) continue;
                var index = IndexOf(m.Name);
                if (!m.IsTracking) continue;
                TrackingCount++;
                if (!TryBlock(m, hasDesk, desk, _s, out var center, out var rotation, out var extents)) continue;
                if (index < 0)
                {
                    index = _known.Count;
                    _known.Add(new Known { TrackId = TrackIdBase + index, ClassId = ClassIdBase + index, Label = m.Name });
                }

                var k = _known[index];
                k.Center = center;
                k.Rotation = rotation;
                k.Extents = extents;
                _known[index] = k;
            }

            // Every known card is observed each pass, tracked or not, so it never turns Dormant or Lost on time alone.
            for (var i = 0; i < _known.Count; i++)
            {
                var k = _known[i];
                var obs = new ObjectObservation3D
                {
                    TrackId = k.TrackId,
                    ClassId = k.ClassId,
                    Label = k.Label,
                    Timestamp = now,
                    Position = k.Center,
                    Orientation = k.Rotation,
                    Extents = k.Extents,
                    Confidence3D = 1f,
                    DepthQuality = DepthQuality.Good,
                    UsedDepth = false,
                    ExistenceLogOdds = 6f,
                    PositionSigma = 0.01f,
                    SizeSigma = 0.05f,
                };
                _world.Apply(obs, now);
            }
        }

        /// <summary>Forgets every card. The registry is not touched; clear it separately.</summary>
        public void Clear()
        {
            _known.Clear();
            _nextFeed = 0;
            TrackingCount = 0;
        }

        int IndexOf(string name)
        {
            for (var i = 0; i < _known.Count; i++)
                if (string.Equals(_known[i].Label, name, System.StringComparison.Ordinal)) return i;
            return -1;
        }

        /// <summary>
        /// The block a card stands for: footprint under the card, from the desk up to the card. Without a desk plane the
        /// card is taken to lie on the floor of the block, which is the safest guess for a card lying flat.
        /// </summary>
        public static bool TryBlock(in MarkerSighting m, bool hasDesk, Plane desk, MarkerBlockSettings s, out Vector3 center, out Quaternion rotation, out Vector3 extents)
        {
            var up = hasDesk ? desk.normal : Vector3.up;
            if (up.sqrMagnitude < 1e-6f) up = Vector3.up;
            up.Normalize();

            var above = hasDesk ? desk.GetDistanceToPoint(m.Position) : 0f;
            if (float.IsNaN(above) || float.IsNaN(m.Position.x))
            {
                center = default;
                rotation = Quaternion.identity;
                extents = default;
                return false;
            }

            // The block always stands on the desk. A card below the desk means the plane estimate is a little off, or
            // the card is under the table: treat it as lying on the desk.
            var floor = m.Position - up * above;
            if (above < 0f) above = 0f;
            var height = Mathf.Clamp(above, s.MinHeight, s.MaxHeight);
            center = floor + up * (height * 0.5f);

            // Yaw from the card: its forward axis flattened onto the desk, or its normal when the card stands upright.
            var forward = Vector3.ProjectOnPlane(m.Rotation * Vector3.forward, up);
            if (forward.sqrMagnitude < 1e-4f) forward = Vector3.ProjectOnPlane(m.Rotation * Vector3.up, up);
            if (forward.sqrMagnitude < 1e-4f) forward = Vector3.ProjectOnPlane(Vector3.forward, up);
            rotation = Quaternion.LookRotation(forward.normalized, up);

            var width = Mathf.Max(Mathf.Abs(m.Size.x), s.MinFootprint) + 2f * s.FootprintMargin;
            var depth = Mathf.Max(Mathf.Abs(m.Size.y), s.MinFootprint) + 2f * s.FootprintMargin;
            extents = new Vector3(width, height, depth);
            return true;
        }
    }
}
