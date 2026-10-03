using RealityForge.Core;

namespace RealityForge.Tests.SimLab
{
    /// <summary>
    /// D04 with the WorldSpace tracking model. The move puts the cup in front of the bottle, where the detector merges
    /// both into one box; world-space association (S3-T10) keeps that box on the cup. Every check is asserted.
    /// </summary>
    public class SimLabD04WorldSpaceTests : SimLabD04Tests
    {
        protected override TrackingModel Model => TrackingModel.WorldSpace;

        /// <summary>S3-T10 world-space association covers the cup-in-front-of-bottle case, so every check is asserted.</summary>
        protected override string KnownIssue => null;
    }
}
