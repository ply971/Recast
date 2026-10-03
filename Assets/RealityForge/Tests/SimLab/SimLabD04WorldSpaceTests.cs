using RealityForge.Core;

namespace RealityForge.Tests.SimLab
{
    /// <summary>
    /// D04 with the WorldSpace tracking model. Its confidence collapse is fixed (SimLab S3, S4 and S5 assert that), but
    /// the D04 move puts the cup in front of the bottle, where the detector reports it only intermittently and the
    /// bottle's track can take its detections. Those checks stay reported, owned by S3-T10.
    /// </summary>
    public class SimLabD04WorldSpaceTests : SimLabD04Tests
    {
        protected override TrackingModel Model => TrackingModel.WorldSpace;

        protected override string KnownIssue =>
            "cup in front of the bottle after the move: intermittent cup detections and the bottle track taking them; S3-T10 association, then a detector recall check";
    }
}
