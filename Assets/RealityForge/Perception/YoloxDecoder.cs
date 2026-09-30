using System;
using System.Collections.Generic;
using RealityForge.Core;
using UnityEngine;

namespace RealityForge.Perception
{
    /// <summary>
    /// Decodes YOLOX raw grid output into observations. This is a port of MLTools/rf_ml/decode.py and is tested
    /// against fixtures produced by that Python code, so the two stay in agreement.
    /// Output layout per prediction: centre x, centre y, width, height, objectness, then one score per class.
    /// It never allocates while decoding: all working arrays are sized once.
    /// </summary>
    public sealed class YoloxDecoder
    {
        public const int DefaultInputSize = 416;
        public const int DefaultClassCount = 80;
        public const int MaxCandidates = 512;
        static readonly int[] Strides = { 8, 16, 32 };

        public sealed class Settings
        {
            public float ScoreThreshold = 0.3f;
            public float NmsIou = 0.45f;

            /// <summary>Only these classes are returned. Null returns all of them.</summary>
            public HashSet<int> AllowedClasses;
        }

        readonly int _inputSize;
        readonly int _classCount;
        readonly int _rowLength;
        readonly float[] _gridX;
        readonly float[] _gridY;
        readonly float[] _stride;

        readonly int[] _candidate = new int[MaxCandidates];
        readonly int[] _classOf = new int[MaxCandidates];
        readonly float[] _score = new float[MaxCandidates];
        readonly float[] _x1 = new float[MaxCandidates];
        readonly float[] _y1 = new float[MaxCandidates];
        readonly float[] _x2 = new float[MaxCandidates];
        readonly float[] _y2 = new float[MaxCandidates];
        readonly bool[] _suppressed = new bool[MaxCandidates];

        public int PredictionCount => _gridX.Length;

        public YoloxDecoder(int inputSize = DefaultInputSize, int classCount = DefaultClassCount)
        {
            _inputSize = inputSize;
            _classCount = classCount;
            _rowLength = 5 + classCount;

            var total = 0;
            foreach (var s in Strides) total += (inputSize / s) * (inputSize / s);
            _gridX = new float[total];
            _gridY = new float[total];
            _stride = new float[total];

            var i = 0;
            foreach (var s in Strides)
            {
                var n = inputSize / s;
                for (var y = 0; y < n; y++)
                {
                    for (var x = 0; x < n; x++)
                    {
                        _gridX[i] = x;
                        _gridY[i] = y;
                        _stride[i] = s;
                        i++;
                    }
                }
            }
        }

        /// <summary>
        /// Decodes one frame. Boxes come out normalized to the original image, origin top left, y down.
        /// For a stretched square input, leave the letterbox at its default. For a letterboxed image, pass the
        /// scale, padding and image size used to build the input.
        /// </summary>
        public int Decode(ReadOnlySpan<float> output, Settings settings, List<ObjectObservation2D> into, long frameId, double timestamp,
            ClassMap labels = null, Letterbox? letterbox = null)
        {
            if (output.Length != _gridX.Length * _rowLength)
                throw new ArgumentException($"Expected {_gridX.Length * _rowLength} values, got {output.Length}.", nameof(output));

            var count = 0;
            for (var i = 0; i < _gridX.Length && count < MaxCandidates; i++)
            {
                var row = i * _rowLength;
                var objectness = output[row + 4];
                if (objectness < settings.ScoreThreshold) continue;

                var bestScore = 0f;
                var bestClass = -1;
                if (settings.AllowedClasses != null)
                {
                    foreach (var c in settings.AllowedClasses)
                    {
                        if ((uint)c >= (uint)_classCount) continue;
                        var s = objectness * output[row + 5 + c];
                        if (s > bestScore)
                        {
                            bestScore = s;
                            bestClass = c;
                        }
                    }
                }
                else
                {
                    for (var c = 0; c < _classCount; c++)
                    {
                        var s = objectness * output[row + 5 + c];
                        if (s > bestScore)
                        {
                            bestScore = s;
                            bestClass = c;
                        }
                    }
                }

                if (bestClass < 0 || bestScore < settings.ScoreThreshold) continue;

                var stride = _stride[i];
                var cx = (output[row] + _gridX[i]) * stride;
                var cy = (output[row + 1] + _gridY[i]) * stride;
                var w = Mathf.Exp(output[row + 2]) * stride;
                var h = Mathf.Exp(output[row + 3]) * stride;

                _candidate[count] = i;
                _classOf[count] = bestClass;
                _score[count] = bestScore;
                ToNormalized(cx - w * 0.5f, cy - h * 0.5f, cx + w * 0.5f, cy + h * 0.5f, letterbox, count);
                _suppressed[count] = false;
                count++;
            }

            SortByScoreDescending(count);

            var emitted = 0;
            for (var a = 0; a < count; a++)
            {
                if (_suppressed[a]) continue;

                var box = Rect.MinMaxRect(_x1[a], _y1[a], _x2[a], _y2[a]);
                into.Add(new ObjectObservation2D
                {
                    FrameId = frameId,
                    Timestamp = timestamp,
                    ClassId = _classOf[a],
                    Label = labels != null ? labels.LabelFor(_classOf[a]) : FallbackLabel(_classOf[a]),
                    Confidence = _score[a],
                    Box = box,
                });
                emitted++;

                // Class-aware suppression of everything ranked below that overlaps this box too much.
                for (var b = a + 1; b < count; b++)
                {
                    if (_suppressed[b] || _classOf[b] != _classOf[a]) continue;
                    if (Iou(a, b) > settings.NmsIou) _suppressed[b] = true;
                }
            }

            return emitted;
        }

        /// <summary>How the source image was placed into the square model input.</summary>
        public readonly struct Letterbox
        {
            public readonly float Scale;
            public readonly float PadX;
            public readonly float PadY;
            public readonly float ImageWidth;
            public readonly float ImageHeight;

            public Letterbox(float scale, float padX, float padY, float imageWidth, float imageHeight)
            {
                Scale = scale;
                PadX = padX;
                PadY = padY;
                ImageWidth = imageWidth;
                ImageHeight = imageHeight;
            }

            /// <summary>YOLOX puts the resized image at the top left and pads right and bottom.</summary>
            public static Letterbox TopLeft(int imageWidth, int imageHeight, int inputSize) =>
                new Letterbox(Mathf.Min(inputSize / (float)imageWidth, inputSize / (float)imageHeight), 0f, 0f, imageWidth, imageHeight);
        }

        void ToNormalized(float x1, float y1, float x2, float y2, Letterbox? letterbox, int index)
        {
            if (letterbox.HasValue)
            {
                var l = letterbox.Value;
                x1 = (x1 - l.PadX) / l.Scale / l.ImageWidth;
                x2 = (x2 - l.PadX) / l.Scale / l.ImageWidth;
                y1 = (y1 - l.PadY) / l.Scale / l.ImageHeight;
                y2 = (y2 - l.PadY) / l.Scale / l.ImageHeight;
            }
            else
            {
                x1 /= _inputSize;
                x2 /= _inputSize;
                y1 /= _inputSize;
                y2 /= _inputSize;
            }

            _x1[index] = Mathf.Clamp01(x1);
            _y1[index] = Mathf.Clamp01(y1);
            _x2[index] = Mathf.Clamp01(x2);
            _y2[index] = Mathf.Clamp01(y2);
        }

        float Iou(int a, int b)
        {
            var ix1 = Mathf.Max(_x1[a], _x1[b]);
            var iy1 = Mathf.Max(_y1[a], _y1[b]);
            var ix2 = Mathf.Min(_x2[a], _x2[b]);
            var iy2 = Mathf.Min(_y2[a], _y2[b]);
            var w = ix2 - ix1;
            var h = iy2 - iy1;
            if (w <= 0f || h <= 0f) return 0f;
            var inter = w * h;
            var areaA = Mathf.Max(0f, (_x2[a] - _x1[a]) * (_y2[a] - _y1[a]));
            var areaB = Mathf.Max(0f, (_x2[b] - _x1[b]) * (_y2[b] - _y1[b]));
            var union = areaA + areaB - inter;
            return union > 0f ? inter / union : 0f;
        }

        // Insertion sort by score, best first. Candidate counts are small, so this beats a general sort and allocates nothing.
        static readonly string[] FallbackLabels = new string[128];

        /// <summary>"class N" for a class with no label map, built once per class instead of once per detection.</summary>
        static string FallbackLabel(int classId)
        {
            if ((uint)classId >= (uint)FallbackLabels.Length) return "class " + classId;
            return FallbackLabels[classId] ??= "class " + classId;
        }

        void SortByScoreDescending(int count)
        {
            for (var i = 1; i < count; i++)
            {
                var s = _score[i];
                var c = _classOf[i];
                var idx = _candidate[i];
                var x1 = _x1[i];
                var y1 = _y1[i];
                var x2 = _x2[i];
                var y2 = _y2[i];
                var j = i - 1;
                while (j >= 0 && _score[j] < s)
                {
                    _score[j + 1] = _score[j];
                    _classOf[j + 1] = _classOf[j];
                    _candidate[j + 1] = _candidate[j];
                    _x1[j + 1] = _x1[j];
                    _y1[j + 1] = _y1[j];
                    _x2[j + 1] = _x2[j];
                    _y2[j + 1] = _y2[j];
                    j--;
                }

                _score[j + 1] = s;
                _classOf[j + 1] = c;
                _candidate[j + 1] = idx;
                _x1[j + 1] = x1;
                _y1[j + 1] = y1;
                _x2[j + 1] = x2;
                _y2[j + 1] = y2;
            }
        }
    }
}
