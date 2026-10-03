using NUnit.Framework;
using RealityForge.Core;

namespace RealityForge.Tests.EditMode
{
    public class ExistenceModelTests
    {
        const float Pass = 1f / 7f;

        [Test]
        public void ADetectionAddsLogOfDetectionProbabilityTimesScoreOverFalseAlarms()
        {
            var l = ExistenceModel.Match(0f, 0.6f, 0.5f, 0.05f);
            Assert.That(l, Is.EqualTo(UnityEngine.Mathf.Log(0.6f * 0.5f / 0.05f)).Within(1e-4f));
        }

        [Test]
        public void AStrongerDetectionIsStrongerEvidence()
        {
            Assert.That(ExistenceModel.Match(0f, 0.6f, 0.9f, 0.05f), Is.GreaterThan(ExistenceModel.Match(0f, 0.6f, 0.3f, 0.05f)));
        }

        [Test]
        public void AMissWhileFullyVisibleAndCoveredLowersExistence()
        {
            var l = ExistenceModel.Miss(2f, 0.6f, 1f, 1f, Pass, Pass);
            Assert.That(l, Is.EqualTo(2f + UnityEngine.Mathf.Log(0.4f)).Within(1e-4f));
        }

        [TestCase(0f, 1f, TestName = "OutOfView")]
        [TestCase(1f, 0f, TestName = "DetectorDidNotCoverIt")]
        public void AMissTheDetectorCouldNotSeeChangesNothing(float visible, float covered)
        {
            Assert.That(ExistenceModel.Miss(3f, 0.6f, visible, covered, Pass, Pass), Is.EqualTo(3f));
        }

        [Test]
        public void ADetectorThatDidNotRunChangesNothing()
        {
            Assert.That(ExistenceModel.Miss(3f, 0.6f, 1f, 1f, 0f, Pass), Is.EqualTo(3f));
        }

        [Test]
        public void APartlyHiddenObjectLosesExistenceMoreSlowly()
        {
            var hidden = ExistenceModel.Miss(3f, 0.6f, 0.3f, 1f, Pass, Pass);
            var visible = ExistenceModel.Miss(3f, 0.6f, 1f, 1f, Pass, Pass);
            Assert.That(hidden, Is.GreaterThan(visible));
            Assert.That(hidden, Is.LessThan(3f));
        }

        [Test]
        public void EvidenceOfAbsenceGrowsWithTimeLookedNotWithThePassCount()
        {
            // One second looked at as 7 short passes or 2 long ones is the same evidence.
            var many = 4f;
            for (var i = 0; i < 7; i++) many = ExistenceModel.Miss(many, 0.45f, 1f, 1f, 1f / 7f, Pass);
            var few = 4f;
            for (var i = 0; i < 2; i++) few = ExistenceModel.Miss(few, 0.45f, 1f, 1f, 0.5f, Pass);
            Assert.That(few, Is.EqualTo(many).Within(1e-3f));
        }

        [Test]
        public void BeliefIsClampedAtBothEnds()
        {
            var high = 0f;
            for (var i = 0; i < 50; i++) high = ExistenceModel.Match(high, 0.9f, 1f, 0.01f);
            Assert.That(high, Is.EqualTo(ExistenceModel.MaxLogOdds));

            var low = 0f;
            for (var i = 0; i < 200; i++) low = ExistenceModel.Miss(low, 0.9f, 1f, 1f, Pass, Pass);
            Assert.That(low, Is.EqualTo(ExistenceModel.MinLogOdds));
        }

        [Test]
        public void ProbabilityAndLogOddsAreInverse()
        {
            foreach (var p in new[] { 0.1f, 0.3f, 0.5f, 0.7f, 0.95f })
                Assert.That(ExistenceModel.Probability(ExistenceModel.LogOdds(p)), Is.EqualTo(p).Within(1e-4f));
        }
    }
}
