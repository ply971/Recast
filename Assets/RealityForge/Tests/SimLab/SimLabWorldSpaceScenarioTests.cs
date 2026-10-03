using RealityForge.Core;

namespace RealityForge.Tests.SimLab
{
    /// <summary>S2 to S5 with the WorldSpace tracking model, asserting the S3-T09 acceptance criteria.</summary>
    public class SimLabWorldSpaceScenarioTests : SimLabTrackingScenarioTests
    {
        protected override TrackingModel Model => TrackingModel.WorldSpace;
        protected override bool AssertCriteria => true;
    }
}
