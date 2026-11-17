using System;
using System.Collections.Generic;
using UnityEngine;

namespace RealityForge.Core
{
    public enum PerformancePreset
    {
        BatterySaver,
        Balanced,
        Quality,
    }

    public enum AiVisionMode
    {
        Off,
        Labels,
        LabelsAndIds,
        Full,
    }

    /// <summary>Which bundled detector to use. Chosen from an on-device benchmark (Docs/MODEL_BENCHMARK.md).</summary>
    public enum DetectorModel
    {
        Nano,
        Tiny,
    }

    /// <summary>
    /// Where the game is played (S7-T06). Desk: a table top at real size. Ground: a floor, lawn or yard, with the whole
    /// game PlaySpace.GroundScale times bigger. See PlaySpace.
    /// </summary>
    public enum PlayArea
    {
        Desk,
        Ground,
    }

    public enum DepthOcclusionMode
    {
        Auto,
        On,
        Off,
    }

    /// <summary>
    /// Persisted user settings (PROJECT_SPEC.md section 2.13). Versioned. All debug options default to off.
    /// Some fields are not wired to behavior yet. They exist so save files stay stable as features land.
    /// </summary>
    [Serializable]
    public sealed class AppSettings
    {
        public const int CurrentSchema = 1;

        public int schemaVersion = CurrentSchema;

        public PerformancePreset performancePreset = PerformancePreset.Balanced;
        public float mlConfidenceThreshold = 0.5f;
        public AiVisionMode aiVisionMode = AiVisionMode.Off;
        public DetectorModel detectorModel = DetectorModel.Nano;
        public bool debugOverlayEnabled;

        /// <summary>
        /// Lets objects found by the ML detector into the game world (S7-T01). Off by default: games take real objects from
        /// marker cards and tap-to-mark blocks, and AI Vision is only an overlay.
        /// </summary>
        public bool aiObjectsInGame;

        /// <summary>Desk or Ground (S7-T06). Read by the AR rig when a mode opens.</summary>
        public PlayArea playArea = PlayArea.Desk;

        /// <summary>Developer switches to correct a mirrored or upside-down camera mapping on a device (test D22).</summary>
        public bool debugFlipImageX;

        public bool debugFlipImageY;
        public DepthOcclusionMode depthOcclusion = DepthOcclusionMode.Auto;

        /// <summary>
        /// Existence model for tracks and entities (S3-T09). WorldSpace since the owner's A73 A/B on 2026-10-04; Legacy
        /// stays selectable from the debug overlay. Saved settings keep their value.
        /// </summary>
        public TrackingModel trackingModel = TrackingModel.WorldSpace;
        public bool handTrackingEnabled;

        public float masterVolume = 1f;
        public float sfxVolume = 1f;
        public float musicVolume = 0.7f;

        public float textScale = 1f;
        public bool reduceMotion;
        public bool highContrast;
        public bool hapticsEnabled = true;

        public List<string> completedTutorials = new List<string>();

        public const float MinTextScale = 0.8f;
        public const float MaxTextScale = 1.6f;

        /// <summary>Clamps every value into its valid range and repairs nulls. Safe on any deserialized data.</summary>
        public void Sanitize()
        {
            schemaVersion = CurrentSchema;
            if (!Enum.IsDefined(typeof(PerformancePreset), performancePreset)) performancePreset = PerformancePreset.Balanced;
            if (!Enum.IsDefined(typeof(AiVisionMode), aiVisionMode)) aiVisionMode = AiVisionMode.Off;
            if (!Enum.IsDefined(typeof(DepthOcclusionMode), depthOcclusion)) depthOcclusion = DepthOcclusionMode.Auto;
            if (!Enum.IsDefined(typeof(DetectorModel), detectorModel)) detectorModel = DetectorModel.Nano;
            if (!Enum.IsDefined(typeof(PlayArea), playArea)) playArea = PlayArea.Desk;
            mlConfidenceThreshold = Clamp01(mlConfidenceThreshold, 0.5f);
            masterVolume = Clamp01(masterVolume, 1f);
            sfxVolume = Clamp01(sfxVolume, 1f);
            musicVolume = Clamp01(musicVolume, 0.7f);
            textScale = float.IsNaN(textScale) ? 1f : Mathf.Clamp(textScale, MinTextScale, MaxTextScale);
            if (completedTutorials == null) completedTutorials = new List<string>();
        }

        static float Clamp01(float v, float fallback) => float.IsNaN(v) ? fallback : Mathf.Clamp01(v);
    }
}
