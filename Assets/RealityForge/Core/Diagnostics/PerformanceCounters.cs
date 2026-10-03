using System;
using System.Collections.Generic;

namespace RealityForge.Core
{
    /// <summary>
    /// Named rolling counters for frame time and, from Sprint 2, ML and tracking timings.
    /// Register once at startup, then Record allocates nothing. Each counter keeps the last 120 samples.
    /// </summary>
    public sealed class PerformanceCounters
    {
        public const int Window = 120;
        public const string FrameMsName = "frame_ms";

        readonly List<string> _names = new List<string>();
        readonly List<float[]> _samples = new List<float[]>();
        readonly List<int> _counts = new List<int>();
        readonly List<int> _next = new List<int>();
        readonly List<double> _sums = new List<double>();
        readonly float[] _medianScratch = new float[Window];

        public int FrameMs { get; }

        public PerformanceCounters()
        {
            FrameMs = Register(FrameMsName);
        }

        public int Count => _names.Count;

        public string NameOf(int handle) => _names[handle];

        /// <summary>Returns the handle for a name, creating the counter on first use. Allocates, so call at startup.</summary>
        public int Register(string name)
        {
            if (string.IsNullOrEmpty(name)) throw new ArgumentException("Counter name is required.", nameof(name));
            var existing = _names.IndexOf(name);
            if (existing >= 0) return existing;
            _names.Add(name);
            _samples.Add(new float[Window]);
            _counts.Add(0);
            _next.Add(0);
            _sums.Add(0d);
            return _names.Count - 1;
        }

        /// <summary>Adds one sample. No allocation.</summary>
        public void Record(int handle, float value)
        {
            var buffer = _samples[handle];
            var next = _next[handle];
            var count = _counts[handle];
            var sum = _sums[handle];

            if (count == Window) sum -= buffer[next];
            else _counts[handle] = count + 1;

            buffer[next] = value;
            _sums[handle] = sum + value;
            _next[handle] = (next + 1) % Window;
        }

        public int SampleCount(int handle) => _counts[handle];

        public float Average(int handle)
        {
            var n = _counts[handle];
            return n == 0 ? 0f : (float)(_sums[handle] / n);
        }

        public float Last(int handle)
        {
            if (_counts[handle] == 0) return 0f;
            var index = (_next[handle] - 1 + Window) % Window;
            return _samples[handle][index];
        }

        /// <summary>Median of the bounded sample window. Call on the owning thread at diagnostic frequency.</summary>
        public float Median(int handle)
        {
            var count = _counts[handle];
            if (count == 0) return 0f;
            Array.Copy(_samples[handle], _medianScratch, count);
            Array.Sort(_medianScratch, 0, count);
            var middle = count / 2;
            return count % 2 == 0 ? (_medianScratch[middle - 1] + _medianScratch[middle]) * 0.5f : _medianScratch[middle];
        }

        /// <summary>Largest sample in the window. Walks the window, so call from UI at a low rate.</summary>
        public float Max(int handle)
        {
            var n = _counts[handle];
            var max = 0f;
            var buffer = _samples[handle];
            for (var i = 0; i < n; i++)
                if (buffer[i] > max) max = buffer[i];
            return max;
        }

        /// <summary>Frames per second from the average frame time.</summary>
        public float AverageFps()
        {
            var ms = Average(FrameMs);
            return ms <= 0.0001f ? 0f : 1000f / ms;
        }
    }
}
