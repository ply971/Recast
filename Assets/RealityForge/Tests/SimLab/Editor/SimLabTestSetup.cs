using RealityForge.SimLab.Editor;
using UnityEngine.TestTools;

namespace RealityForge.Tests.SimLab.Editor
{
    /// <summary>
    /// Points XR Simulation at the test room before SimLab tests enter Play mode, and restores the previous environment
    /// after the run. Does nothing when the models are not installed; the tests then report themselves ignored.
    /// </summary>
    public sealed class SimLabTestSetup : IPrebuildSetup, IPostBuildCleanup
    {
        public void Setup()
        {
            if (TestRoomGenerator.ModelsInstalled) SimLabPlay.UseTestRoom();
        }

        public void Cleanup() => SimLabPlay.RestoreEnvironment();
    }
}
