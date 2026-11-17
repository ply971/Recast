using NUnit.Framework;
using RealityForge.Core;
using UnityEngine;

namespace RealityForge.Tests.EditMode
{
    public class DeskPlaneRuleTests
    {
        const float Camera = 1.3f;

        /// <summary>Planes as (height, area) pairs.</summary>
        static int Choose(params (float height, float area)[] planes)
        {
            var shapes = new Vector2[planes.Length];
            for (var i = 0; i < planes.Length; i++) shapes[i] = new Vector2(planes[i].height, planes[i].area);
            return DeskPlaneRule.Choose(shapes, Camera);
        }

        [Test]
        public void TheDeskWinsOverALargerFloor()
        {
            // The SimLab room: desk top at 0.83 m (0.78 m^2), floor at 0 m (1.35 m^2), seen in either order.
            Assert.That(Choose((0.83f, 0.78f), (0f, 1.35f)), Is.EqualTo(0));
            Assert.That(Choose((0f, 1.35f), (0.83f, 0.78f)), Is.EqualTo(1));
        }

        [Test]
        public void ALaptopDeckOnTheDeskIsNotTheDesk()
        {
            // Planes logged in the SimLab room: a laptop's keyboard deck (0.30 m^2 at 0.90 m) sits above the desk.
            Assert.That(Choose((0.90f, 0.30f), (0.83f, 0.78f), (0f, 0.28f), (0f, 0.04f)), Is.EqualTo(1));
        }

        [Test]
        public void ADeskSeenWithoutTheFloorIsStillTheDesk()
        {
            Assert.That(Choose((0.83f, 0.78f), (0.90f, 0.30f)), Is.EqualTo(0));
        }

        [Test]
        public void APlaneAtCameraHeightIsNotADesk()
        {
            // A shelf level with the phone is not where the player plays.
            Assert.That(Choose((0f, 2f), (1.25f, 0.9f), (0.8f, 0.4f)), Is.EqualTo(2));
        }

        [Test]
        public void WithOnlyTheFloorTheFloorIsUsed()
        {
            Assert.That(Choose((0f, 2f)), Is.EqualTo(0));
            Assert.That(Choose((0f, 2f), (0.4f, 0.05f)), Is.EqualTo(0), "a small box top is not a desk");
        }

        [Test]
        public void NoPlanesGiveNoDesk()
        {
            Assert.That(Choose(), Is.EqualTo(-1));
        }

        static int Ground(params (float height, float area)[] planes)
        {
            var shapes = new Vector2[planes.Length];
            for (var i = 0; i < planes.Length; i++) shapes[i] = new Vector2(planes[i].height, planes[i].area);
            return DeskPlaneRule.ChooseGround(shapes);
        }

        [Test]
        public void GroundModeTakesTheFloorOverALargerTableOrBench()
        {
            // S7-T06: in Ground mode the floor wins even when a table top is the biggest plane seen so far.
            Assert.That(Ground((0.75f, 1.5f), (0f, 0.9f)), Is.EqualTo(1));
            Assert.That(Ground((0f, 0.9f), (0.45f, 2f)), Is.EqualTo(0), "a bench is not the ground");
        }

        [Test]
        public void GroundModeTakesTheLargestPatchOfAnUnevenLawn()
        {
            // Lawn patches a few centimeters apart are the same ground; the biggest one is used.
            Assert.That(Ground((0f, 0.4f), (0.06f, 3f), (0.8f, 5f)), Is.EqualTo(1));
        }

        [Test]
        public void GroundModeIgnoresASmallLowPatch()
        {
            // A 10 cm by 10 cm patch below the real ground (a drain cover) is too small to define the ground.
            Assert.That(Ground((-0.3f, 0.01f), (0f, 2f)), Is.EqualTo(1));
        }

        [Test]
        public void GroundModeWithoutABigPlaneUsesTheLargestAndNoneGivesNone()
        {
            Assert.That(Ground((0f, 0.1f), (0.5f, 0.2f)), Is.EqualTo(1));
            Assert.That(Ground(), Is.EqualTo(-1));
        }

        [Test]
        public void PlaySpaceScalesHintDistancesAndWords()
        {
            var before = PlaySpace.Area;
            try
            {
                PlaySpace.Area = PlayArea.Desk;
                Assert.That(PlaySpace.Surface, Is.EqualTo("desk"));
                Assert.That(PlaySpace.Centimeters(0.05f), Is.EqualTo("5"));
                PlaySpace.Area = PlayArea.Ground;
                Assert.That(PlaySpace.Surface, Is.EqualTo("ground"));
                Assert.That(PlaySpace.Centimeters(0.05f), Is.EqualTo("20"));
                Assert.That(PlaySpace.RealMetersPerUnit(PlayArea.Ground), Is.EqualTo(4f));
            }
            finally
            {
                PlaySpace.Area = before;
            }
        }
    }
}
