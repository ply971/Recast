using System;
using System.Collections.Generic;
using RealityForge.Core;
using UnityEngine;

namespace RealityForge.Perception
{
    /// <summary>A scripted object with a path in normalized image space and optional hidden intervals.</summary>
    public sealed class SyntheticObject
    {
        public int ClassId;
        public string Label;
        public Vector2 Size = new Vector2(0.1f, 0.15f);
        public Func<double, Vector2> Center = _ => new Vector2(0.5f, 0.5f);
        public readonly List<Vector2Double> Hidden = new List<Vector2Double>();

        public bool IsVisible(double t)
        {
            for (var i = 0; i < Hidden.Count; i++)
                if (t >= Hidden[i].x && t < Hidden[i].y) return false;
            return true;
        }
    }

    public readonly struct Vector2Double
    {
        public readonly double x;
        public readonly double y;

        public Vector2Double(double x, double y)
        {
            this.x = x;
            this.y = y;
        }
    }

    /// <summary>
    /// Deterministic fake world that produces detector-like output: noisy boxes, random misses, occlusion windows.
    /// Used by unit tests, by AI Vision in the editor, and as a demo fallback when no model is available.
    /// </summary>
    public sealed class SyntheticScene
    {
        readonly System.Random _rng;

        public readonly List<SyntheticObject> Objects = new List<SyntheticObject>();

        /// <summary>Standard deviation of box position noise, in normalized image units.</summary>
        public float PositionNoise = 0.004f;

        public float SizeNoise = 0.004f;
        public float MissProbability = 0.05f;
        public float BaseConfidence = 0.8f;
        public float ConfidenceNoise = 0.08f;

        /// <summary>Chance per frame of one random low-confidence false detection.</summary>
        public float FalsePositiveProbability;

        public SyntheticScene(int seed = 1234)
        {
            _rng = new System.Random(seed);
        }

        public SyntheticObject Add(int classId, string label, Vector2 size, Func<double, Vector2> path)
        {
            var o = new SyntheticObject { ClassId = classId, Label = label, Size = size, Center = path };
            Objects.Add(o);
            return o;
        }

        /// <summary>Ground truth center for an object, ignoring occlusion and noise.</summary>
        public Vector2 TruthCenter(int index, double t) => Objects[index].Center(t);

        public void Generate(double time, long frameId, List<ObjectObservation2D> into)
        {
            foreach (var o in Objects)
            {
                if (!o.IsVisible(time)) continue;
                if (NextFloat() < MissProbability) continue;

                var c = o.Center(time);
                var w = Mathf.Max(0.01f, o.Size.x + Gauss() * SizeNoise);
                var h = Mathf.Max(0.01f, o.Size.y + Gauss() * SizeNoise);
                var cx = c.x + Gauss() * PositionNoise;
                var cy = c.y + Gauss() * PositionNoise;

                into.Add(new ObjectObservation2D
                {
                    FrameId = frameId,
                    Timestamp = time,
                    ClassId = o.ClassId,
                    Label = o.Label,
                    Confidence = Mathf.Clamp01(BaseConfidence + Gauss() * ConfidenceNoise),
                    Box = new Rect(cx - w * 0.5f, cy - h * 0.5f, w, h),
                });
            }

            if (FalsePositiveProbability > 0f && NextFloat() < FalsePositiveProbability)
            {
                var x = NextFloat() * 0.8f;
                var y = NextFloat() * 0.8f;
                into.Add(new ObjectObservation2D
                {
                    FrameId = frameId,
                    Timestamp = time,
                    ClassId = 99,
                    Label = "noise",
                    Confidence = 0.3f + NextFloat() * 0.1f,
                    Box = new Rect(x, y, 0.08f, 0.08f),
                });
            }
        }

        float NextFloat() => (float)_rng.NextDouble();

        // Box-Muller transform for a standard normal sample.
        float Gauss()
        {
            var u1 = 1.0 - _rng.NextDouble();
            var u2 = _rng.NextDouble();
            return (float)(Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2));
        }

        /// <summary>Three objects: a bottle sliding sideways, a cup circling and a book that is hidden by a hand for a moment.</summary>
        public static SyntheticScene CreateDemo(int seed = 1234)
        {
            var scene = new SyntheticScene(seed);
            scene.Add(0, "bottle", new Vector2(0.08f, 0.22f), t => new Vector2(0.5f + 0.3f * (float)Math.Sin(t * 0.8), 0.45f));
            scene.Add(1, "cup", new Vector2(0.1f, 0.12f), t => new Vector2(0.5f + 0.2f * (float)Math.Cos(t * 0.6), 0.65f + 0.1f * (float)Math.Sin(t * 0.6)));
            var book = scene.Add(2, "book", new Vector2(0.2f, 0.14f), t => new Vector2(0.25f, 0.75f));
            book.Hidden.Add(new Vector2Double(6.0, 6.5));
            return scene;
        }
    }

    /// <summary>Detector that reads from a SyntheticScene with a simulated inference delay.</summary>
    public sealed class SyntheticDetector : IObjectDetector
    {
        readonly SyntheticScene _scene;
        readonly Func<double> _clock;
        readonly double _latencySeconds;
        long _pendingFrame;
        double _pendingCapture;
        double _readyAt;

        public string ModelName => "synthetic";
        public DetectorState State { get; private set; } = DetectorState.Ready;
        public string FailureMessage { get; private set; } = string.Empty;
        public bool Busy { get; private set; }

        public SyntheticDetector(SyntheticScene scene, Func<double> clock, double latencySeconds = 0.06)
        {
            _scene = scene ?? throw new ArgumentNullException(nameof(scene));
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
            _latencySeconds = latencySeconds;
        }

        public void SimulateFailure(string message)
        {
            State = DetectorState.Failed;
            FailureMessage = message;
        }

        public void SimulateLoading() => State = DetectorState.Loading;

        public void SimulateReady() => State = DetectorState.Ready;

        /// <summary>Makes the detector accept frames but never answer, to exercise the watchdog.</summary>
        public bool NeverAnswer { get; set; }

        public bool TrySubmit(in FrameInput frame)
        {
            if (State != DetectorState.Ready || Busy) return false;
            Busy = true;
            _pendingFrame = frame.FrameId;
            _pendingCapture = frame.Timestamp;
            _readyAt = _clock() + _latencySeconds;
            return true;
        }

        public bool TryCollect(List<ObjectObservation2D> results, out DetectionStats stats)
        {
            stats = default;
            if (!Busy || NeverAnswer || _clock() < _readyAt) return false;

            Busy = false;
            var before = results.Count;
            _scene.Generate(_pendingCapture, _pendingFrame, results);
            stats = new DetectionStats
            {
                FrameId = _pendingFrame,
                CaptureTimestamp = _pendingCapture,
                InferenceMs = _latencySeconds * 1000.0,
                PostProcessMs = 0.2,
                RawCount = results.Count - before,
            };
            return true;
        }

        public void Cancel() => Busy = false;

        public void Dispose()
        {
            Busy = false;
            State = DetectorState.Unloaded;
        }
    }

    /// <summary>Frame source for tests and the editor: a new frame on every call, stamped with the clock.</summary>
    public sealed class SyntheticFrameSource : IFrameSource
    {
        readonly Func<double> _clock;
        long _next = 1;

        public string Description => "synthetic frames";

        public SyntheticFrameSource(Func<double> clock)
        {
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        }

        public bool TryAcquire(out FrameInput frame)
        {
            frame = new FrameInput { FrameId = _next++, Timestamp = _clock(), Width = 320, Height = 320 };
            return true;
        }
    }
}
