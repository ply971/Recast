using System;
using System.Collections.Generic;
using RealityForge.Core;
using UnityEngine;

namespace RealityForge.SimLab
{
    /// <summary>
    /// Wraps the real detector so the editor behaves like a phone: fewer passes per second, results arriving later,
    /// noisier boxes, missed detections and occasional whole-frame hitches. Seeded, so runs are repeatable. Installed
    /// through PerceptionDriver.EditorDetectorDecorator, which only exists in the editor.
    /// </summary>
    public sealed class EmulatedPhoneDetector : IObjectDetector
    {
        readonly IObjectDetector _inner;
        readonly PhoneEmulationProfile _p;
        readonly System.Random _rng;
        readonly List<ObjectObservation2D> _held = new List<ObjectObservation2D>(64);
        DetectionStats _heldStats;
        bool _holding;
        double _releaseAt;
        double _submittedAt;
        double _lastSubmit = double.MinValue;
        double _nextStall;

        public EmulatedPhoneDetector(IObjectDetector inner, PhoneEmulationProfile profile)
        {
            _inner = inner ?? throw new ArgumentNullException(nameof(inner));
            _p = profile ?? PhoneEmulationProfile.A73();
            _rng = new System.Random(_p.Seed);
            _nextStall = Now + _p.StallPeriodSeconds;
        }

        public long Submitted { get; private set; }

        /// <summary>The detections the last released pass delivered, for diagnosing association in SimLab.</summary>
        public readonly List<ObjectObservation2D> LastDelivered = new List<ObjectObservation2D>(64);
        public long DroppedDetections { get; private set; }
        public int Stalls { get; private set; }

        public string ModelName => _inner.ModelName + " (" + _p.Name + " emulation)";
        public DetectorState State => _inner.State;
        public string FailureMessage => _inner.FailureMessage;
        public bool Busy => _inner.Busy || _holding;

        static double Now => Time.realtimeSinceStartupAsDouble;

        public bool TrySubmit(in FrameInput frame)
        {
            MaybeStall();
            var now = Now;
            if (_holding || now - _lastSubmit < 1.0 / Math.Max(0.1f, _p.MaxHz)) return false;
            if (!_inner.TrySubmit(frame)) return false;
            _lastSubmit = now;
            _submittedAt = now;
            Submitted++;
            return true;
        }

        public bool TryCollect(List<ObjectObservation2D> results, out DetectionStats stats)
        {
            MaybeStall();
            stats = default;
            var now = Now;
            if (!_holding)
            {
                _held.Clear();
                if (!_inner.TryCollect(_held, out _heldStats)) return false;
                Perturb();
                _holding = true;
                _releaseAt = Math.Max(_submittedAt + _p.LatencySeconds, now);
            }

            if (now < _releaseAt) return false;

            results.Clear();
            results.AddRange(_held);
            LastDelivered.Clear();
            LastDelivered.AddRange(_held);
            stats = _heldStats;
            // The surprise gate weighs the cost of a pass by its inference time, so report the phone's.
            stats.InferenceMs = Math.Max(stats.InferenceMs, _p.LatencySeconds * 1000.0);
            stats.RawCount = _held.Count;
            _holding = false;
            return true;
        }

        public void Cancel()
        {
            _inner.Cancel();
            _holding = false;
        }

        public void Dispose() => _inner.Dispose();

        void Perturb()
        {
            var centreSigma = _p.BoxJitterPixels / Math.Max(1f, _p.InputPixels);
            for (var i = _held.Count - 1; i >= 0; i--)
            {
                if (_rng.NextDouble() < _p.DropRate)
                {
                    _held.RemoveAt(i);
                    DroppedDetections++;
                    continue;
                }

                var d = _held[i];
                var b = d.Box;
                var w = Mathf.Clamp(b.width * (1f + Gaussian() * _p.ScaleJitter), 0.002f, 1f);
                var h = Mathf.Clamp(b.height * (1f + Gaussian() * _p.ScaleJitter), 0.002f, 1f);
                var cx = Mathf.Clamp01(b.center.x + Gaussian() * centreSigma);
                var cy = Mathf.Clamp01(b.center.y + Gaussian() * centreSigma);
                d.Box = new Rect(cx - w * 0.5f, cy - h * 0.5f, w, h);
                _held[i] = d;
            }
        }

        /// <summary>A whole-frame hitch, like a phone's garbage collection or thermal stall: the main thread stops.</summary>
        void MaybeStall()
        {
            if (_p.StallSeconds <= 0f || Now < _nextStall) return;
            _nextStall = Now + _p.StallPeriodSeconds;
            Stalls++;
            System.Threading.Thread.Sleep(Mathf.RoundToInt(_p.StallSeconds * 1000f));
        }

        float Gaussian()
        {
            // Box-Muller with the seeded generator.
            var u1 = 1.0 - _rng.NextDouble();
            var u2 = _rng.NextDouble();
            return (float)(Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2));
        }
    }
}
