using System.Collections.Generic;
using NUnit.Framework;
using RealityForge.Gameplay.TinyWorld;
using UnityEngine;

namespace RealityForge.Tests.EditMode
{
    /// <summary>S7-T02: Tiny World level rules: pickup placement, collection, routing order and stars.</summary>
    public class TinyWorldLevelTests
    {
        static readonly Vector3 Robot = new Vector3(-0.4f, 0f, 0f);
        static readonly Vector3 Flag = new Vector3(0.4f, 0f, 0f);

        [Test]
        public void PickupsGoBetweenRobotAndFlagOnAlternatingSides()
        {
            var level = new TinyWorldLevel();
            level.Begin(Robot, Flag, _ => true);
            Assert.That(level.Phase, Is.EqualTo(TinyWorldPhase.Playing));
            Assert.That(level.PickupTotal, Is.EqualTo(3));
            Assert.That(level.Pickups[0].x, Is.EqualTo(-0.2f).Within(1e-4f));
            Assert.That(level.Pickups[1].x, Is.EqualTo(0f).Within(1e-4f));
            Assert.That(level.Pickups[2].x, Is.EqualTo(0.2f).Within(1e-4f));
            Assert.That(Mathf.Sign(level.Pickups[0].z), Is.Not.EqualTo(Mathf.Sign(level.Pickups[1].z)));
            Assert.That(Mathf.Abs(level.Pickups[0].z), Is.EqualTo(level.Rules.PickupSideOffset).Within(1e-4f));
        }

        [Test]
        public void ABlockedPickupMovesToTheOtherSideThenTheLineThenIsDropped()
        {
            var level = new TinyWorldLevel();
            var first = true;

            // Everything off the line is blocked: every pickup lands on the line.
            level.Begin(Robot, Flag, p => Mathf.Abs(p.z) < 1e-3f);
            Assert.That(level.PickupTotal, Is.EqualTo(3));
            foreach (var p in level.Pickups) Assert.That(p.z, Is.EqualTo(0f).Within(1e-4f));

            // Only the very first candidate point is free: one pickup, the others are dropped.
            level.Begin(Robot, Flag, p =>
            {
                if (!first) return false;
                first = false;
                return true;
            });
            Assert.That(level.PickupTotal, Is.EqualTo(1));
        }

        [Test]
        public void TheRobotCollectsAPickupWithinTheRadiusOnlyOnce()
        {
            var level = new TinyWorldLevel();
            var events = new List<int>();
            level.PickupCollected += events.Add;
            level.Begin(Robot, Flag, _ => true);
            var target = level.Pickups[1];

            Assert.That(level.Tick(0.1f, target + new Vector3(0.2f, 0f, 0f)), Is.EqualTo(-1), "too far");
            Assert.That(level.Tick(0.1f, target + new Vector3(0.03f, 0.05f, 0f)), Is.EqualTo(1), "height does not matter");
            Assert.That(level.Tick(0.1f, target), Is.EqualTo(-1), "already collected");
            Assert.That(level.Collect(1), Is.False);
            Assert.That(level.Collected, Is.EqualTo(1));
            Assert.That(events, Is.EqualTo(new[] { 1 }));
            Assert.That(level.Elapsed, Is.EqualTo(0.3f).Within(1e-4f));
        }

        [Test]
        public void NextPickupIsTheNearestLeft()
        {
            var level = new TinyWorldLevel();
            level.Begin(Robot, Flag, _ => true);
            Assert.That(level.NextPickup(Robot), Is.EqualTo(0));
            level.Collect(0);
            Assert.That(level.NextPickup(level.Pickups[0]), Is.EqualTo(1));
            level.Collect(1);
            level.Collect(2);
            Assert.That(level.AllCollected, Is.True);
            Assert.That(level.NextPickup(Robot), Is.EqualTo(-1));
        }

        [Test]
        public void StarsForFinishingEveryPickupAndPar()
        {
            Assert.That(TinyWorldLevel.StarsFor(30f, 3, 3, 90f), Is.EqualTo(3));
            Assert.That(TinyWorldLevel.StarsFor(120f, 3, 3, 90f), Is.EqualTo(2));
            Assert.That(TinyWorldLevel.StarsFor(30f, 2, 3, 90f), Is.EqualTo(2));
            Assert.That(TinyWorldLevel.StarsFor(120f, 0, 3, 90f), Is.EqualTo(1));
        }

        [Test]
        public void ReachingTheFlagFinishesOnceAndStopsTheClock()
        {
            var level = new TinyWorldLevel();
            var finished = 0;
            level.Finished += () => finished++;
            level.Begin(Robot, Flag, _ => true);
            level.Tick(10f, new Vector3(5f, 0f, 5f));
            level.ReachFlag();
            level.ReachFlag();
            level.Tick(10f, level.Pickups[0]);
            Assert.That(finished, Is.EqualTo(1));
            Assert.That(level.Phase, Is.EqualTo(TinyWorldPhase.Finished));
            Assert.That(level.Elapsed, Is.EqualTo(10f).Within(1e-4f));
            Assert.That(level.Stars, Is.EqualTo(2), "finished under par but no energy");
        }

        [Test]
        public void TimeFormat()
        {
            Assert.That(TinyWorldLevel.FormatTime(0f), Is.EqualTo("0:00"));
            Assert.That(TinyWorldLevel.FormatTime(75.9f), Is.EqualTo("1:15"));
        }
    }
}
