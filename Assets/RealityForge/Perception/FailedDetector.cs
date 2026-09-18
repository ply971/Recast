using System.Collections.Generic;
using RealityForge.Core;

namespace RealityForge.Perception
{
    /// <summary>
    /// Stands in when no real model can run. It reports Failed with the reason, so the pipeline shows a clear
    /// state and the app keeps working without detection (S2-T01: graceful model-load failure).
    /// </summary>
    public sealed class FailedDetector : IObjectDetector
    {
        public FailedDetector(string message, string modelName = "none")
        {
            FailureMessage = message;
            ModelName = modelName;
        }

        public string ModelName { get; }
        public DetectorState State => DetectorState.Failed;
        public string FailureMessage { get; }
        public bool Busy => false;

        public bool TrySubmit(in FrameInput frame) => false;

        public bool TryCollect(List<ObjectObservation2D> results, out DetectionStats stats)
        {
            stats = default;
            return false;
        }

        public void Cancel()
        {
        }

        public void Dispose()
        {
        }
    }

    /// <summary>
    /// Creates the detector for a real camera. No model is bundled yet: choosing the runtime and model is a
    /// human decision made from an on-device benchmark (Docs/PROJECT_DECISIONS.md), so this reports why.
    /// Replace the body once the decision is recorded.
    /// </summary>
    public static class DetectorFactory
    {
        public const string NoModelMessage = "No detection model is installed in this build.";

        public static IObjectDetector CreateForDevice() => new FailedDetector(NoModelMessage);
    }
}
