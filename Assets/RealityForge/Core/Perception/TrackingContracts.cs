using System;
using System.Collections.Generic;
using UnityEngine;

namespace RealityForge.Core
{
    public enum TrackState
    {
        /// <summary>Seen, but not yet stable enough to trust.</summary>
        Candidate,
        Tracked,
        /// <summary>Not detected for a short while. The box coasts on its last velocity.</summary>
        Occluded,
        /// <summary>Grace period exceeded. Only seen briefly inside the Lost event, then removed.</summary>
        Lost,
    }

    public enum TrackChange
    {
        Confirmed,
        Updated,
        Occluded,
        Reacquired,
        Lost,
    }

    /// <summary>
    /// A persistent 2D track. Objects are pooled and reused, so copy what you need instead of keeping a reference
    /// after the Lost event.
    /// </summary>
    public sealed class TrackedObject2D
    {
        public int TrackId;
        public int ClassId;
        public string Label;
        public TrackState State;

        /// <summary>Smoothed box, extrapolated to the latest tick. Normalized image space, y down.</summary>
        public Rect Box;

        /// <summary>Box at the last measurement, before extrapolation.</summary>
        public Rect MeasuredBox;

        /// <summary>Normalized image units per second.</summary>
        public Vector2 Velocity;

        /// <summary>
        /// Legacy: smoothed detector score, decayed per miss. WorldSpace: the probability that the object exists, derived
        /// from ExistenceLogOdds.
        /// </summary>
        public float Confidence;

        /// <summary>Belief that the object exists, as log-odds (ExistenceModel). Updated in both models, used in WorldSpace.</summary>
        public float ExistenceLogOdds;

        public float Existence => ExistenceModel.Probability(ExistenceLogOdds);
        public int Hits;
        public int MissedUpdates;
        public double FirstSeen;
        public double LastSeen;
        public double LastUpdate;
        public double LastAdvance;

        /// <summary>
        /// Seconds of detection passes that could not have seen this object (it was outside the region looked at, or
        /// too small in it). They do not count toward occlusion or loss. Reset when the object is seen.
        /// </summary>
        public double Excused;

        /// <summary>Number of detector updates the track has lived through.</summary>
        public int Age;

        /// <summary>True once the track was confirmed. Only confirmed tracks raise a Lost event.</summary>
        public bool EverConfirmed;

        public Vector2 Center => Box.center;
    }

    public readonly struct TrackEvent
    {
        public readonly TrackedObject2D Track;
        public readonly TrackChange Change;
        public readonly double Timestamp;

        public TrackEvent(TrackedObject2D track, TrackChange change, double timestamp)
        {
            Track = track;
            Change = change;
            Timestamp = timestamp;
        }
    }

    public interface IObjectTracker
    {
        /// <summary>All live tracks including candidates. Filter by State.</summary>
        IReadOnlyList<TrackedObject2D> Tracks { get; }

        /// <summary>Feeds one detector result. The timestamp is when the frame was captured.</summary>
        void Update(IReadOnlyList<ObjectObservation2D> detections, double timestamp);

        /// <summary>Called every frame between detections. Coasts boxes and applies the occlusion and loss timeouts.</summary>
        void Advance(double now);

        event Action<TrackEvent> Changed;

        long TracksCreated { get; }
        long TracksConfirmed { get; }
        long TracksLost { get; }
        int ConfirmedCount { get; }

        void Reset();
    }
}
