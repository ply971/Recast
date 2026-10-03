using System.Collections.Generic;
using NUnit.Framework;
using RealityForge.Core;
using RealityForge.Perception;
using RealityForge.WorldModel;
using UnityEngine;

namespace RealityForge.Tests.EditMode
{
    /// <summary>
    /// S3-T09 WorldSpace rules in the world model and fusion (ARCHITECTURE.md sections 6 to 8): confidence is the
    /// existence probability, missing depth widens uncertainty and never lowers existence, an unseen entity goes
    /// Dormant and keeps its proxy, and only the long timeout loses it on time alone.
    /// </summary>
    public class WorldModelExistenceTests
    {
        const int Cup = 1;
        static readonly Vector3 Small = new Vector3(0.08f, 0.10f, 0.08f);

        ObjectRegistry _world;
        WorldSettings _settings;
        readonly List<RealWorldObjectEntity> _results = new List<RealWorldObjectEntity>();

        [SetUp]
        public void SetUp()
        {
            _settings = new WorldSettings { Model = TrackingModel.WorldSpace };
            _world = new ObjectRegistry(_settings, null);
        }

        static ObjectObservation3D Obs(float existenceLogOdds, float legacyConfidence = 0.2f) => new ObjectObservation3D
        {
            TrackId = 7,
            ClassId = Cup,
            Label = "cup",
            Position = Vector3.zero,
            Orientation = Quaternion.identity,
            Extents = Small,
            Confidence3D = legacyConfidence,
            ExistenceLogOdds = existenceLogOdds,
            PositionSigma = 0.08f,
            SizeSigma = 0.3f,
        };

        RealWorldObjectEntity Confirmed()
        {
            _world.Apply(Obs(5f), 0.0);
            var e = _world.Apply(Obs(5f), 0.1);
            Assert.That(e.IsActive, "Setup: confirmed entity.");
            return e;
        }

        [Test]
        public void ConfidenceIsTheExistenceProbabilityNotTheReducedLegacyValue()
        {
            var e = Confirmed();
            Assert.That(e.Confidence, Is.EqualTo(ExistenceModel.Probability(5f)).Within(1e-5f));
            Assert.That(e.PositionSigma, Is.EqualTo(0.08f));
            Assert.That(e.SizeSigma, Is.EqualTo(0.3f));
        }

        [Test]
        public void ExistenceFromTheTrackReachesTheEntityBetweenObservations()
        {
            var e = Confirmed();
            _world.SetExistence(7, -1f);
            Assert.That(e.ExistenceLogOdds, Is.EqualTo(-1f));
            Assert.That(e.Confidence, Is.EqualTo(ExistenceModel.Probability(-1f)).Within(1e-5f));
        }

        [Test]
        public void AnEntityUnseenForTenSecondsIsDormantKeepsItsProxyAndComesBackWithItsId()
        {
            var e = Confirmed();
            var id = e.StableId;
            _world.Tick(5.0);
            Assert.That(e.State, Is.Not.EqualTo(ObjectState.Lost), "the legacy 4 s stale rule does not apply");
            _world.Tick(10.5);
            Assert.That(e.State, Is.EqualTo(ObjectState.Dormant));

            _world.GetObjects(_results, ObjectQuery.Active);
            Assert.That(_results, Has.Member(e), "Dormant counts as active, so proxies and games keep it");

            var back = _world.Apply(Obs(5f), 11.0);
            Assert.That(back.StableId, Is.EqualTo(id));
            Assert.That(back.State, Is.EqualTo(ObjectState.TrackedStatic));
        }

        [Test]
        public void ANewTrackNearADormantEntityTakesItsIdAndTheOldTrackLetsGo()
        {
            var e = Confirmed();
            var id = e.StableId;
            _world.Tick(10.5);
            Assert.That(e.State, Is.EqualTo(ObjectState.Dormant));

            var fresh = Obs(4f);
            fresh.TrackId = 9;
            fresh.Position = new Vector3(0.1f, 0f, 0f);
            var back = _world.Apply(fresh, 11.0);
            Assert.That(back, Is.SameAs(e));
            Assert.That(back.StableId, Is.EqualTo(id));
            Assert.That(back.TrackId, Is.EqualTo(9));
            Assert.That(back.IsActive && back.State != ObjectState.Dormant);

            _world.SetExistence(7, -3f);
            Assert.That(back.ExistenceLogOdds, Is.EqualTo(4f), "the old track no longer reaches the entity");
        }

        [Test]
        public void AnEntityStillBeingObservedIsNotTakenOver()
        {
            var e = Confirmed();
            var other = Obs(4f);
            other.TrackId = 9;
            other.Position = new Vector3(0.1f, 0f, 0f);
            _world.Apply(other, 0.2);
            var second = _world.Apply(other, 0.3);
            Assert.That(second, Is.Not.SameAs(e), "two cups side by side keep two entities");
        }

        [Test]
        public void LegacyDoesNotHandAnOccludedEntityToANewTrack()
        {
            _settings.Model = TrackingModel.Legacy;
            var e = Confirmed();
            _world.MarkOccluded(7, 0.2);
            var fresh = Obs(4f);
            fresh.TrackId = 9;
            _world.Apply(fresh, 1.5);
            var second = _world.Apply(fresh, 1.6);
            Assert.That(second, Is.Not.SameAs(e));
        }

        [Test]
        public void TheLongUnseenTimeoutLosesTheEntity()
        {
            var e = Confirmed();
            _world.Tick(30.0);
            Assert.That(e.State, Is.EqualTo(ObjectState.Dormant));
            _world.Tick(_settings.LongUnseenSeconds + 0.5);
            Assert.That(e.State, Is.EqualTo(ObjectState.Lost));
        }

        [Test]
        public void LegacyStillLosesAnUnseenEntityAfterTheStaleTime()
        {
            _settings.Model = TrackingModel.Legacy;
            var e = Confirmed();
            _world.Tick(_settings.StaleSeconds + 0.5);
            Assert.That(e.State, Is.EqualTo(ObjectState.Lost));
            Assert.That(e.Confidence, Is.Not.EqualTo(ExistenceModel.Probability(5f)), "Legacy keeps its own confidence");
        }

        [Test]
        public void FusionWithoutDepthWidensUncertaintyAndKeepsExistence()
        {
            var poses = new PoseHistory(8);
            poses.Record(1.0, new Vector3(0, 1, 0), Quaternion.Euler(45, 0, 0));
            var fusion = new DepthFusion(new PinholeProjector(poses, 60f, 4f / 3f), null);
            var track = new TrackedObject2D
            {
                TrackId = 3,
                ClassId = Cup,
                Label = "cup",
                State = TrackState.Tracked,
                Box = new Rect(0.45f, 0.42f, 0.1f, 0.15f),
                Confidence = 0.8f,
                ExistenceLogOdds = 4f,
            };

            Assert.That(fusion.TryFuse(track, 1.0, new Plane(Vector3.up, Vector3.zero), out var o), Is.True);
            Assert.That(o.UsedDepth, Is.False);
            Assert.That(o.ExistenceLogOdds, Is.EqualTo(4f), "existence passes through untouched");
            var settings = new FusionSettings();
            Assert.That(o.PositionSigma, Is.GreaterThanOrEqualTo(settings.NoDepthSigmaBase));
            Assert.That(o.PositionSigma, Is.GreaterThan(settings.LowSigma), "no depth is less certain than any depth");
            Assert.That(o.SizeSigma, Is.EqualTo(settings.NoDepthSizeSigma));
        }
    }
}
