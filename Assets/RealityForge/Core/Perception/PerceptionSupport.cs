using System.Collections.Generic;
using UnityEngine;

namespace RealityForge.Core
{
    /// <summary>Detector rate per performance preset. Changes real runtime behaviour (PROJECT_SPEC.md section 2.13).</summary>
    public static class PerformancePresets
    {
        public static float DetectorHz(PerformancePreset preset)
        {
            switch (preset)
            {
                case PerformancePreset.BatterySaver: return 5f;
                case PerformancePreset.Quality: return 15f;
                default: return 10f;
            }
        }

        /// <summary>How often tracked objects are re-placed in 3D and their proxies refreshed.</summary>
        public static float FusionHz(PerformancePreset preset)
        {
            switch (preset)
            {
                case PerformancePreset.BatterySaver: return 10f;
                case PerformancePreset.Quality: return 20f;
                default: return 15f;
            }
        }
    }

    /// <summary>
    /// Latest 3D observation per track. Perception writes it, AI Vision and the world model read it.
    /// Fixed capacity dictionary, so steady-state use allocates nothing.
    /// </summary>
    public sealed class ObservationStore
    {
        readonly Dictionary<int, ObjectObservation3D> _items = new Dictionary<int, ObjectObservation3D>(64);

        public int Count => _items.Count;

        public void Set(in ObjectObservation3D observation) => _items[observation.TrackId] = observation;

        public bool TryGet(int trackId, out ObjectObservation3D observation) => _items.TryGetValue(trackId, out observation);

        public bool Remove(int trackId) => _items.Remove(trackId);

        public void Clear() => _items.Clear();
    }

    /// <summary>How a tracked object is drawn in AI Vision. Colour is never the only cue: each state has a marker and a word.</summary>
    public readonly struct TrackStyle
    {
        public readonly Color Color;
        public readonly string Marker;
        public readonly string StateWord;
        public readonly float OutlineWidth;

        TrackStyle(Color color, string marker, string stateWord, float outline)
        {
            Color = color;
            Marker = marker;
            StateWord = stateWord;
            OutlineWidth = outline;
        }

        public static TrackStyle For(TrackState state, bool moving, bool highContrast)
        {
            var width = highContrast ? 6f : 3f;
            switch (state)
            {
                case TrackState.Candidate:
                    return new TrackStyle(new Color(0.75f, 0.75f, 0.75f), "?", "candidate", width * 0.6f);
                case TrackState.Occluded:
                    return new TrackStyle(new Color(1f, 0.72f, 0.15f), "~", "occluded", width);
                case TrackState.Lost:
                    return new TrackStyle(new Color(0.95f, 0.25f, 0.25f), "x", "lost", width);
                default:
                    return moving
                        ? new TrackStyle(new Color(0.2f, 0.85f, 0.95f), ">", "moving", width)
                        : new TrackStyle(new Color(0.3f, 0.9f, 0.4f), "+", "tracked", width);
            }
        }

        /// <summary>A track counts as moving above this speed, in normalized image units per second.</summary>
        public const float MovingSpeed = 0.06f;

        public static bool IsMoving(TrackedObject2D track) => track.Velocity.sqrMagnitude > MovingSpeed * MovingSpeed;
    }
}

namespace RealityForge.Core
{
    /// <summary>
    /// Counts who needs perception running. AI Vision counts as a consumer when it is on. Gameplay acquires it
    /// from Sprint 3. With no consumers the pipeline stays idle, so it costs no battery.
    /// </summary>
    public sealed class PerceptionDemand
    {
        int _count;

        public int Count => _count;

        public bool Any => _count > 0;

        public System.IDisposable Acquire()
        {
            _count++;
            return new Handle(this);
        }

        sealed class Handle : System.IDisposable
        {
            PerceptionDemand _owner;

            public Handle(PerceptionDemand owner)
            {
                _owner = owner;
            }

            public void Dispose()
            {
                if (_owner == null) return;
                _owner._count--;
                _owner = null;
            }
        }
    }
}
