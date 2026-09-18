using System.Collections.Generic;
using RealityForge.Core;
using Unity.InferenceEngine;
using UnityEngine;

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
    /// Creates the detector for a real camera. Model files are not in git. They are downloaded with hash checks and
    /// copied into a gitignored Resources folder by Tools/install-models.ps1. A build without them still runs:
    /// it reports that no model is installed and detection stays off.
    /// </summary>
    public static class DetectorFactory
    {
        public const string NoModelMessage = "No detection model is installed in this build.";

        public static string ResourceNameFor(DetectorModel model) => "Models/" + (model == DetectorModel.Tiny ? "yolox_tiny" : "yolox_nano");

        public static IObjectDetector CreateForDevice(ClassMap classes, DetectorModel model)
        {
            var resource = ResourceNameFor(model);
            var name = resource.Substring("Models/".Length);
            var asset = Resources.Load<ModelAsset>(resource);
            if (asset == null)
                return new FailedDetector(NoModelMessage + " Missing " + name + ". Run Tools/install-models.ps1 and rebuild.", name);
            return new InferenceEngineDetector(asset, name, classes);
        }
    }
}
