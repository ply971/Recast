namespace RealityForge.SimLab
{
    /// <summary>
    /// How SimLab degrades the editor's detector to behave like a phone's. The A73 values come from the device runs on
    /// record (YOLOX-Nano about 150 ms, about 7 Hz) and the S3-T09 task; jitter, drops and stalls are a model of camera
    /// noise and hitches, to be calibrated against real captures later.
    /// </summary>
    public sealed class PhoneEmulationProfile
    {
        public string Name = "A73";

        /// <summary>Most detector passes per second.</summary>
        public float MaxHz = 7f;

        /// <summary>Time from frame capture to the detections being available.</summary>
        public float LatencySeconds = 0.150f;

        /// <summary>Standard deviation of the box centre noise, in model input pixels.</summary>
        public float BoxJitterPixels = 3f;

        /// <summary>Standard deviation of the relative box size noise.</summary>
        public float ScaleJitter = 0.05f;

        /// <summary>Share of detections removed at random.</summary>
        public float DropRate = 0.05f;

        /// <summary>Length of one whole-frame hitch, and how often one happens.</summary>
        public float StallSeconds = 0.3f;
        public float StallPeriodSeconds = 10f;

        /// <summary>Model input size the jitter in pixels refers to.</summary>
        public float InputPixels = 416f;

        public int Seed = 20261003;

        public static PhoneEmulationProfile A73() => new PhoneEmulationProfile();
    }
}
