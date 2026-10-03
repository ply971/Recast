using NUnit.Framework;
using RealityForge.Core;

namespace RealityForge.Tests.EditMode
{
    public class DeskPlaneRuleTests
    {
        const float Camera = 1.4f;

        /// <summary>Runs the rule over planes given as (height, area) pairs and returns the chosen index.</summary>
        static int Choose(params (float height, float area)[] planes)
        {
            var best = -1;
            for (var i = 0; i < planes.Length; i++)
            {
                var hasBest = best >= 0;
                var b = hasBest ? planes[best] : default;
                if (DeskPlaneRule.IsBetter(planes[i].height, planes[i].area, hasBest, b.height, b.area, Camera)) best = i;
            }

            return best;
        }

        [Test]
        public void TheDeskWinsOverALargerFloor()
        {
            // The SimLab room: desk top at 0.83 m (0.84 m^2), floor at 0 m (1.35 m^2), seen in either order.
            Assert.That(Choose((0.83f, 0.84f), (0f, 1.35f)), Is.EqualTo(0));
            Assert.That(Choose((0f, 1.35f), (0.83f, 0.84f)), Is.EqualTo(1));
        }

        [Test]
        public void SmallPlanesOnTopOfTheDeskDoNotCount()
        {
            // A book's top (0.04 m^2) is higher than the desk but too small to be one.
            Assert.That(Choose((0.83f, 0.84f), (0.87f, 0.04f)), Is.EqualTo(0));
        }

        [Test]
        public void PlanesAtTheSameLevelPreferTheLargerOne()
        {
            Assert.That(Choose((0.83f, 0.30f), (0.85f, 0.60f)), Is.EqualTo(1));
        }

        [Test]
        public void APlaneAtCameraHeightIsNotADesk()
        {
            // A shelf level with the phone is not where the player plays.
            Assert.That(Choose((1.35f, 0.5f), (0.8f, 0.4f)), Is.EqualTo(1));
        }

        [Test]
        public void WithoutAQualifyingPlaneTheLargestIsUsedAsBefore()
        {
            Assert.That(Choose((0.9f, 0.05f), (0f, 0.10f)), Is.EqualTo(1));
            Assert.That(Choose((0f, 2f)), Is.EqualTo(0));
        }
    }
}
