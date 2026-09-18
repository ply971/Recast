using System;
using System.Collections.Generic;
using System.Diagnostics;
using RealityForge.Core;
using Unity.InferenceEngine;
using UnityEngine;

namespace RealityForge.Perception
{
    /// <summary>
    /// YOLOX detector on Unity's Inference Engine (ONNX). Works on Android and, later, iOS, so no platform plugin
    /// is involved. The model is wrapped in a small graph that scales the 0 to 1 image tensor to the 0 to 255
    /// range YOLOX expects. Submission converts the frame texture to a tensor and schedules the model. Collection
    /// polls for the readback, decodes, and reports timings. The GPU compute backend is used when the device has
    /// compute shaders, and the CPU backend otherwise (for example in batch-mode tests).
    /// Only the Perception assembly may reference the Inference Engine.
    /// </summary>
    public sealed class InferenceEngineDetector : IObjectDetector
    {
        readonly string _name;
        readonly int _inputSize;
        readonly ClassMap _classes;
        readonly YoloxDecoder _decoder;
        readonly YoloxDecoder.Settings _settings;
        readonly TextureTransform _transform;

        Worker _worker;
        Tensor<float> _input;
        Tensor<float> _pending;
        long _pendingFrame;
        double _pendingCapture;
        int _pendingContentWidth;
        int _pendingContentHeight;
        long _submitTicks;

        public string ModelName => _name;
        public DetectorState State { get; private set; } = DetectorState.Loading;
        public string FailureMessage { get; private set; } = string.Empty;
        public bool Busy { get; private set; }
        public BackendType Backend { get; }

        /// <summary>Loads the model synchronously. Failure is reported through State, never thrown.</summary>
        public InferenceEngineDetector(ModelAsset asset, string name, ClassMap classes, int inputSize = YoloxDecoder.DefaultInputSize,
            BackendType? backend = null, float scoreThreshold = 0.3f)
        {
            _name = name;
            _classes = classes ?? new ClassMap();
            _inputSize = inputSize;
            Backend = backend ?? (SystemInfo.supportsComputeShaders ? BackendType.GPUCompute : BackendType.CPU);
            _decoder = new YoloxDecoder(inputSize);
            _settings = new YoloxDecoder.Settings { ScoreThreshold = scoreThreshold, AllowedClasses = BuildAllowed(_classes) };

            // The frame texture is upright with a bottom-left origin. The model wants the first row at the top, in BGR order.
            _transform = new TextureTransform()
                .SetDimensions(inputSize, inputSize, 3)
                .SetTensorLayout(TensorLayout.NCHW)
                .SetCoordOrigin(CoordOrigin.TopLeft)
                .SetChannelSwizzle(2, 1, 0, 3);

            try
            {
                if (asset == null) throw new ArgumentNullException(nameof(asset), "The model asset is missing.");
                var source = ModelLoader.Load(asset);
                var graph = new FunctionalGraph();
                var image = graph.AddInput(source, 0);
                var outputs = Functional.Forward(source, image * 255f);
                graph.AddOutputs(outputs);
                var model = graph.Compile();

                _worker = new Worker(model, Backend);
                _input = new Tensor<float>(new TensorShape(1, 3, inputSize, inputSize));
                State = DetectorState.Ready;
                Log.Info(LogCategory.ML, $"detector {name} ready on {Backend}, input {inputSize}, {_settings.AllowedClasses?.Count ?? 0} classes");
            }
            catch (Exception e)
            {
                State = DetectorState.Failed;
                FailureMessage = "Model could not be loaded: " + e.Message;
                Log.Error(LogCategory.ML, $"detector {name} failed to load: {e.Message}");
                Dispose();
                State = DetectorState.Failed;
            }
        }

        static HashSet<int> BuildAllowed(ClassMap classes)
        {
            if (classes.Count == 0) return null;
            var set = new HashSet<int>();
            foreach (var c in classes.classes) set.Add(c.id);
            return set;
        }

        public bool TrySubmit(in FrameInput frame)
        {
            if (State != DetectorState.Ready || Busy || frame.Image == null) return false;

            try
            {
                TextureConverter.ToTensor(frame.Image, _input, _transform);
                _worker.Schedule(_input);
                _pending = _worker.PeekOutput() as Tensor<float>;
                _pending.ReadbackRequest();
            }
            catch (Exception e)
            {
                Fail("Inference could not start: " + e.Message);
                return false;
            }

            _pendingFrame = frame.FrameId;
            _pendingCapture = frame.Timestamp;
            _pendingContentWidth = frame.ContentWidth;
            _pendingContentHeight = frame.ContentHeight;
            _submitTicks = Stopwatch.GetTimestamp();
            Busy = true;
            return true;
        }

        public bool TryCollect(List<ObjectObservation2D> results, out DetectionStats stats)
        {
            stats = default;
            if (!Busy || _pending == null || !_pending.IsReadbackRequestDone()) return false;

            var inferenceMs = (Stopwatch.GetTimestamp() - _submitTicks) * 1000.0 / Stopwatch.Frequency;
            var decodeStart = Stopwatch.GetTimestamp();
            var before = results.Count;
            try
            {
                using (var cpu = _pending.ReadbackAndClone() as Tensor<float>)
                {
                    var data = cpu.AsReadOnlySpan();
                    // A letterboxed frame reports where the picture sits. Coordinates are already in input pixels, so the
                    // only conversion is dividing by the picture size instead of the whole square.
                    YoloxDecoder.Letterbox? letterbox = _pendingContentWidth > 0 && _pendingContentHeight > 0
                        ? new YoloxDecoder.Letterbox(1f, 0f, 0f, _pendingContentWidth, _pendingContentHeight)
                        : (YoloxDecoder.Letterbox?)null;
                    _decoder.Decode(data, _settings, results, _pendingFrame, _pendingCapture, _classes, letterbox);
                }
            }
            catch (Exception e)
            {
                Busy = false;
                Fail("Result could not be read: " + e.Message);
                return false;
            }

            Busy = false;
            stats = new DetectionStats
            {
                FrameId = _pendingFrame,
                CaptureTimestamp = _pendingCapture,
                InferenceMs = inferenceMs,
                PostProcessMs = (Stopwatch.GetTimestamp() - decodeStart) * 1000.0 / Stopwatch.Frequency,
                RawCount = results.Count - before,
            };
            return true;
        }

        public void Cancel() => Busy = false;

        void Fail(string message)
        {
            State = DetectorState.Failed;
            FailureMessage = message;
            Log.Error(LogCategory.ML, $"detector {_name}: {message}");
        }

        public void Dispose()
        {
            Busy = false;
            _pending = null;
            _input?.Dispose();
            _input = null;
            _worker?.Dispose();
            _worker = null;
            if (State != DetectorState.Failed) State = DetectorState.Unloaded;
        }
    }
}
