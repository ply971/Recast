using System.Collections.Generic;
using RealityForge.Core;
using UnityEngine;

namespace RealityForge.WorldModel
{
    /// <summary>
    /// Something that keeps an <see cref="IRealityWorld"/> up to date. The real one is fed by perception. The mock
    /// below replays a script, so games can be tested with no camera and no ML.
    /// </summary>
    public interface IWorldProvider
    {
        IRealityWorld World { get; }

        /// <summary>Advances the world to the given time in seconds. Time never runs backwards.</summary>
        void Update(double now);
    }

    /// <summary>
    /// A scripted world. Describe what happens and when, then call Update or Advance. The same script and the same
    /// times always give the same entities, IDs and events, so tests are deterministic.
    /// </summary>
    public sealed class MockWorldProvider : IWorldProvider
    {
        enum StepKind
        {
            Observe,
            Occlude,
            Lose,
            Surface,
            RemoveSurface,
        }

        struct Step
        {
            public double Time;
            public StepKind Kind;
            public int TrackId;
            public ObjectObservation3D Observation;
            public int SurfaceId;
            public Vector3 Center;
            public Vector2 Size;
            public int Order;
        }

        readonly ObjectRegistry _registry;
        readonly List<Step> _steps = new List<Step>(64);
        int _next;
        int _order;
        bool _sorted = true;

        public MockWorldProvider(WorldSettings settings = null, ClassMap classes = null)
        {
            _registry = new ObjectRegistry(settings, classes);
        }

        public IRealityWorld World => _registry;

        /// <summary>The concrete registry, for tests that need to inspect counters or subscriber counts.</summary>
        public ObjectRegistry Registry => _registry;

        public double Now { get; private set; }

        /// <summary>Simulated detector update rate used when a movement is expanded into observations.</summary>
        public double ObservationInterval { get; set; } = 0.1;

        /// <summary>A horizontal surface appears at the time.</summary>
        public MockWorldProvider Surface(double time, int surfaceId, Vector3 center, Vector2 size)
        {
            Add(new Step { Time = time, Kind = StepKind.Surface, SurfaceId = surfaceId, Center = center, Size = size });
            return this;
        }

        public MockWorldProvider RemoveSurface(double time, int surfaceId)
        {
            Add(new Step { Time = time, Kind = StepKind.RemoveSurface, SurfaceId = surfaceId });
            return this;
        }

        /// <summary>One observation of a track. The first observation of a track number creates the entity.</summary>
        public MockWorldProvider Observe(double time, int trackId, string label, Vector3 position, Vector3 extents, int classId = 0, float confidence = 0.9f)
        {
            Add(new Step
            {
                Time = time,
                Kind = StepKind.Observe,
                TrackId = trackId,
                Observation = new ObjectObservation3D
                {
                    TrackId = trackId,
                    ClassId = classId,
                    Label = label,
                    Timestamp = time,
                    Position = position,
                    Orientation = Quaternion.identity,
                    Extents = extents,
                    Confidence3D = confidence,
                    DepthQuality = DepthQuality.Good,
                    UsedDepth = true,
                    ValidDepthSamples = 100,
                },
            });
            return this;
        }

        /// <summary>The object stays where it is and is seen at the detector rate from start to end.</summary>
        public MockWorldProvider Hold(double start, double end, int trackId, string label, Vector3 position, Vector3 extents, int classId = 0)
        {
            return Slide(start, end, trackId, label, position, position, extents, classId);
        }

        /// <summary>The object moves in a straight line at a constant speed and is seen at the detector rate.</summary>
        public MockWorldProvider Slide(double start, double end, int trackId, string label, Vector3 from, Vector3 to, Vector3 extents, int classId = 0)
        {
            var steps = Mathf.Max(1, Mathf.RoundToInt((float)((end - start) / ObservationInterval)));
            for (var i = 0; i <= steps; i++)
            {
                var t = i / (double)steps;
                Observe(start + (end - start) * t, trackId, label, Vector3.Lerp(from, to, (float)t), extents, classId);
            }

            return this;
        }

        /// <summary>The tracker stops seeing the object for a short while.</summary>
        public MockWorldProvider Occlude(double time, int trackId)
        {
            Add(new Step { Time = time, Kind = StepKind.Occlude, TrackId = trackId });
            return this;
        }

        /// <summary>The grace period is over and the object is gone.</summary>
        public MockWorldProvider Lose(double time, int trackId)
        {
            Add(new Step { Time = time, Kind = StepKind.Lose, TrackId = trackId });
            return this;
        }

        public void Update(double now)
        {
            if (now < Now) return;
            Now = now;
            if (!_sorted)
            {
                _steps.Sort((a, b) =>
                {
                    var c = a.Time.CompareTo(b.Time);
                    return c != 0 ? c : a.Order.CompareTo(b.Order);
                });
                _sorted = true;
            }

            while (_next < _steps.Count && _steps[_next].Time <= now)
            {
                Run(_steps[_next]);
                _next++;
            }

            _registry.Tick(now);
        }

        /// <summary>Moves time forward in fixed steps, so movement detection sees a realistic frame rate.</summary>
        public void Advance(double seconds, double step = 0.05)
        {
            var end = Now + seconds;
            var t = Now;
            while (t + step < end)
            {
                t += step;
                Update(t);
            }

            Update(end);
        }

        /// <summary>Forgets everything and replays the same script from time zero.</summary>
        public void Restart()
        {
            _registry.Clear();
            _next = 0;
            Now = 0;
        }

        void Add(Step step)
        {
            step.Order = _order++;
            _steps.Add(step);
            _sorted = false;
        }

        void Run(in Step s)
        {
            switch (s.Kind)
            {
                case StepKind.Observe:
                    _registry.Apply(s.Observation, s.Time);
                    break;
                case StepKind.Occlude:
                    _registry.MarkOccluded(s.TrackId, s.Time);
                    break;
                case StepKind.Lose:
                    _registry.MarkLost(s.TrackId, s.Time);
                    break;
                case StepKind.Surface:
                    _registry.SetSurface(s.SurfaceId, SurfaceType.HorizontalUp, s.Center, Quaternion.identity, s.Size);
                    break;
                case StepKind.RemoveSurface:
                    _registry.RemoveSurface(s.SurfaceId);
                    break;
            }
        }
    }
}
