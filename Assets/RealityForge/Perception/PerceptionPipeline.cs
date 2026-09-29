using System;
using System.Collections.Generic;
using RealityForge.Core;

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
                if (_source.TryAcquire(out var frame))
                {
                    if (_detector.TrySubmit(frame))
                    {
                        _waiting = true;
                        _submitTime = now;
                        FramesSubmitted++;
                        Gate?.OnSubmitted(now);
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
