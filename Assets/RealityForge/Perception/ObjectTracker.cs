using System;
using System.Collections.Generic;
using RealityForge.Core;
using UnityEngine;

namespace RealityForge.Perception
{
    [Serializable]
    public sealed class TrackerSettings
    {
        /// <summary>Consecutive-ish detections needed before a candidate becomes a tracked object.</summary>
        public int ConfirmHits = 3;

        /// <summary>Smoothed confidence needed to confirm, and to keep a track once confirmed (hysteresis).</summary>
        public float ConfidenceHigh = 0.45f;

        public float ConfidenceLow = 0.25f;
        public float ConfidenceSmoothing = 0.5f;

        /// <summary>How much of a new measurement replaces the prediction. 1 follows detections exactly.</summary>
        public float BoxSmoothing = 0.6f;

        public float VelocitySmoothing = 0.5f;

        /// <summary>Minimum overlap to associate a detection with a track.</summary>
        public float MinIou = 0.2f;

        /// <summary>Fast small objects can leave the overlap gate. Centers closer than this many box diagonals still match, with a low score.</summary>
        public float CenterGateDiagonals = 0.75f;

        /// <summary>Unseen for this long: the track is Occluded and coasts.</summary>
        public float OccludeAfterSeconds = 0.35f;

        /// <summary>Unseen for this long: the track is Lost. This is the grace period before a proxy would be dropped.</summary>
        public float LostAfterSeconds = 1.2f;

        public int CandidateDropAfterMisses = 2;
        public int MaxTracks = 32;

        /// <summary>A detection overlapping an existing same-class track by more than this is treated as a duplicate.</summary>
        public float DuplicateIou = 0.7f;

        public float MaxSpeedPerSecond = 3f;
        public float VelocityDecayPerMiss = 0.85f;
    }

    /// <summary>
    /// IoU tracker with constant-velocity prediction and greedy one-to-one association. Keeps IDs stable
    /// across the low detector rate, smooths boxes, and lets an object hide briefly without a new ID.
    /// Track objects and working lists are pooled, so steady-state updates allocate nothing.
    /// </summary>
    public sealed class ObjectTracker : IObjectTracker
    {
        struct Pair
        {
            public int Track;
            public int Detection;
            public float Score;
        }

        readonly TrackerSettings _s;
        readonly List<TrackedObject2D> _tracks = new List<TrackedObject2D>(32);
        readonly Stack<TrackedObject2D> _pool = new Stack<TrackedObject2D>(32);
        readonly List<Pair> _pairs = new List<Pair>(128);
        readonly List<int> _removeScratch = new List<int>(16);
        // Object motion left after camera compensation. Keep the public image-space velocity unchanged.
        readonly Dictionary<int, Vector2> _residualVelocities = new Dictionary<int, Vector2>(32);
        bool[] _trackMatched = new bool[32];
        bool[] _detMatched = new bool[64];
        int _nextId = 1;

        public event Action<TrackEvent> Changed;

        public ObjectTracker(TrackerSettings settings = null)
        {
            _s = settings ?? new TrackerSettings();
        }

        public IReadOnlyList<TrackedObject2D> Tracks => _tracks;

        /// <summary>Optional ego-motion aware prediction. Null keeps the plain 2D constant-velocity model.</summary>
        public ITrackPredictor Predictor { get; set; }
        public long TracksCreated { get; private set; }
        public long TracksConfirmed { get; private set; }
        public long TracksLost { get; private set; }

        public int ConfirmedCount
        {
            get
            {
                var n = 0;
                for (var i = 0; i < _tracks.Count; i++)
                    if (_tracks[i].State == TrackState.Tracked || _tracks[i].State == TrackState.Occluded) n++;
                return n;
            }
        }

        public int SubscriberCount => Changed?.GetInvocationList().Length ?? 0;

        public void Reset()
        {
            for (var i = _tracks.Count - 1; i >= 0; i--) Release(_tracks[i]);
            _tracks.Clear();
            _nextId = 1;
            TracksCreated = TracksConfirmed = TracksLost = 0;
        }

        // ---- Detector update ----

        public void Update(IReadOnlyList<ObjectObservation2D> detections, double timestamp)
        {
            var detCount = detections?.Count ?? 0;
            EnsureCapacity(_tracks.Count, detCount);

            // 1. Association candidates: same class, overlap with the track predicted to the capture time.
            _pairs.Clear();
            for (var t = 0; t < _tracks.Count; t++)
            {
                var track = _tracks[t];
                var predicted = Predict(track, timestamp);
                for (var d = 0; d < detCount; d++)
                {
                    var det = detections[d];
                    if (det.ClassId != track.ClassId) continue;
                    var score = Score(predicted, det.Box);
                    if (score > 0f) _pairs.Add(new Pair { Track = t, Detection = d, Score = score });
                }
            }

            SortPairsDescending();

            Array.Clear(_trackMatched, 0, _tracks.Count);
            Array.Clear(_detMatched, 0, detCount);

            // 2. Greedy one-to-one assignment, best score first.
            for (var i = 0; i < _pairs.Count; i++)
            {
                var p = _pairs[i];
                if (_trackMatched[p.Track] || _detMatched[p.Detection]) continue;
                _trackMatched[p.Track] = true;
                _detMatched[p.Detection] = true;
                ApplyMatch(_tracks[p.Track], detections[p.Detection], timestamp);
            }

            // 3. Unmatched tracks coast and may go Occluded or Lost.
            for (var t = 0; t < _tracks.Count; t++)
                if (!_trackMatched[t]) ApplyMiss(_tracks[t], timestamp);

            // 4. Unmatched detections start candidates, unless they duplicate a track that was just matched.
            for (var d = 0; d < detCount; d++)
            {
                if (_detMatched[d]) continue;
                var det = detections[d];
                if (det.Confidence < _s.ConfidenceLow) continue;
                if (IsDuplicate(det)) continue;
                if (_tracks.Count >= _s.MaxTracks) break;
                Spawn(det, timestamp);
            }

            RemoveFinished(timestamp);
        }

        // ---- Per-frame coasting ----

        public void Advance(double now)
        {
            for (var i = 0; i < _tracks.Count; i++)
            {
                var t = _tracks[i];
                t.LastAdvance = now;
                t.Box = Predict(t, now);

                var unseen = now - t.LastSeen;
                if (t.State == TrackState.Tracked && unseen > _s.OccludeAfterSeconds)
                {
                    t.State = TrackState.Occluded;
                    Raise(t, TrackChange.Occluded, now);
                }

                if ((t.State == TrackState.Tracked || t.State == TrackState.Occluded) && unseen > _s.LostAfterSeconds)
                    t.State = TrackState.Lost;
                else if (t.State == TrackState.Candidate && unseen > _s.LostAfterSeconds)
                    t.State = TrackState.Lost;
            }

            RemoveFinished(now);
        }

        // ---- Matching ----

        Rect Predict(TrackedObject2D track, double timestamp) => Predict(track, timestamp, out _, out _);

        Rect Predict(TrackedObject2D track, double timestamp, out bool cameraCompensated, out Rect cameraBox)
        {
            cameraBox = default;
            cameraCompensated = Predictor != null && Predictor.TryPredict(track, timestamp, out cameraBox);
            var seconds = (float)(timestamp - track.LastUpdate);
            if (cameraCompensated)
            {
                _residualVelocities.TryGetValue(track.TrackId, out var residual);
                return Extrapolate(cameraBox, residual, seconds);
            }

            return Extrapolate(track.MeasuredBox, track.Velocity, seconds);
        }

        static Rect Extrapolate(Rect box, Vector2 velocity, float seconds)
        {
            if (seconds <= 0f) return box;
            box.x = Mathf.Clamp(box.x + velocity.x * seconds, -box.width * 0.5f, 1f - box.width * 0.5f);
            box.y = Mathf.Clamp(box.y + velocity.y * seconds, -box.height * 0.5f, 1f - box.height * 0.5f);
            return box;
        }

        float Score(Rect predicted, Rect detected)
        {
            var iou = Iou(predicted, detected);
            if (iou >= _s.MinIou) return iou;

            var diag = Mathf.Max(Diagonal(predicted), Diagonal(detected));
            if (diag <= 0f) return 0f;
            var dist = (predicted.center - detected.center).magnitude / diag;
            if (dist >= _s.CenterGateDiagonals) return 0f;

            // Always below the overlap threshold, so a real overlap match wins over a distance-only match.
            return 0.001f + _s.MinIou * 0.5f * (1f - dist / _s.CenterGateDiagonals);
        }

        public static float Iou(Rect a, Rect b)
        {
            var x1 = Mathf.Max(a.xMin, b.xMin);
            var y1 = Mathf.Max(a.yMin, b.yMin);
            var x2 = Mathf.Min(a.xMax, b.xMax);
            var y2 = Mathf.Min(a.yMax, b.yMax);
            var w = x2 - x1;
            var h = y2 - y1;
            if (w <= 0f || h <= 0f) return 0f;
            var inter = w * h;
            var union = a.width * a.height + b.width * b.height - inter;
            return union <= 0f ? 0f : inter / union;
        }

        static float Diagonal(Rect r) => Mathf.Sqrt(r.width * r.width + r.height * r.height);

        bool IsDuplicate(in ObjectObservation2D det)
        {
            for (var t = 0; t < _tracks.Count; t++)
            {
                var track = _tracks[t];
                if (track.ClassId == det.ClassId && Iou(track.MeasuredBox, det.Box) > _s.DuplicateIou) return true;
            }

            return false;
        }

        void ApplyMatch(TrackedObject2D t, in ObjectObservation2D det, double timestamp)
        {
            var dt = (float)Math.Max(0.001, timestamp - t.LastUpdate);
            var predicted = Predict(t, timestamp, out var cameraCompensated, out var cameraBox);
            var a = _s.BoxSmoothing;

            var smoothed = new Rect(
                Mathf.Lerp(predicted.x, det.Box.x, a),
                Mathf.Lerp(predicted.y, det.Box.y, a),
                Mathf.Lerp(predicted.width, det.Box.width, a),
                Mathf.Lerp(predicted.height, det.Box.height, a));

            var measuredVelocity = (smoothed.center - t.MeasuredBox.center) / dt;
            measuredVelocity = Vector2.ClampMagnitude(measuredVelocity, _s.MaxSpeedPerSecond);
            t.Velocity = Vector2.Lerp(t.Velocity, measuredVelocity, _s.VelocitySmoothing);

            if (cameraCompensated)
            {
                // A pan is already present in cameraBox. Learn only the remaining displacement so we do not
                // add camera motion twice, while a moving object can coast through missed detections.
                var residual = Vector2.ClampMagnitude((smoothed.center - cameraBox.center) / dt, _s.MaxSpeedPerSecond);
                _residualVelocities.TryGetValue(t.TrackId, out var previous);
                _residualVelocities[t.TrackId] = Vector2.Lerp(previous, residual, _s.VelocitySmoothing);
            }
            else
            {
                _residualVelocities.Remove(t.TrackId);
            }

            t.MeasuredBox = smoothed;
            t.Box = smoothed;
            t.Confidence = Mathf.Lerp(t.Confidence, det.Confidence, _s.ConfidenceSmoothing);
            t.Hits++;
            t.Age++;
            t.MissedUpdates = 0;
            t.LastSeen = timestamp;
            t.LastUpdate = timestamp;
            t.LastAdvance = timestamp;
            if (!string.IsNullOrEmpty(det.Label)) t.Label = det.Label;

            switch (t.State)
            {
                case TrackState.Candidate:
                    if (t.Hits >= _s.ConfirmHits && t.Confidence >= _s.ConfidenceHigh)
                    {
                        t.State = TrackState.Tracked;
                        t.EverConfirmed = true;
                        TracksConfirmed++;
                        Raise(t, TrackChange.Confirmed, timestamp);
                    }

                    break;
                case TrackState.Occluded:
                    t.State = TrackState.Tracked;
                    Raise(t, TrackChange.Reacquired, timestamp);
                    break;
                case TrackState.Tracked:
                    Raise(t, TrackChange.Updated, timestamp);
                    break;
            }
        }

        void ApplyMiss(TrackedObject2D t, double timestamp)
        {
            t.MissedUpdates++;
            t.Age++;
            t.Velocity *= _s.VelocityDecayPerMiss;
            if (_residualVelocities.TryGetValue(t.TrackId, out var residual))
                _residualVelocities[t.TrackId] = residual * _s.VelocityDecayPerMiss;
            t.Confidence *= 0.92f;

            var unseen = timestamp - t.LastSeen;
            if (t.State == TrackState.Candidate && t.MissedUpdates >= _s.CandidateDropAfterMisses)
            {
                t.State = TrackState.Lost;
                return;
            }

            if (t.State == TrackState.Tracked && unseen > _s.OccludeAfterSeconds)
            {
                t.State = TrackState.Occluded;
                Raise(t, TrackChange.Occluded, timestamp);
            }

            if ((t.State == TrackState.Tracked || t.State == TrackState.Occluded) && unseen > _s.LostAfterSeconds)
                t.State = TrackState.Lost;
        }

        void Spawn(in ObjectObservation2D det, double timestamp)
        {
            var t = _pool.Count > 0 ? _pool.Pop() : new TrackedObject2D();
            t.TrackId = _nextId++;
            t.ClassId = det.ClassId;
            t.Label = det.Label;
            t.State = TrackState.Candidate;
            t.Box = t.MeasuredBox = det.Box;
            t.Velocity = Vector2.zero;
            t.Confidence = det.Confidence;
            t.Hits = 1;
            t.Age = 1;
            t.EverConfirmed = false;
            t.MissedUpdates = 0;
            t.FirstSeen = t.LastSeen = t.LastUpdate = t.LastAdvance = timestamp;
            _tracks.Add(t);
            TracksCreated++;
        }

        void RemoveFinished(double timestamp)
        {
            _removeScratch.Clear();
            for (var i = 0; i < _tracks.Count; i++)
                if (_tracks[i].State == TrackState.Lost) _removeScratch.Add(i);

            for (var k = _removeScratch.Count - 1; k >= 0; k--)
            {
                var index = _removeScratch[k];
                var t = _tracks[index];
                _tracks.RemoveAt(index);
                if (t.EverConfirmed)
                {
                    TracksLost++;
                    Raise(t, TrackChange.Lost, timestamp);
                }

                Release(t);
            }
        }

        void Release(TrackedObject2D t)
        {
            _residualVelocities.Remove(t.TrackId);
            t.Label = null;
            _pool.Push(t);
        }

        void Raise(TrackedObject2D t, TrackChange change, double timestamp) => Changed?.Invoke(new TrackEvent(t, change, timestamp));

        void EnsureCapacity(int tracks, int detections)
        {
            if (_trackMatched.Length < tracks) _trackMatched = new bool[Math.Max(tracks, _trackMatched.Length * 2)];
            if (_detMatched.Length < detections) _detMatched = new bool[Math.Max(detections, _detMatched.Length * 2)];
        }

        // Small lists, so insertion sort is fastest and allocation free.
        void SortPairsDescending()
        {
            for (var i = 1; i < _pairs.Count; i++)
            {
                var key = _pairs[i];
                var j = i - 1;
                while (j >= 0 && _pairs[j].Score < key.Score)
                {
                    _pairs[j + 1] = _pairs[j];
                    j--;
                }

                _pairs[j + 1] = key;
            }
        }
    }
}
