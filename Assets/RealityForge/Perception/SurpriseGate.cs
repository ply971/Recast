using System;
using System.Collections.Generic;
using RealityForge.Core;
using UnityEngine;

namespace RealityForge.Perception
{
    /// <summary>Decides whether the detector should run now. The pipeline still enforces its maximum rate.</summary>
    public interface IDetectionGate
    {
        bool ShouldRun(double now);

        /// <summary>Called after each submission, so the gate can reset what a detection resolves.</summary>
        void OnSubmitted(double now);

        /// <summary>Called when a result arrives, with the measured inference time.</summary>
        void OnCollected(double now, double inferenceMs);
    }

    [Serializable]
    public sealed class SurpriseSettings
    {
        /// <summary>Run when the expected map error per millisecond of detector time exceeds this.</summary>
        public float Threshold = 0.02f;

        /// <summary>Always run at least this often, so new objects are found even when nothing seems to change.</summary>
        public float MaxIntervalSeconds = 2f;

        /// <summary>Uncertainty added per second, per object, before class and motion factors.</summary>
        public float StalenessPerSecond = 0.5f;

        /// <summary>Uncertainty added per degree the camera turned since the last detection.</summary>
        public float PerDegree = 0.15f;

        /// <summary>Uncertainty added per centimetre the camera moved since the last detection.</summary>
        public float PerCentimetre = 0.1f;

        /// <summary>A tracked object faster than this in 3D (metres per second) counts as moving.</summary>
        public float MovingSpeed = 0.05f;

        public float MovingFactor = 16f;

        /// <summary>Detector cost assumed before any result has been timed.</summary>
        public float InitialCostMs = 150f;

        /// <summary>Weight of an unconfirmed candidate: confirming new objects quickly matters most.</summary>
        public float CandidateFactor = 10f;

        /// <summary>Weight of an occluded object, which is worth finding again.</summary>
        public float OccludedFactor = 4f;
    }

    /// <summary>
    /// The surprise gate of the proposed method (PERCEPTION_METHOD.md, section 4.5, first version). It keeps a cheap
    /// estimate of how wrong the object map may have become since the last detection and runs the detector only when
    /// the expected error reduction per millisecond of compute is worth it. A still phone over a still desk costs
    /// almost nothing; turning the phone or moving an object raises the score within a frame. Pure C#.
    /// Not yet included: the photometric surprise term and crop inference. They come later.
    /// </summary>
    public sealed class SurpriseGate : IDetectionGate
    {
        struct Seen
        {
            public Vector3 Position;
            public double Time;
            public float Speed;
        }

        readonly SurpriseSettings _s;
        readonly IObjectTracker _tracker;
        readonly ObservationStore _store;
        readonly PoseHistory _poses;
        readonly Func<string, float> _classPrior;
        readonly TrackerSettings _tracking;
        readonly Dictionary<int, Seen> _seen = new Dictionary<int, Seen>(32);
        readonly List<int> _stale = new List<int>(8);

        double _lastSubmit = double.NegativeInfinity;
        Vector3 _poseAtSubmit;
        Quaternion _rotationAtSubmit = Quaternion.identity;
        bool _havePoseAtSubmit;
        float _costMs;

        /// <param name="tracking">The real tracker's settings enable observation deadlines. Null is for score-only experiments.</param>
        public SurpriseGate(IObjectTracker tracker, ObservationStore store, PoseHistory poses, SurpriseSettings settings = null, Func<string, float> classPrior = null,
            TrackerSettings tracking = null)
        {
            _tracker = tracker;
            _store = store;
            _poses = poses;
            _s = settings ?? new SurpriseSettings();
            _classPrior = classPrior ?? DefaultPrior;
            _tracking = tracking;
            _costMs = _s.InitialCostMs;
        }

        public SurpriseSettings Settings => _s;

        /// <summary>The score from the last decision, for diagnostics and logging.</summary>
        public float LastScore { get; private set; }

        public float CostMs => _costMs;
        public long Runs { get; private set; }
        public long Skips { get; private set; }

        /// <summary>How easily people move each kind of object. Small things on a desk move far more than furniture.</summary>
        public static float DefaultPrior(string label)
        {
            switch (label)
            {
                case "cup":
                case "bottle":
                case "cell phone":
                case "remote":
                case "mouse":
                case "scissors":
                    return 2f;
                case "book":
                case "bowl":
                case "vase":
                case "clock":
                case "teddy bear":
                case "backpack":
                    return 1.2f;
                case "laptop":
                case "keyboard":
                    return 0.8f;
                case "chair":
                    return 0.5f;
                default:
                    return 1f;
            }
        }

        /// <summary>True when the last run was forced by a track deadline. Such a run should look at the whole frame.</summary>
        public bool LastForced { get; private set; }

        public bool ShouldRun(double now)
        {
            LastForced = false;
            if (_tracking != null)
            {
                // A skipped detector frame is not evidence of occlusion. Refresh before the real tracker ages
                // the observation out, reserving the measured inference time and a render-frame margin.
                // The pipeline still owns the rate ceiling and never overlaps submissions.
                var horizon = Mathf.Min(_tracking.OccludeAfterSeconds, _tracking.LostAfterSeconds);
                var lead = Mathf.Max(0f, _costMs) * 0.001 + 0.05;
                var tracks = _tracker.Tracks;
                for (var i = 0; i < tracks.Count; i++)
                {
                    var t = tracks[i];
                    var excused = Math.Min(t.Excused, _tracking.MaxExcusedSeconds);
                    if (t.State == TrackState.Lost || now < t.LastSeen + excused + horizon - lead) continue;
                    LastScore = float.PositiveInfinity;
                    LastForced = true;
                    return true;
                }
            }

            var sinceLast = now - _lastSubmit;
            if (sinceLast >= _s.MaxIntervalSeconds)
            {
                LastScore = float.PositiveInfinity;
                return true;
            }

            LastScore = Score(now, (float)sinceLast);
            var run = LastScore / Mathf.Max(1f, _costMs) >= _s.Threshold;
            if (!run) Skips++;
            return run;
        }

        public void OnSubmitted(double now)
        {
            _lastSubmit = now;
            Runs++;
            _havePoseAtSubmit = _poses != null && _poses.TryGet(now, out _poseAtSubmit, out _rotationAtSubmit);
        }

        public void OnCollected(double now, double inferenceMs)
        {
            if (inferenceMs > 0) _costMs = Mathf.Lerp(_costMs, (float)inferenceMs, 0.2f);
        }

        float Score(double now, float sinceLast)
        {
            UpdateSpeeds(now);

            // Camera motion since the last detection: new views may hold new objects, and every object's image
            // position becomes less certain.
            var view = 0f;
            if (_havePoseAtSubmit && _poses != null && _poses.TryGet(now, out var position, out var rotation))
            {
                view = Quaternion.Angle(_rotationAtSubmit, rotation) * _s.PerDegree
                       + Vector3.Distance(_poseAtSubmit, position) * 100f * _s.PerCentimetre;
            }

            var score = view;
            var tracks = _tracker.Tracks;
            for (var i = 0; i < tracks.Count; i++)
            {
                var t = tracks[i];
                if (t.State == TrackState.Lost) continue;
                var prior = _classPrior(t.Label);
                var moving = _seen.TryGetValue(t.TrackId, out var seen) && seen.Speed > _s.MovingSpeed ? _s.MovingFactor : 1f;

                // Candidates need confirming and occluded objects need finding again: both are worth a detection.
                var stateFactor = t.State == TrackState.Candidate ? _s.CandidateFactor : t.State == TrackState.Occluded ? _s.OccludedFactor : 1f;
                score += _s.StalenessPerSecond * sinceLast * prior * moving * stateFactor + view * 0.25f;
            }

            return score;
        }

        void UpdateSpeeds(double now)
        {
            if (_store == null) return;
            var tracks = _tracker.Tracks;
            for (var i = 0; i < tracks.Count; i++)
            {
                var id = tracks[i].TrackId;
                if (!_store.TryGet(id, out var obs)) continue;
                if (_seen.TryGetValue(id, out var seen))
                {
                    var dt = obs.Timestamp - seen.Time;
                    if (dt <= 1e-4) continue;
                    var speed = Vector3.Distance(obs.Position, seen.Position) / (float)dt;
                    seen.Speed = Mathf.Lerp(seen.Speed, speed, 0.5f);
                    seen.Position = obs.Position;
                    seen.Time = obs.Timestamp;
                    _seen[id] = seen;
                }
                else
                {
                    _seen[id] = new Seen { Position = obs.Position, Time = obs.Timestamp };
                }
            }

            // Forget tracks that no longer exist, so the table cannot grow.
            if (_seen.Count <= tracks.Count) return;
            _stale.Clear();
            foreach (var pair in _seen)
            {
                var alive = false;
                for (var i = 0; i < tracks.Count; i++)
                    if (tracks[i].TrackId == pair.Key) alive = true;
                if (!alive) _stale.Add(pair.Key);
            }

            for (var i = 0; i < _stale.Count; i++) _seen.Remove(_stale[i]);
        }
    }
}
