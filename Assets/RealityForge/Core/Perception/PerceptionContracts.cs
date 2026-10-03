using System;
using System.Collections.Generic;
using UnityEngine;

namespace RealityForge.Core
{
    /// <summary>
    /// One detected object in one camera frame. Box is normalized image space: x to the right, y downward,
    /// origin at the top left, values 0 to 1. Mask and Embedding are optional and null for detector-only models.
    /// </summary>
    public struct ObjectObservation2D
    {
        public long FrameId;
        public double Timestamp;
        public int ClassId;
        public string Label;
        public float Confidence;
        public Rect Box;
        public byte[] Mask;
        public float[] Embedding;

        public Vector2 Center => Box.center;
    }

    /// <summary>A camera frame prepared for inference. Timestamp uses Time.realtimeSinceStartupAsDouble seconds.</summary>
    public struct FrameInput
    {
        public long FrameId;
        public double Timestamp;
        public int Width;
        public int Height;

        /// <summary>
        /// Size of the picture inside the square Image, placed at the top left with grey padding to the right and below.
        /// Zero means the picture fills the whole image (it was stretched). Keeping the aspect ratio scores better:
        /// the same photo gave 0.75 letterboxed and 0.57 stretched on YOLOX-Nano.
        /// </summary>
        public int ContentWidth;

        public int ContentHeight;

        /// <summary>RGBA32 image already scaled to the model input size. Owned by the frame source and reused, so read it during TrySubmit only.</summary>
        public Texture Image;

        /// <summary>
        /// The part of the camera picture this frame shows, normalized with y down. Zero size means the whole picture.
        /// Width and Height above are the region's size in camera pixels.
        /// </summary>
        public Rect Region;

        /// <summary>
        /// True when the pixels were turned 180 degrees so the model sees the scene upright. Boxes the detector returns
        /// are then in the turned picture and must be turned back into camera-image coordinates.
        /// </summary>
        public bool Rotated180;
    }

    /// <summary>A frame source that can hand the detector one region of the camera picture at full resolution.</summary>
    public interface IRegionFrameSource : IFrameSource
    {
        bool TryAcquire(Rect region, out FrameInput frame);
    }

    public enum DetectorState
    {
        Unloaded,
        Loading,
        Ready,
        Failed,
    }

    public struct DetectionStats
    {
        public long FrameId;
        public double CaptureTimestamp;
        public double InferenceMs;
        public double PostProcessMs;
        public int RawCount;
    }

    /// <summary>
    /// Detector or segmenter behind a model-neutral interface (ARCHITECTURE.md section 5). Everything runs on the
    /// main thread from the caller's point of view: Submit starts work and Collect polls for the result.
    /// Implementations may use a background thread or GPU queue internally.
    /// </summary>
    public interface IObjectDetector : IDisposable
    {
        string ModelName { get; }
        DetectorState State { get; }

        /// <summary>Why the detector failed. Empty unless State is Failed.</summary>
        string FailureMessage { get; }

        /// <summary>True while a submitted frame has not been collected yet.</summary>
        bool Busy { get; }

        /// <summary>Starts inference. Returns false, and does nothing, when busy or not ready.</summary>
        bool TrySubmit(in FrameInput frame);

        /// <summary>Copies the finished result into the list. Returns false when nothing new has finished.</summary>
        bool TryCollect(List<ObjectObservation2D> results, out DetectionStats stats);

        /// <summary>Abandons the frame in flight so a new one can be submitted. Used by the stall watchdog.</summary>
        void Cancel();
    }

    /// <summary>Segmenter variant. Same contract, but observations carry a Mask.</summary>
    public interface IObjectSegmenter : IObjectDetector
    {
    }

    public interface IFrameSource
    {
        string Description { get; }

        /// <summary>Latest camera frame not yet consumed. Returns false when there is no new frame.</summary>
        bool TryAcquire(out FrameInput frame);
    }

    public enum PerceptionState
    {
        Idle,
        Loading,
        Running,
        Failed,
    }

    /// <summary>Read-only view of the perception system for UI and diagnostics.</summary>
    public interface IPerceptionStatus
    {
        PerceptionState State { get; }
        string Message { get; }
        string ModelName { get; }
        float DetectorHz { get; }
        float MeasuredDetectorHz { get; }
        long FramesSubmitted { get; }
        long ResultsCollected { get; }
        long FramesDropped { get; }
        long Stalls { get; }
    }
}
