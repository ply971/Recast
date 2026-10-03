using System;
using System.Collections.Generic;
using RealityForge.Core;
using UnityEngine;

namespace RealityForge.Perception
{
    /// <summary>
    /// Frame source, detector and tracker wired together (S2-T01). Pure C# driven by Tick, so it is unit tested
    /// with a fake detector and clock. It never runs the model every render frame: submissions follow DetectorHz.
    /// A watchdog drops a submission that never returns, and a failed or missing model leaves the pipeline
    /// in a reported Failed state instead of throwing.
    /// </summary>
    public sealed class PerceptionPipeline : IPerceptionStatus
    {
        public const double StallSeconds = 2.0;

        readonly IFrameSource _source;
        readonly IObjectDetector _detector;
        readonly IObjectTracker _tracker;
        readonly PerformanceCounters _counters;
        readonly List<ObjectObservation2D> _results = new List<ObjectObservation2D>(64);
        readonly int _inferenceMs, _postMs, _latencyMs;

        double _nextSubmit;
        double _submitTime;
        bool _waiting;
        double _rateWindowStart;
        long _rateWindowCount;

        public PerceptionState State { get; private set; } = PerceptionState.Idle;
        public string Message { get; private set; } = string.Empty;
        public string ModelName => _detector.ModelName;
        public float DetectorHz { get; set; } = 10f;

        /// <summary>
        /// Optional gate that decides whether a detection is worth running now. DetectorHz stays the maximum rate.
        /// Null runs the detector at DetectorHz, as before.
        /// </summary>
        public IDetectionGate Gate { get; set; }

        /// <summary>Optional tiling. Used when the frame source can crop (IRegionFrameSource). Null looks at whole frames.</summary>
        public TilePlanner Tiles { get; set; }

        public long TilePasses { get; private set; }

        Rect _submitRegion = new Rect(0f, 0f, 1f, 1f);
        bool _submitRotated;
        float _submitPixelsX = float.MaxValue;
        float _submitPixelsY = float.MaxValue;
        public float MeasuredDetectorHz { get; private set; }
        public long FramesSubmitted { get; private set; }
        public long ResultsCollected { get; private set; }
        public long FramesDropped { get; private set; }
        public long Stalls { get; private set; }

        public PerceptionPipeline(IFrameSource source, IObjectDetector detector, IObjectTracker tracker, PerformanceCounters counters = null)
        {
            _source = source ?? throw new ArgumentNullException(nameof(source));
            _detector = detector ?? throw new ArgumentNullException(nameof(detector));
            _tracker = tracker ?? throw new ArgumentNullException(nameof(tracker));
            _counters = counters;
            if (_counters != null)
            {
                _inferenceMs = _counters.Register("inference_ms");
                _postMs = _counters.Register("postprocess_ms");
                _latencyMs = _counters.Register("detect_latency_ms");
            }
        }

        /// <summary>Call every frame with the same monotonic clock and origin as FrameInput.Timestamp.</summary>
        bool Acquire(out FrameInput frame)
        {
            if (Tiles != null && _source is IRegionFrameSource regions)
            {
                var forceFull = Gate is SurpriseGate surprise && surprise.LastForced;
                return regions.TryAcquire(Tiles.Next(forceFull), out frame);
            }

            return _source.TryAcquire(out frame);
        }

        void RememberRegion(in FrameInput frame)
        {
            var region = frame.Region.width > 0f && frame.Region.height > 0f ? frame.Region : new Rect(0f, 0f, 1f, 1f);
            _submitRegion = region;
            _submitRotated = frame.Rotated180;
            if (region.width < 0.999f || region.height < 0.999f) TilePasses++;

            // Model pixels per full image width and height, for the tracker's "could this pass have seen it" test.
            var contentWidth = frame.ContentWidth > 0 ? frame.ContentWidth : frame.Width;
            var contentHeight = frame.ContentHeight > 0 ? frame.ContentHeight : frame.Height;
            _submitPixelsX = contentWidth > 0 ? contentWidth / region.width : float.MaxValue;
            _submitPixelsY = contentHeight > 0 ? contentHeight / region.height : float.MaxValue;
        }

        /// <summary>The model saw the picture turned 180 degrees: turn its boxes back into camera-image coordinates.</summary>
        static void UnrotateBoxes(List<ObjectObservation2D> results)
        {
            for (var i = 0; i < results.Count; i++)
            {
                var d = results[i];
                var b = d.Box;
                d.Box = new Rect(1f - b.xMax, 1f - b.yMax, b.width, b.height);
                results[i] = d;
            }
        }

        /// <summary>
        /// Detections of a tile come back normalized to the tile. Put them in whole-picture coordinates, and drop boxes
        /// cut by an inner tile edge: the overlapping neighbour tile or the next whole-frame pass sees them whole.
        /// </summary>
        static void MapToFullImage(List<ObjectObservation2D> results, Rect region)
        {
            if (region.width >= 0.999f && region.height >= 0.999f) return;
            const float Edge = 0.01f;
            for (var i = results.Count - 1; i >= 0; i--)
            {
                var d = results[i];
                var b = d.Box;
                var cut = (b.xMin < Edge && region.xMin > 0.001f) || (b.xMax > 1f - Edge && region.xMax < 0.999f)
                          || (b.yMin < Edge && region.yMin > 0.001f) || (b.yMax > 1f - Edge && region.yMax < 0.999f);
                if (cut)
                {
                    results.RemoveAt(i);
                    continue;
                }

                d.Box = new Rect(region.x + b.x * region.width, region.y + b.y * region.height, b.width * region.width, b.height * region.height);
                results[i] = d;
            }
        }

        public void Tick(double now)
        {
            switch (_detector.State)
            {
                case DetectorState.Failed:
                    Set(PerceptionState.Failed, string.IsNullOrEmpty(_detector.FailureMessage) ? "Model failed to load." : _detector.FailureMessage);
                    return;
                case DetectorState.Unloaded:
                case DetectorState.Loading:
                    Set(PerceptionState.Loading, "Loading model.");
                    return;
            }

            Set(PerceptionState.Running, string.Empty);

            if (_waiting)
            {
                if (_detector.TryCollect(_results, out var stats))
                {
                    _waiting = false;
                    ResultsCollected++;
                    CountRate(now);
                    if (_counters != null)
                    {
                        _counters.Record(_inferenceMs, (float)stats.InferenceMs);
                        _counters.Record(_postMs, (float)stats.PostProcessMs);
                        _counters.Record(_latencyMs, (float)((now - stats.CaptureTimestamp) * 1000.0));
                    }

                    Gate?.OnCollected(now, stats.InferenceMs);
                    if (_submitRotated) UnrotateBoxes(_results);
                    MapToFullImage(_results, _submitRegion);
                    if (_tracker is ObjectTracker coverage) coverage.SetPassCoverage(_submitRegion, _submitPixelsX, _submitPixelsY);
                    _tracker.Update(_results, stats.CaptureTimestamp);
                    _results.Clear();
                }
                else if (now - _submitTime > StallSeconds)
                {
                    // The detector never answered. Forget it and try again so a stuck model cannot freeze tracking.
                    Stalls++;
                    _waiting = false;
                    _detector.Cancel();
                }
            }

            if (!_waiting && now >= _nextSubmit && !_detector.Busy && (Gate == null || Gate.ShouldRun(now)))
            {
                if (Acquire(out var frame))
                {
                    if (_detector.TrySubmit(frame))
                    {
                        _waiting = true;
                        _submitTime = now;
                        FramesSubmitted++;
                        Gate?.OnSubmitted(now);
                        RememberRegion(frame);
                    }
                    else
                    {
                        FramesDropped++;
                    }

                    _nextSubmit = now + 1.0 / Math.Max(0.5f, DetectorHz);
                }
            }

            _tracker.Advance(now);
        }

        void Set(PerceptionState state, string message)
        {
            State = state;
            Message = message;
        }

        void CountRate(double now)
        {
            if (_rateWindowCount == 0) _rateWindowStart = now;
            _rateWindowCount++;
            var span = now - _rateWindowStart;
            if (span >= 1.0)
            {
                MeasuredDetectorHz = (float)(_rateWindowCount / span);
                _rateWindowCount = 0;
            }
        }
    }
}
