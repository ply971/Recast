namespace RealityForge.Core
{
    /// <summary>
    /// How tracks and entities decide that an object exists (S3-T09, ARCHITECTURE.md sections 7 and 8).
    /// </summary>
    public enum TrackingModel
    {
        /// <summary>
        /// The original behaviour: one confidence value that missing depth reduces and every missed update decays, a
        /// track lost after a short unseen grace period, and proxies gated on that confidence.
        /// </summary>
        Legacy,

        /// <summary>
        /// Existence and geometry are separate. Existence changes only with evidence the detector could have seen
        /// (visible, covered by the pass); missing depth widens position uncertainty instead. Loss needs evidence of
        /// absence or a long unseen timeout, and proxies use existence with hysteresis.
        /// </summary>
        WorldSpace,
    }
}
