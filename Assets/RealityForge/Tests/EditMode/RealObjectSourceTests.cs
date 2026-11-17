using System.Collections.Generic;
using NUnit.Framework;
using RealityForge.Core;
using RealityForge.WorldModel;
using UnityEngine;

namespace RealityForge.Tests.EditMode
{
    /// <summary>S7-T01: marker cards and tap-to-mark blocks feed the world model without ML.</summary>
    public class RealObjectSourceTests
    {
        sealed class FakeMarkers : IImageMarkerProvider
        {
            public readonly List<MarkerSighting> Cards = new List<MarkerSighting>();

            public void GetMarkers(List<MarkerSighting> results)
            {
                results.Clear();
                results.AddRange(Cards);
            }

            public void Set(string name, Vector3 position, bool tracking = true)
            {
                var card = new MarkerSighting { Name = name, Position = position, Rotation = Quaternion.identity, Size = new Vector2(0.09f, 0.09f), IsTracking = tracking };
                for (var i = 0; i < Cards.Count; i++)
                {
                    if (Cards[i].Name != name) continue;
                    Cards[i] = card;
                    return;
                }

                Cards.Add(card);
            }
        }

        static readonly Plane Desk = new Plane(Vector3.up, Vector3.zero);
        const double Step = 1.0 / 15.0;

        ObjectRegistry _world;
        FakeMarkers _cards;
        MarkerWorldFeeder _feeder;
        ManualObjects _manual;
        int _added;
        int _lost;
        int _moveStarted;
        int _navDirty;
        double _now;

        [SetUp]
        public void SetUp()
        {
            _world = new ObjectRegistry(new WorldSettings { Model = TrackingModel.WorldSpace });
            _cards = new FakeMarkers();
            _feeder = new MarkerWorldFeeder(_world);
            _manual = new ManualObjects(_world);
            _added = _lost = _moveStarted = _navDirty = 0;
            _now = 0;
            _world.ObjectAdded += _ => _added++;
            _world.ObjectLost += _ => _lost++;
            _world.ObjectMoveStarted += _ => _moveStarted++;
            _world.NavigationDirty += _ => _navDirty++;
        }

        void Run(double seconds)
        {
            var end = _now + seconds;
            while (_now < end - 1e-9)
            {
                _now += Step;
                _feeder.Feed(_cards, true, Desk, _now);
                _manual.Feed(Vector3.up, _now);
                _world.Tick(_now);
            }
        }

        static RealWorldObjectEntity Single(IRealityWorld world)
        {
            var list = new List<RealWorldObjectEntity>();
            world.GetObjects(list, ObjectQuery.Active);
            Assert.That(list.Count, Is.EqualTo(1), "active entities");
            return list[0];
        }

        [Test]
        public void CardOnABoxMakesABlockFromTheDeskUpToTheCard()
        {
            var card = new MarkerSighting { Name = "Card A", Position = new Vector3(0.3f, 0.2f, 0.1f), Rotation = Quaternion.identity, Size = new Vector2(0.09f, 0.09f), IsTracking = true };
            Assert.That(MarkerWorldFeeder.TryBlock(card, true, Desk, new MarkerBlockSettings(), out var center, out _, out var extents), Is.True);
            Assert.That(extents.y, Is.EqualTo(0.2f).Within(1e-4f));
            Assert.That(center.y, Is.EqualTo(0.1f).Within(1e-4f));
            Assert.That(center.x, Is.EqualTo(0.3f).Within(1e-4f));
            Assert.That(extents.x, Is.EqualTo(0.14f).Within(1e-4f), "footprint is at least MinFootprint plus the margins");
        }

        [Test]
        public void CardLyingOnTheDeskMakesALowBlockAndNeverGoesBelowTheDesk()
        {
            var s = new MarkerBlockSettings();
            var flat = new MarkerSighting { Name = "Card B", Position = new Vector3(0f, -0.01f, 0f), Rotation = Quaternion.identity, Size = new Vector2(0.09f, 0.09f), IsTracking = true };
            Assert.That(MarkerWorldFeeder.TryBlock(flat, true, Desk, s, out var center, out _, out var extents), Is.True);
            Assert.That(extents.y, Is.EqualTo(s.MinHeight).Within(1e-4f));
            Assert.That(center.y - extents.y * 0.5f, Is.EqualTo(0f).Within(1e-4f), "the block stands on the desk");
        }

        [Test]
        public void TallCardIsClamped()
        {
            var s = new MarkerBlockSettings();
            var high = new MarkerSighting { Name = "Card C", Position = new Vector3(0f, 2f, 0f), Rotation = Quaternion.identity, Size = new Vector2(0.09f, 0.09f), IsTracking = true };
            Assert.That(MarkerWorldFeeder.TryBlock(high, true, Desk, s, out _, out _, out var extents), Is.True);
            Assert.That(extents.y, Is.EqualTo(s.MaxHeight).Within(1e-4f));
        }

        [Test]
        public void TrackedCardBecomesAConfirmedEntityWithinHalfASecond()
        {
            _cards.Set("Card A", new Vector3(0.2f, 0.15f, 0f));
            Run(0.5);
            Assert.That(_added, Is.EqualTo(1));
            var e = Single(_world);
            Assert.That(e.Label, Is.EqualTo("Card A"));
            Assert.That(e.TrackId, Is.GreaterThanOrEqualTo(MarkerWorldFeeder.TrackIdBase));
            Assert.That(e.Extents.y, Is.EqualTo(0.15f).Within(0.01f));
        }

        [Test]
        public void CardOutOfViewKeepsItsBlockForMinutes()
        {
            _cards.Set("Card A", new Vector3(0.2f, 0.15f, 0f));
            Run(0.5);
            var position = Single(_world).Position;
            _cards.Set("Card A", new Vector3(5f, 5f, 5f), tracking: false);
            Run(120);
            var e = Single(_world);
            Assert.That(_lost, Is.Zero);
            Assert.That(e.State, Is.Not.EqualTo(ObjectState.Dormant));
            Assert.That(Vector3.Distance(e.Position, position), Is.LessThan(0.01f), "an untracked card's guessed pose is ignored");
        }

        [Test]
        public void MovingACardMovesTheEntityAndMarksNavigationDirty()
        {
            _cards.Set("Card A", new Vector3(0f, 0.1f, 0f));
            Run(1);
            var dirtyBefore = _navDirty;
            for (var i = 1; i <= 15; i++)
            {
                _cards.Set("Card A", new Vector3(0.02f * i, 0.1f, 0f));
                Run(Step);
            }

            Run(1);
            Assert.That(_moveStarted, Is.GreaterThanOrEqualTo(1));
            Assert.That(_navDirty, Is.GreaterThan(dirtyBefore));
            Assert.That(Single(_world).Position.x, Is.EqualTo(0.3f).Within(0.02f));
        }

        [Test]
        public void TwoCardsGetTheirOwnEntities()
        {
            _cards.Set("Card A", new Vector3(0f, 0.1f, 0f));
            _cards.Set("Card B", new Vector3(0.4f, 0.1f, 0f));
            Run(0.5);
            Assert.That(_added, Is.EqualTo(2));
            Assert.That(_feeder.KnownCount, Is.EqualTo(2));
        }

        [Test]
        public void MarkedBlockAppearsMovesAndIsRemoved()
        {
            var id = _manual.Add(new Vector3(0.1f, 0f, 0.1f), ManualObjects.DefaultSize);
            Run(0.5);
            Assert.That(_added, Is.EqualTo(1));
            var e = Single(_world);
            Assert.That(e.TrackId, Is.EqualTo(ManualObjects.TrackIdOf(id)));
            Assert.That(e.Position.y, Is.EqualTo(ManualObjects.DefaultSize.y * 0.5f).Within(1e-3f), "the block stands on the desk");

            var dirtyBefore = _navDirty;
            Assert.That(_manual.Move(id, new Vector3(0.4f, 0f, 0.1f)), Is.True);
            Run(1.5);
            Assert.That(Single(_world).Position.x, Is.EqualTo(0.4f).Within(0.02f));
            Assert.That(_navDirty, Is.GreaterThan(dirtyBefore));

            Assert.That(_manual.Remove(id), Is.True);
            Run(Step);
            Assert.That(_lost, Is.EqualTo(1));
            var active = new List<RealWorldObjectEntity>();
            _world.GetObjects(active, ObjectQuery.Active);
            Assert.That(active, Is.Empty);
        }

        [Test]
        public void CardAndMarkedBlocksAreObstaclesAndCoverWithoutAClassMap()
        {
            // S7-T05: without these tags navigation ignored the blocks and the robot walked through them.
            _cards.Set("Card A", new Vector3(0f, 0.1f, 0f));
            _manual.Add(new Vector3(0.4f, 0f, 0f), ManualObjects.DefaultSize);
            Run(0.5);
            var active = new List<RealWorldObjectEntity>();
            _world.GetObjects(active, ObjectQuery.Active);
            Assert.That(active.Count, Is.EqualTo(2));
            foreach (var e in active)
            {
                Assert.That(e.ClassId, Is.GreaterThanOrEqualTo(ObjectRegistry.PlayerBlockClassIdMin));
                Assert.That(e.HasTag("obstacle") && e.HasTag("cover"), Is.True, e.Label + " tags");
            }
        }

        [Test]
        public void MarkedBlockSizeIsClamped()
        {
            var id = _manual.Add(Vector3.zero, new Vector3(5f, 0.001f, -0.2f));
            Assert.That(_manual.TryGet(id, out var b), Is.True);
            Assert.That(b.Size, Is.EqualTo(new Vector3(ManualObjects.MaxSide, ManualObjects.MinSide, 0.2f)));
        }

        [Test]
        public void ClearRemovesEveryMarkedBlock()
        {
            _manual.Add(new Vector3(0f, 0f, 0f), ManualObjects.DefaultSize);
            _manual.Add(new Vector3(0.5f, 0f, 0f), ManualObjects.DefaultSize);
            Run(0.5);
            Assert.That(_added, Is.EqualTo(2));
            _manual.Clear();
            Run(Step);
            Assert.That(_lost, Is.EqualTo(2));
            Assert.That(_manual.Blocks, Is.Empty);
        }
    }
}
