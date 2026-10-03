using RealityForge.Core;

namespace RealityForge.Tests.SimLab
{
    /// <summary>S2 to S5 with the original tracking model. Reports the numbers WorldSpace is compared against.</summary>
    public class SimLabLegacyScenarioTests : SimLabTrackingScenarioTests
    {
        protected override TrackingModel Model => TrackingModel.Legacy;
        protected override bool AssertCriteria => false;
    }
}
