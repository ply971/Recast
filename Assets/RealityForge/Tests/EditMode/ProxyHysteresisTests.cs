using NUnit.Framework;
using RealityForge.Core;
using RealityForge.PhysicsProxies;
using RealityForge.WorldModel;

namespace RealityForge.Tests.EditMode
{
    /// <summary>S3-T09 WorldSpace collider policy: create at 0.7, destroy at 0.3 after a minimum lifetime of 1 s.</summary>
    public class ProxyHysteresisTests
    {
        readonly ProxySettings _s = new ProxySettings { Model = TrackingModel.WorldSpace };

        [TestCase(0.69f, false)]
        [TestCase(0.7f, true)]
        [TestCase(0.95f, true)]
        public void ANewProxyNeedsHighExistence(float existence, bool wanted)
        {
            Assert.That(ProxyShape.WantsProxy(existence, false, 0.0, _s), Is.EqualTo(wanted));
        }

        [TestCase(0.5f, true)]
        [TestCase(0.31f, true)]
        [TestCase(0.3f, false)]
        [TestCase(0.1f, false)]
        public void AnExistingProxyStaysUntilExistenceFallsToTheLowThreshold(float existence, bool kept)
        {
            Assert.That(ProxyShape.WantsProxy(existence, true, 5.0, _s), Is.EqualTo(kept));
        }

        [Test]
        public void AYoungProxySurvivesAShortDip()
        {
            Assert.That(ProxyShape.WantsProxy(0.1f, true, 0.5, _s), Is.True);
            Assert.That(ProxyShape.WantsProxy(0.1f, true, 1.1, _s), Is.False);
        }

        [Test]
        public void BetweenTheThresholdsNothingChanges()
        {
            // 0.5 neither creates a missing proxy nor removes an existing one: no flicker around one threshold.
            Assert.That(ProxyShape.WantsProxy(0.5f, false, 0.0, _s), Is.False);
            Assert.That(ProxyShape.WantsProxy(0.5f, true, 5.0, _s), Is.True);
        }

        [Test]
        public void WorldSpaceMarksAProxyUncertainByPositionSigmaNotByDepth()
        {
            var e = new RealWorldObjectEntity { Confidence = 0.95f, DepthQuality = DepthQuality.None, PositionSigma = 0.05f };
            Assert.That(ProxyShape.IsReduced(e, _s), Is.False, "no depth alone is not uncertain");
            e.PositionSigma = 0.12f;
            Assert.That(ProxyShape.IsReduced(e, _s), Is.True);
        }

        [Test]
        public void LegacyStillReducesNoDepthProxies()
        {
            var legacy = new ProxySettings();
            var e = new RealWorldObjectEntity { Confidence = 0.95f, DepthQuality = DepthQuality.None, PositionSigma = 0.01f };
            Assert.That(ProxyShape.IsReduced(e, legacy), Is.True);
        }
    }
}
