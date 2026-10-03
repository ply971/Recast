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

        public int CandidateDropAfterMisses = 3;

        /// <summary>An object smaller than this, in model input pixels, cannot be expected in a pass: no miss is counted.</summary>
        public float MinDetectablePixels = 14f;

        /// <summary>Excused time stops counting after this, so an object that is never looked at still expires.</summary>
        public float MaxExcusedSeconds = 3f;
        public int MaxTracks = 64;

        /// <summary>A detection overlapping an existing same-class track by more than this is treated as a duplicate.</summary>
        public float DuplicateIou = 0.5f;

        /// <summary>
        /// Only detections at least this confident start new candidates. Weaker ones may still keep an existing,
        /// confirmed track alive (two-stage association, as in ByteTrack), but never create one.
        /// </summary>
        public float SpawnConfidence = 0.45f;

        /// <summary>Allow a detection of another class to continue a track when the boxes overlap this much.</summary>
        public float CrossClassMinIou = 0.6f;

        /// <summary>Score multiplier for a cross-class match, so a same-class match always wins a tie.</summary>
        public float CrossClassPenalty = 0.8f;

        /// <summary>A track's class changes only when another class has this many times the votes of the current one.</summary>
        public float ClassSwitchRatio = 1.5f;

        public float MaxSpeedPerSecond = 3f;
        public float VelocityDecayPerMiss = 0.85f;

        /// <summary>Legacy or WorldSpace existence (S3-T09). Set from the app setting each frame.</summary>
        public TrackingModel Model = TrackingModel.Legacy;

        /// <summary>WorldSpace: chance the detector finds a visible object it covered, in one reference pass.</summary>
        public float DetectionProbability = 0.6f;

        /// <summary>WorldSpace: chance of a false detection at one place in one pass. Match evidence is P_D x score / this.</summary>
        public float FalseAlarmRate = 0.05f;

        /// <summary>WorldSpace: the pass length DetectionProbability refers to, the A73's 7 Hz.</summary>
        public float ReferencePassSeconds = 1f / 7f;

        /// <summary>
        /// WorldSpace: without depth, nothing shows whether an unknown occluder such as a hand stands in front, so the
        /// object is only this likely to be really visible. With P_D 0.6 this gives about -4.1 log-odds per second
        /// looked at: a certain object reaches the 0.3 proxy threshold after about 1.73 s. That outlasts a 1.5 s
        /// occlusion plus one pass interval, and removes a taken object in about 1.8 s (SimLab S3 and S5, measured
        /// after S3-T09 counted evidence by time looked at). Without depth the two cannot be told apart, so this
        /// window is narrow.
        /// </summary>
        public float UnverifiedVisibility = 0.72f;

        /// <summary>WorldSpace: a candidate confirms only once this sure that it exists.</summary>
        public float ConfirmExistence = 0.9f;

        /// <summary>WorldSpace: existence at or below this log-odds is evidence of absence, and the track is Lost.</summary>
        public float LostLogOdds = -2.5f;

        /// <summary>WorldSpace: unseen longer than this, a track is Lost whatever its existence (ARCHITECTURE.md section 8).</summary>
        public float LongUnseenSeconds = 60f;

        /// <summary>WorldSpace: the longest stretch one pass may count as looked at, so a stall is not a long look.</summary>
        public float MaxEvidenceSeconds = 0.5f;

        /// <summary>
        /// WorldSpace association (S3-T10): a track may take a detection only within this horizontal distance on the
        /// desk, plus GateMetersPerSecond for every second since the track was last seen, up to GateMaxMeters.
        /// </summary>
        public float GateMeters = 0.12f;

        public float GateMetersPerSecond = 0.3f;
        public float GateMaxMeters = 0.45f;

        /// <summary>
        /// WorldSpace: within this distance (plus NearMetersPerSecond per second unseen, up to NearMaxMeters) a detection
        /// of the track's class matches even when the predicted boxes no longer overlap, a detection of another class
        /// may continue the track, and a new detection is a duplicate rather than a new object.
        /// </summary>
        public float NearMeters = 0.06f;

        public float NearMetersPerSecond = 0.15f;
        public float NearMaxMeters = 0.2f;

        /// <summary>WorldSpace: score of a match supported only by 3D. Below any real overlap, so overlap wins a tie.</summary>
        public float NearScore = 0.15f;

        /// <summary>WorldSpace: least overlap for a detection of another class to continue a track that 3D supports.</summary>
        public float CrossClassWorldMinIou = 0.3f;

        /// <summary>
        /// WorldSpace: detections between this and ConfidenceLow can only keep an existing track alive, and only when 3D
        /// places them at that track (within the near radius). A cup turned in front of a bottle was seen only as a
        /// faint merged box (SimLab S2).
        /// </summary>
        public float FaintConfidence = 0.1f;
    }

    /// <summary>
    /// IoU tracker with camera-aware prediction and optimal one-to-one association in two stages. Keeps IDs stable
    /// across the low detector rate, smooths boxes, and lets an object hide briefly without a new ID.
    /// Track objects and working lists are pooled, so steady-state updates allocate nothing.
    /// </summary>
    public sealed class ObjectTracker : IObjectTracker
    {
        readonly TrackerSettings _s;
        readonly List<TrackedObject2D> _tracks = new List<TrackedObject2D>(32);
        readonly Stack<TrackedObject2D> _pool = new Stack<TrackedObject2D>(32);
        readonly List<int> _removeScratch = new List<int>(16);

        // Object motion left after camera compensation. Keep the public image-space velocity unchanged.
        readonly Dictionary<int, Vector2> _residualVelocities = new Dictionary<int, Vector2>(32);

        // WorldSpace: when each track was last looked at (seen, or missed by a pass that covered it). Absence evidence
        // counts the time since then, so tile passes that skip the object do not slow its removal.
        readonly Dictionary<int, double> _lastLooked = new Dictionary<int, double>(32);

        /// <summary>Confidence-weighted class votes per track. A detector often flips between similar classes.</summary>
        sealed class ClassVotes
        {
            public readonly int[] Ids = new int[4];
            public readonly float[] Weights = new float[4];
            public readonly string[] Labels = new string[4];
            public int Count;

            public void Clear() => Count = 0;
        }

        readonly HungarianSolver _solver = new HungarianSolver();
        readonly List<int> _rows = new List<int>(64);
        readonly List<int> _cols = new List<int>(64);

        readonly Dictionary<int, ClassVotes> _votes = new Dictionary<int, ClassVotes>(32);
        readonly Stack<ClassVotes> _votePool = new Stack<ClassVotes>(32);

        public long CrossClassMatches { get; private set; }
        public long LowConfidenceMatches { get; private set; }
        public long CandidatesDropped { get; private set; }
        public long ClassSwitches { get; private set; }
        bool[] _trackMatched = new bool[32];
        bool[] _detMatched = new bool[64];

        // WorldSpace association: each detection's place on the desk for the current Update.
        Vector3[] _detPosition = new Vector3[64];
        bool[] _detPlaced = new bool[64];
        int _nextId = 1;

        public event Action<TrackEvent> Changed;

        public ObjectTracker(TrackerSettings settings = null)
        {
            _s = settings ?? new TrackerSettings();
        }

        public IReadOnlyList<TrackedObject2D> Tracks => _tracks;

        Rect _passRegion = new Rect(0f, 0f, 1f, 1f);
        float _passPixelsX = float.MaxValue;
        float _passPixelsY = float.MaxValue;
        double _lastPassTime = double.NaN;

        /// <summary>
        /// Describes the next Update: which part of the picture it covered, and how many model pixels one full image
        /// width and height became. Applies to one Update, then resets to the whole picture.
        /// </summary>
        public void SetPassCoverage(Rect region, float pixelsPerImageWidth, float pixelsPerImageHeight)
        {
            _passRegion = region.width > 0f && region.height > 0f ? region : new Rect(0f, 0f, 1f, 1f);
            _passPixelsX = pixelsPerImageWidth;
            _passPixelsY = pixelsPerImageHeight;
        }

        /// <summary>Could the pass have seen this track? Objects that left the picture always count as missed.</summary>
        bool Covered(TrackedObject2D t)
        {
            var b = t.Box;
            var inImage = b.xMax > 0f && b.xMin < 1f && b.yMax > 0f && b.yMin < 1f;
            if (!inImage || t.Excused >= _s.MaxExcusedSeconds) return true;

            const float Tolerance = 0.005f;
            var inside = b.xMin >= _passRegion.xMin - Tolerance && b.xMax <= _passRegion.xMax + Tolerance
                         && b.yMin >= _passRegion.yMin - Tolerance && b.yMax <= _passRegion.yMax + Tolerance;
            if (!inside) return false;
            return Mathf.Min(b.width * _passPixelsX, b.height * _passPixelsY) >= _s.MinDetectablePixels;
        }

        public long ExcusedMisses { get; private set; }

        /// <summary>WorldSpace: tracks lost on evidence of absence, and on the long unseen timeout.</summary>
        public long LostByEvidence { get; private set; }
        public long LostByTimeout { get; private set; }

        /// <summary>Optional ego-motion aware prediction. Null keeps the plain 2D constant-velocity model.</summary>
        public ITrackPredictor Predictor { get; set; }

        /// <summary>WorldSpace: places detections on the desk for world-space association (S3-T10). Optional.</summary>
        public IDetectionLocator Locator { get; set; }

        /// <summary>WorldSpace: pairs ruled out by distance on the desk, and matches only 3D supported.</summary>
        public long GatedPairs { get; private set; }
        public long WorldMatches { get; private set; }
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
            CrossClassMatches = LowConfidenceMatches = CandidatesDropped = ClassSwitches = 0;
        }

        // ---- Detector update ----

        public void Update(IReadOnlyList<ObjectObservation2D> detections, double timestamp)
        {
            var detCount = detections?.Count ?? 0;
            EnsureCapacity(_tracks.Count, detCount);

            Array.Clear(_trackMatched, 0, _tracks.Count);
            Array.Clear(_detMatched, 0, detCount);
            Array.Clear(_detPlaced, 0, detCount);
            if (_s.Model == TrackingModel.WorldSpace && Locator != null)
                for (var d = 0; d < detCount; d++)
                    _detPlaced[d] = Locator.TryLocate(detections[d], timestamp, out _detPosition[d]);

            // 1. Strong detections against every track. 2. Weak detections against tracks still unmatched: they keep a
            // known object or candidate alive but can never start a new one (ByteTrack).
            Associate(detections, detCount, timestamp, strong: true);
            Associate(detections, detCount, timestamp, strong: false);

            // 3. Unmatched tracks coast and may go Occluded or Lost, but only if this pass could have seen them.
            var passSeconds = double.IsNaN(_lastPassTime) ? 0.0 : Math.Max(0.0, timestamp - _lastPassTime);
            _lastPassTime = timestamp;
            for (var t = 0; t < _tracks.Count; t++)
            {
                if (_trackMatched[t]) continue;
                var track = _tracks[t];
                if (_s.Model == TrackingModel.WorldSpace)
                {
                    ApplyWorldSpaceMiss(track, timestamp, passSeconds);
                }
                else if (Covered(track))
                {
                    ApplyMiss(track, timestamp);
                }
                else
                {
                    track.Excused += passSeconds;
                    ExcusedMisses++;
                }
            }

            _passRegion = new Rect(0f, 0f, 1f, 1f);
            _passPixelsX = float.MaxValue;
            _passPixelsY = float.MaxValue;

            // 4. Unmatched strong detections start candidates, unless they duplicate a track that was just matched.
            for (var d = 0; d < detCount; d++)
            {
                if (_detMatched[d]) continue;
                var det = detections[d];
                if (det.Confidence < _s.SpawnConfidence) continue;
                if (IsDuplicate(det)) continue;
                if (_s.Model == TrackingModel.WorldSpace && _detPlaced[d] && IsWorldDuplicate(det, _detPosition[d])) continue;

                // WorldSpace: an object cut off at the picture edge cannot be placed, so it could not be checked against
                // existing tracks. Wait until it is fully in view (SimLab S4: duplicates spawned while turning back).
                if (_s.Model == TrackingModel.WorldSpace && Locator != null && DepthFusion.IsCutOff(det.Box)) continue;
                if (_tracks.Count >= _s.MaxTracks) break;
                Spawn(det, timestamp);
            }

            if (_s.Model == TrackingModel.WorldSpace) MergeWorldDuplicates();
            RemoveFinished(timestamp);
        }

        /// <summary>WorldSpace: younger tracks ended because an older one of the class stood at the same place.</summary>
        public long MergedDuplicates { get; private set; }

        /// <summary>
        /// WorldSpace: two confirmed tracks of one class at the same place on the desk are one object. Two candidates
        /// that started before either had a 3D position can both confirm (SimLab S4, during the scan); once both are
        /// placed, the one with fewer hits ends and the object keeps the established ID.
        /// </summary>
        void MergeWorldDuplicates()
        {
            if (!(Predictor is ITrackLocation locate)) return;
            for (var i = 0; i < _tracks.Count; i++)
            {
                var a = _tracks[i];
                if ((a.State != TrackState.Tracked && a.State != TrackState.Occluded) || !locate.TryGetPosition(a, out var pa)) continue;
                for (var j = i + 1; j < _tracks.Count; j++)
                {
                    var b = _tracks[j];
                    if (b.ClassId != a.ClassId || (b.State != TrackState.Tracked && b.State != TrackState.Occluded)) continue;
                    if (!locate.TryGetPosition(b, out var pb) || Horizontal(pa, pb) > _s.NearMeters) continue;
                    var younger = a.Hits < b.Hits ? a : b;
                    younger.State = TrackState.Lost;
                    MergedDuplicates++;
                    if (ReferenceEquals(younger, a)) break;
                }
            }
        }

        void Associate(IReadOnlyList<ObjectObservation2D> detections, int detCount, double timestamp, bool strong)
        {
            // Rows: tracks that may take part in this stage. Columns: detections of this stage.
            _rows.Clear();
            _cols.Clear();
            for (var t = 0; t < _tracks.Count; t++)
            {
                if (_trackMatched[t]) continue;
                var state = _tracks[t].State;
                // Weak detections may feed any live track. They can never start one, and a candidate still needs a
                // high smoothed confidence to confirm, so a weak-only false positive cannot become an object.
                if (!strong && state == TrackState.Lost) continue;

                // WorldSpace: an object the camera cannot see cannot have produced a detection. Without this, a
                // detection in the room behind the player latched onto a desk object's track during a look-away.
                if (_s.Model == TrackingModel.WorldSpace && state != TrackState.Candidate
                    && Predictor is ITrackVisibility view && view.TryGetVisibleFraction(_tracks[t], timestamp, out var seen) && seen <= 0f) continue;
                _rows.Add(t);
            }

            // WorldSpace also lets faint detections (down to FaintConfidence) keep an existing track alive, but only where
            // 3D puts them at that track's place (ByteTrack's low-score stage, world-space gated).
            var floor = _s.Model == TrackingModel.WorldSpace && Locator != null ? Mathf.Min(_s.FaintConfidence, _s.ConfidenceLow) : _s.ConfidenceLow;
            for (var d = 0; d < detCount; d++)
            {
                if (_detMatched[d]) continue;
                if (detections[d].Confidence < floor) continue;
                if (detections[d].Confidence >= _s.SpawnConfidence == strong) _cols.Add(d);
            }

            if (_rows.Count == 0 || _cols.Count == 0) return;

            // Optimal one-to-one assignment on cost = 1 - score. A pair that is not allowed costs more than leaving both
            // unmatched (the padding cost 1), so the solver never forces it. Crowded scenes of similar objects are
            // where greedy matching swaps IDs; the optimal assignment avoids that.
            var n = Math.Max(_rows.Count, _cols.Count);
            _solver.Reset(n, 1f);
            var worldSpace = _s.Model == TrackingModel.WorldSpace;
            for (var r = 0; r < _rows.Count; r++)
            {
                var track = _tracks[_rows[r]];
                var predicted = Predict(track, timestamp);
                var located = worldSpace && Predictor is ITrackLocation locate && locate.TryGetPosition(track, out _trackPosition);
                var unseen = (float)Math.Max(0.0, timestamp - track.LastSeen);
                var gate = Mathf.Min(_s.GateMeters + _s.GateMetersPerSecond * unseen, _s.GateMaxMeters);
                var near = Mathf.Min(_s.NearMeters + _s.NearMetersPerSecond * unseen, _s.NearMaxMeters);
                for (var c = 0; c < _cols.Count; c++)
                {
                    var d = _cols[c];
                    var det = detections[d];
                    var iou = Iou(predicted, det.Box);
                    var faint = det.Confidence < _s.ConfidenceLow;
                    float score;
                    if (faint) score = 0f;
                    else if (det.ClassId == track.ClassId) score = Score(predicted, det.Box);
                    else score = iou >= _s.CrossClassMinIou ? iou * _s.CrossClassPenalty : 0f;

                    if (located && _detPlaced[d])
                    {
                        // World-space association: boxes can overlap for objects far apart in depth (a cup in front
                        // of a bottle), and stop overlapping for the same object after a drift. Distance on the desk
                        // decides which pairs are possible at all.
                        var distance = Horizontal(_trackPosition, _detPosition[d]);
                        if (distance > gate)
                        {
                            if (score > 0f) GatedPairs++;
                            score = 0f;
                        }
                        else if (distance <= near)
                        {
                            if (det.ClassId == track.ClassId)
                                score = Mathf.Max(score, 0.001f + _s.NearScore * (1f - distance / Mathf.Max(near, 1e-4f)));
                            else if (iou >= _s.CrossClassWorldMinIou)
                                score = Mathf.Max(score, iou * _s.CrossClassPenalty);
                        }
                    }

                    _solver.Set(r, c, score > 0f ? 1f - Mathf.Min(score, 0.999f) : 2f);
                }
            }

            _solver.Solve();
            for (var r = 0; r < _rows.Count; r++)
            {
                var c = _solver.ColumnOf(r);
                if (c < 0 || c >= _cols.Count || _solver.Get(r, c) >= 1f) continue;
                var t = _rows[r];
                var d = _cols[c];
                _trackMatched[t] = true;
                _detMatched[d] = true;
                var det = detections[d];
                var track = _tracks[t];
                if (_s.Model == TrackingModel.WorldSpace && _detPlaced[d]) WorldMatches++;
                if (!strong) LowConfidenceMatches++;
                if (det.ClassId != track.ClassId) CrossClassMatches++;
                if (IsSupportOnly(track, det, timestamp)) ApplySupport(track, det, timestamp);
                else ApplyMatch(track, det, timestamp);
            }
        }

        void Vote(TrackedObject2D t, in ObjectObservation2D det)
        {
            if (!_votes.TryGetValue(t.TrackId, out var v))
            {
                v = _votePool.Count > 0 ? _votePool.Pop() : new ClassVotes();
                v.Clear();
                _votes[t.TrackId] = v;
            }

            var slot = -1;
            for (var i = 0; i < v.Count; i++)
                if (v.Ids[i] == det.ClassId) slot = i;
            if (slot < 0)
            {
                if (v.Count < v.Ids.Length)
                {
                    slot = v.Count++;
                }
                else
                {
                    // Replace the weakest other class.
                    slot = 0;
                    for (var i = 1; i < v.Count; i++)
                        if (v.Weights[i] < v.Weights[slot]) slot = i;
                }

                v.Ids[slot] = det.ClassId;
                v.Weights[slot] = 0f;
            }

            v.Weights[slot] += Mathf.Max(0.05f, det.Confidence);
            v.Labels[slot] = det.Label;

            var current = -1;
            var best = 0;
            for (var i = 0; i < v.Count; i++)
            {
                if (v.Ids[i] == t.ClassId) current = i;
                if (v.Weights[i] > v.Weights[best]) best = i;
            }

            if (current < 0 || (v.Ids[best] != t.ClassId && v.Weights[best] >= v.Weights[current] * _s.ClassSwitchRatio))
            {
                if (current >= 0) ClassSwitches++;
                t.ClassId = v.Ids[best];
                if (!string.IsNullOrEmpty(v.Labels[best])) t.Label = v.Labels[best];
            }
        }

        // ---- Per-frame coasting ----

        public void Advance(double now)
        {
            for (var i = 0; i < _tracks.Count; i++)
            {
                var t = _tracks[i];
                t.LastAdvance = now;
                t.Box = Predict(t, now);

                var unseen = now - t.LastSeen - Math.Min(t.Excused, _s.MaxExcusedSeconds);
                if (t.State == TrackState.Tracked && unseen > _s.OccludeAfterSeconds)
                {
                    t.State = TrackState.Occluded;
                    Raise(t, TrackChange.Occluded, now);
                }

                // WorldSpace: time alone never loses a confirmed track before the long timeout. Loss needs evidence,
                // which only detector passes provide (ApplyWorldSpaceMiss).
                if (_s.Model == TrackingModel.WorldSpace && (t.State == TrackState.Tracked || t.State == TrackState.Occluded))
                {
                    if (now - t.LastSeen > _s.LongUnseenSeconds)
                    {
                        t.State = TrackState.Lost;
                        LostByTimeout++;
                    }
                }
                else if ((t.State == TrackState.Tracked || t.State == TrackState.Occluded) && unseen > _s.LostAfterSeconds)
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

        Vector3 _trackPosition;

        static float Horizontal(Vector3 a, Vector3 b)
        {
            var dx = a.x - b.x;
            var dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        /// <summary>
        /// WorldSpace: a new detection of a class at the place of a live track of that class is the same object, even
        /// when a cut tile box overlaps the track's box too little for the 2D check (SimLab S2 duplicate bottle).
        /// </summary>
        bool IsWorldDuplicate(in ObjectObservation2D det, Vector3 position)
        {
            if (!(Predictor is ITrackLocation locate)) return false;
            for (var t = 0; t < _tracks.Count; t++)
            {
                var track = _tracks[t];
                if (track.State == TrackState.Lost || track.ClassId != det.ClassId) continue;
                if (locate.TryGetPosition(track, out var p) && Horizontal(p, position) <= _s.NearMeters + _s.NearMetersPerSecond * 0.5f) return true;
            }

            return false;
        }

        bool IsDuplicate(in ObjectObservation2D det)
        {
            for (var t = 0; t < _tracks.Count; t++)
            {
                var track = _tracks[t];
                // Compare with where the track is now predicted to be. The last measured box stays behind when the
                // phone pans, which let a second track start on an object that already had one.
                if (track.State == TrackState.Lost) continue;
                if (track.ClassId == det.ClassId && Iou(track.Box, det.Box) > _s.DuplicateIou) return true;
            }

            return false;
        }

        void ApplyMatch(TrackedObject2D t, in ObjectObservation2D det, double timestamp)
        {
            var dt = (float)Math.Max(0.001, timestamp - t.LastUpdate);
            var predicted = Predict(t, timestamp, out var cameraCompensated, out var cameraBox);

            // WorldSpace re-anchoring (OC-SORT): after coasting, the prediction has drifted; trust the new box.
            var reanchor = _s.Model == TrackingModel.WorldSpace && t.MissedUpdates > 0;
            var a = reanchor ? 1f : _s.BoxSmoothing;

            var smoothed = new Rect(
                Mathf.Lerp(predicted.x, det.Box.x, a),
                Mathf.Lerp(predicted.y, det.Box.y, a),
                Mathf.Lerp(predicted.width, det.Box.width, a),
                Mathf.Lerp(predicted.height, det.Box.height, a));

            var measuredVelocity = (smoothed.center - t.MeasuredBox.center) / dt;
            measuredVelocity = Vector2.ClampMagnitude(measuredVelocity, _s.MaxSpeedPerSecond);
            t.Velocity = reanchor ? Vector2.zero : Vector2.Lerp(t.Velocity, measuredVelocity, _s.VelocitySmoothing);

            if (reanchor)
            {
                _residualVelocities.Remove(t.TrackId);
            }
            else if (cameraCompensated)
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
            if (_s.Model == TrackingModel.WorldSpace)
            {
                _lastLooked[t.TrackId] = timestamp;
                t.ExistenceLogOdds = ExistenceModel.Match(t.ExistenceLogOdds, _s.DetectionProbability, det.Confidence, _s.FalseAlarmRate);
                t.Confidence = t.Existence;
            }
            else
            {
                t.Confidence = Mathf.Lerp(t.Confidence, det.Confidence, _s.ConfidenceSmoothing);
            }

            t.Hits++;
            t.Age++;
            t.MissedUpdates = 0;
            t.LastSeen = timestamp;
            t.LastUpdate = timestamp;
            t.LastAdvance = timestamp;
            t.Excused = 0;
            Vote(t, det);

            switch (t.State)
            {
                case TrackState.Candidate:
                    var sure = _s.Model == TrackingModel.WorldSpace ? t.Existence >= _s.ConfirmExistence : t.Confidence >= _s.ConfidenceHigh;
                    if (t.Hits >= _s.ConfirmHits && sure)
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

        /// <summary>
        /// WorldSpace: a faint detection, or one of another class that only 3D allowed (less overlap than a real class
        /// flip), shows the object is still there but does not measure it: a cup in front of a bottle comes back as one
        /// tall merged box. Such matches add existence evidence only (S3-T10).
        /// </summary>
        bool IsSupportOnly(TrackedObject2D t, in ObjectObservation2D det, double timestamp)
        {
            if (_s.Model != TrackingModel.WorldSpace || t.State == TrackState.Candidate) return false;
            if (det.Confidence < _s.ConfidenceLow) return true;
            return det.ClassId != t.ClassId && Iou(Predict(t, timestamp), det.Box) < _s.CrossClassMinIou;
        }

        /// <summary>
        /// Evidence that the object still exists, without touching its box, last-seen time or class votes. Geometry
        /// changes only with measurements of the object itself (ARCHITECTURE.md section 7). A merged box once made the
        /// cup's proxy a 33 cm capsule that a ball rolled off (SimLab D04).
        /// </summary>
        void ApplySupport(TrackedObject2D t, in ObjectObservation2D det, double timestamp)
        {
            t.ExistenceLogOdds = ExistenceModel.Match(t.ExistenceLogOdds, _s.DetectionProbability, det.Confidence, _s.FalseAlarmRate);
            t.Confidence = t.Existence;
            t.MissedUpdates = 0;
            t.Excused = 0;
            _lastLooked[t.TrackId] = timestamp;
            SupportMatches++;
        }

        /// <summary>WorldSpace: matches that only supported existence (IsSupportOnly).</summary>
        public long SupportMatches { get; private set; }

        void ApplyMiss(TrackedObject2D t, double timestamp)
        {
            t.MissedUpdates++;
            t.Age++;
            t.Velocity *= _s.VelocityDecayPerMiss;
            if (_residualVelocities.TryGetValue(t.TrackId, out var residual))
                _residualVelocities[t.TrackId] = residual * _s.VelocityDecayPerMiss;
            t.Confidence *= 0.92f;

            var unseen = timestamp - t.LastSeen - Math.Min(t.Excused, _s.MaxExcusedSeconds);
            if (t.State == TrackState.Candidate && t.MissedUpdates >= _s.CandidateDropAfterMisses)
            {
                CandidatesDropped++;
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

        /// <summary>
        /// WorldSpace miss: lowers existence only by what the pass could have seen. A track outside the picture, outside
        /// the pass region, too small for the pass, or hidden behind a nearer track keeps its belief (S3-T09).
        /// </summary>
        void ApplyWorldSpaceMiss(TrackedObject2D t, double timestamp, double passSeconds)
        {
            var box = Predict(t, timestamp);
            var visible = VisibleFraction(t, box, timestamp);
            var covered = visible > 0f && InPass(box) ? 1f : 0f;
            if (covered <= 0f)
            {
                t.Excused += passSeconds;
                ExcusedMisses++;
            }

            // Time out of view never counts. Time in view but skipped by a tile pass counts at the next covering pass.
            if (!_lastLooked.TryGetValue(t.TrackId, out var looked) || visible <= 0f) looked = timestamp;
            var seconds = 0f;
            if (covered > 0f)
            {
                seconds = (float)Math.Min(Math.Max(0.0, timestamp - looked), _s.MaxEvidenceSeconds);
                looked = timestamp;
            }

            _lastLooked[t.TrackId] = looked;
            t.ExistenceLogOdds = ExistenceModel.Miss(t.ExistenceLogOdds, _s.DetectionProbability * _s.UnverifiedVisibility, visible, covered, seconds,
                _s.ReferencePassSeconds);
            t.Confidence = t.Existence;
            if (covered <= 0f) return;

            t.MissedUpdates++;
            t.Age++;
            t.Velocity *= _s.VelocityDecayPerMiss;
            if (_residualVelocities.TryGetValue(t.TrackId, out var residual))
                _residualVelocities[t.TrackId] = residual * _s.VelocityDecayPerMiss;

            if (t.State == TrackState.Candidate && t.MissedUpdates >= _s.CandidateDropAfterMisses)
            {
                CandidatesDropped++;
                t.State = TrackState.Lost;
                return;
            }

            var unseen = timestamp - t.LastSeen - Math.Min(t.Excused, _s.MaxExcusedSeconds);
            if (t.State == TrackState.Tracked && unseen > _s.OccludeAfterSeconds)
            {
                t.State = TrackState.Occluded;
                Raise(t, TrackChange.Occluded, timestamp);
            }

            if ((t.State == TrackState.Tracked || t.State == TrackState.Occluded) && t.ExistenceLogOdds <= _s.LostLogOdds)
            {
                t.State = TrackState.Lost;
                LostByEvidence++;
            }
        }

        /// <summary>
        /// Share of the object the camera could see: inside the view (from its 3D position when the predictor knows it,
        /// else from the predicted box), minus the part behind the most overlapping nearer track. On a desk seen from
        /// above, a box that reaches lower in the picture is nearer.
        /// </summary>
        float VisibleFraction(TrackedObject2D t, Rect box, double timestamp)
        {
            var area = box.width * box.height;
            if (area <= 0f) return 0f;
            float inside;
            if (Predictor is ITrackVisibility view && view.TryGetVisibleFraction(t, timestamp, out var fraction)) inside = fraction;
            else inside = Overlap(box, new Rect(0f, 0f, 1f, 1f)) / area;
            if (inside <= 0f) return 0f;

            var hidden = 0f;
            for (var i = 0; i < _tracks.Count; i++)
            {
                var other = _tracks[i];
                if (ReferenceEquals(other, t) || (other.State != TrackState.Tracked && other.State != TrackState.Occluded)) continue;
                if (other.Box.yMax <= box.yMax) continue;
                hidden = Mathf.Max(hidden, Overlap(box, other.Box) / area);
            }

            return Mathf.Clamp01(inside * (1f - hidden));
        }

        /// <summary>Whether the current pass looked at this box with enough model pixels to find it.</summary>
        bool InPass(Rect b)
        {
            const float Tolerance = 0.005f;
            var inside = b.xMin >= _passRegion.xMin - Tolerance && b.xMax <= _passRegion.xMax + Tolerance
                         && b.yMin >= _passRegion.yMin - Tolerance && b.yMax <= _passRegion.yMax + Tolerance;
            if (!inside) return false;
            return Mathf.Min(b.width * _passPixelsX, b.height * _passPixelsY) >= _s.MinDetectablePixels;
        }

        static float Overlap(Rect a, Rect b)
        {
            var w = Mathf.Min(a.xMax, b.xMax) - Mathf.Max(a.xMin, b.xMin);
            var h = Mathf.Min(a.yMax, b.yMax) - Mathf.Max(a.yMin, b.yMin);
            return w > 0f && h > 0f ? w * h : 0f;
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
            t.ExistenceLogOdds = _s.Model == TrackingModel.WorldSpace
                ? ExistenceModel.Match(0f, _s.DetectionProbability, det.Confidence, _s.FalseAlarmRate)
                : 0f;
            t.Confidence = _s.Model == TrackingModel.WorldSpace ? t.Existence : det.Confidence;
            t.Hits = 1;
            t.Age = 1;
            t.EverConfirmed = false;
            t.MissedUpdates = 0;
            t.FirstSeen = t.LastSeen = t.LastUpdate = t.LastAdvance = timestamp;
            t.Excused = 0;
            _tracks.Add(t);
            TracksCreated++;
            Vote(t, det);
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
            _lastLooked.Remove(t.TrackId);
            if (_votes.TryGetValue(t.TrackId, out var votes))
            {
                _votes.Remove(t.TrackId);
                _votePool.Push(votes);
            }

            t.Label = null;
            _pool.Push(t);
        }

        void Raise(TrackedObject2D t, TrackChange change, double timestamp) => Changed?.Invoke(new TrackEvent(t, change, timestamp));

        void EnsureCapacity(int tracks, int detections)
        {
            if (_trackMatched.Length < tracks) _trackMatched = new bool[Math.Max(tracks, _trackMatched.Length * 2)];
            if (_detMatched.Length < detections) _detMatched = new bool[Math.Max(detections, _detMatched.Length * 2)];
            if (_detPlaced.Length < detections)
            {
                _detPlaced = new bool[Math.Max(detections, _detPlaced.Length * 2)];
                _detPosition = new Vector3[_detPlaced.Length];
            }
        }
    }
}
