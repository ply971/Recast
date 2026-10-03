using System.Collections.Generic;
using NUnit.Framework;
using RealityForge.Core;
using RealityForge.PhysicsProxies;
using RealityForge.WorldModel;
using UnityEngine;

namespace RealityForge.Tests.EditMode
{
    /// <summary>S3-T04: binding virtual content to real entities. Offset math, lifecycle policies and leak checks.</summary>
    public class BindingTests
    {
        const int Book = 73;

        ObjectRegistry _world;
        BindingService _service;
        readonly List<GameObject> _objects = new List<GameObject>();
        readonly List<string> _events = new List<string>();
        double _now;

        [SetUp]
        public void SetUp()
        {
            _world = new ObjectRegistry();
            _service = new BindingService(_world);
            _service.AnchorUnreliable += b => _events.Add("unreliable " + b.EntityId);
            _service.AnchorRecovered += b => _events.Add("recovered " + b.EntityId);
            _service.BindingEnded += (b, r) => _events.Add("ended " + b.EntityId + " " + r);
            _now = 0;
            _events.Clear();
        }

        [TearDown]
        public void TearDown()
        {
            _service.Dispose();
            foreach (var go in _objects)
                if (go != null) Object.DestroyImmediate(go);
            _objects.Clear();
        }

        static ObjectObservation3D Obs(int track, Vector3 position, Quaternion rotation) => new ObjectObservation3D
        {
            TrackId = track,
            ClassId = Book,
            Label = "book",
            Position = position,
            Orientation = rotation,
            Extents = new Vector3(0.2f, 0.04f, 0.15f),
            Confidence3D = 0.9f,
            DepthQuality = DepthQuality.Good,
            UsedDepth = true,
            ValidDepthSamples = 50,
        };

        RealWorldObjectEntity Place(int track, Vector3 position) => Place(track, position, Quaternion.identity);

        RealWorldObjectEntity Place(int track, Vector3 position, Quaternion rotation)
        {
            RealWorldObjectEntity e = null;
            for (var i = 0; i < 6; i++)
            {
                _now += 0.1;
                e = _world.Apply(Obs(track, position, rotation), _now);
            }

            return e;
        }

        /// <summary>Moves the object the way a hand does, then lets it settle.</summary>
        void Move(int track, Vector3 from, Vector3 to, int steps = 12)
        {
            for (var i = 1; i <= steps; i++)
            {
                _now += 0.1;
                _world.Apply(Obs(track, Vector3.Lerp(from, to, i / (float)steps), Quaternion.identity), _now);
                _service.Update();
            }

            for (var i = 0; i < 15; i++)
            {
                _now += 0.1;
                _world.Apply(Obs(track, to, Quaternion.identity), _now);
                _service.Update();
            }
        }

        Transform Content(Vector3 position)
        {
            var go = new GameObject("Tower");
            go.transform.position = position;
            _objects.Add(go);
            return go.transform;
        }

        // ---- Offset math ----

        [Test]
        public void PositionOnlyKeepsTheWorldOffsetAndTheContentsOwnHeading()
        {
            var heading = Quaternion.Euler(0, 30, 0);
            BindingMath.Capture(new Vector3(1, 0, 0), Quaternion.Euler(0, 90, 0), new Vector3(1, 0.2f, 0.1f), heading, BindingOffsetMode.PositionOnly, out var lp, out var lr);
            BindingMath.Resolve(new Vector3(2, 0, 0), Quaternion.Euler(0, 180, 0), lp, lr, BindingOffsetMode.PositionOnly, out var p, out var r);

            Assert.That(Vector3.Distance(new Vector3(2, 0.2f, 0.1f), p), Is.LessThan(1e-5f));
            Assert.That(Quaternion.Angle(heading, r), Is.LessThan(0.01f));
        }

        [Test]
        public void PositionAndRotationTurnsTheOffsetWithTheObject()
        {
            BindingMath.Capture(Vector3.zero, Quaternion.identity, new Vector3(0.1f, 0.05f, 0f), Quaternion.identity, BindingOffsetMode.PositionAndRotation, out var lp, out var lr);
            BindingMath.Resolve(Vector3.zero, Quaternion.Euler(0, 90, 0), lp, lr, BindingOffsetMode.PositionAndRotation, out var p, out var r);

            Assert.That(Vector3.Distance(new Vector3(0f, 0.05f, -0.1f), p), Is.LessThan(1e-5f));
            Assert.That(Quaternion.Angle(Quaternion.Euler(0, 90, 0), r), Is.LessThan(0.01f));
        }

        [Test]
        public void CaptureThenResolveAtTheSameAnchorIsTheIdentity()
        {
            var anchorP = new Vector3(0.3f, 0.7f, -0.2f);
            var anchorR = Quaternion.Euler(10, 50, -20);
            var targetP = new Vector3(0.5f, 0.9f, 0.1f);
            var targetR = Quaternion.Euler(-5, 120, 15);
            foreach (var mode in new[] { BindingOffsetMode.PositionOnly, BindingOffsetMode.PositionAndRotation })
            {
                BindingMath.Capture(anchorP, anchorR, targetP, targetR, mode, out var lp, out var lr);
                BindingMath.Resolve(anchorP, anchorR, lp, lr, mode, out var p, out var r);
                Assert.That(Vector3.Distance(targetP, p), Is.LessThan(1e-5f), mode.ToString());
                Assert.That(Quaternion.Angle(targetR, r), Is.LessThan(0.01f), mode.ToString());
            }
        }

        // ---- Binding lifecycle ----

        [TestCase(LossPolicy.Freeze, true, true)]
        [TestCase(LossPolicy.Hide, true, false)]
        [TestCase(LossPolicy.Detach, false, true)]
        public void BindingAnAlreadyLostEntityAppliesThePolicyImmediately(LossPolicy policy, bool active, bool visible)
        {
            var book = Place(1, Vector3.zero);
            _world.MarkLost(1, _now + 0.1);
            var target = Content(Vector3.up);
            var binding = _service.BindVirtualToReal(book.StableId, target, new BindingOptions { OnLoss = policy });
            Assert.AreEqual(active, binding.IsActive);
            Assert.AreEqual(visible, target.gameObject.activeSelf);
            Assert.IsFalse(binding.IsReliable);
            Assert.AreEqual(active ? 1 : 0, _service.Count);
        }

        [Test]
        public void BoundContentFollowsTheObjectAndKeepsItsOffset()
        {
            var book = Place(1, Vector3.zero);
            var tower = Content(new Vector3(0f, 0.1f, 0f));
            var binding = _service.BindVirtualToReal(book.StableId, tower, BindingOptions.Default);
            Assert.IsNotNull(binding);

            Move(1, Vector3.zero, new Vector3(0.4f, 0f, 0f));

            Assert.AreEqual(book.Position.x, tower.position.x, 1e-4f);
            Assert.AreEqual(book.Position.y + 0.1f, tower.position.y, 1e-4f);
            Assert.AreEqual(0.4f, tower.position.x, 0.02f);
        }

        [Test]
        public void BindingAnUnknownEntityReturnsNull()
        {
            Assert.IsNull(_service.BindVirtualToReal(999, Content(Vector3.zero), BindingOptions.Default));
            Assert.IsNull(_service.BindVirtualToReal(1, null, BindingOptions.Default));
            Assert.AreEqual(0, _service.Count);
        }

        [Test]
        public void BindingTheSameContentTwiceReplacesInsteadOfDuplicating()
        {
            var a = Place(1, Vector3.zero);
            var b = Place(2, new Vector3(1f, 0f, 0f));
            var tower = Content(new Vector3(0f, 0.1f, 0f));

            _service.BindVirtualToReal(a.StableId, tower, BindingOptions.Default);
            _service.BindVirtualToReal(a.StableId, tower, BindingOptions.Default);
            Assert.AreEqual(1, _service.Count);

            _service.BindVirtualToReal(b.StableId, tower, BindingOptions.Default);
            Assert.AreEqual(1, _service.Count);
            Assert.IsTrue(_service.TryGet(tower, out var binding));
            Assert.AreEqual(b.StableId, binding.EntityId);
        }

        [Test]
        public void ShortOcclusionFreezesThenResumesWithoutDuplicates()
        {
            var book = Place(1, Vector3.zero);
            var tower = Content(new Vector3(0f, 0.1f, 0f));
            _service.BindVirtualToReal(book.StableId, tower, BindingOptions.Default);

            _world.MarkOccluded(1, _now + 0.1);
            var frozen = tower.position;
            _service.Update();
            Assert.AreEqual(frozen, tower.position);
            Assert.IsFalse(_service.TryGet(tower, out var b1) && b1.IsReliable);
            CollectionAssert.Contains(_events, "unreliable " + book.StableId);

            _now += 0.5;
            Move(1, Vector3.zero, new Vector3(0.2f, 0f, 0f));

            Assert.AreEqual(1, _service.Count, "No duplicate after the occlusion.");
            Assert.IsTrue(_service.TryGet(tower, out var b2) && b2.IsReliable);
            CollectionAssert.Contains(_events, "recovered " + book.StableId);
            Assert.AreEqual(0.2f, tower.position.x, 0.02f);
        }

        [Test]
        public void UnreliableAndRecoveredFireOncePerEpisode()
        {
            var book = Place(1, Vector3.zero);
            _service.BindVirtualToReal(book.StableId, Content(Vector3.up * 0.1f), BindingOptions.Default);

            _world.MarkOccluded(1, _now + 0.1);
            _world.MarkLost(1, _now + 1.5);
            _now += 2.0;
            Place(1, Vector3.zero);

            Assert.AreEqual(1, _events.FindAll(e => e.StartsWith("unreliable")).Count);
            Assert.AreEqual(1, _events.FindAll(e => e.StartsWith("recovered")).Count);
        }

        [Test]
        public void FreezePolicyKeepsTheContentThroughALossAndFollowsAgainOnReturn()
        {
            var book = Place(1, Vector3.zero);
            var tower = Content(new Vector3(0f, 0.1f, 0f));
            _service.BindVirtualToReal(book.StableId, tower, new BindingOptions { OnLoss = LossPolicy.Freeze });

            _world.MarkLost(1, _now + 1.5);
            Assert.IsTrue(tower.gameObject.activeSelf);
            Assert.AreEqual(1, _service.Count);

            _now += 2.0;
            Place(5, new Vector3(0.05f, 0f, 0f));
            _service.Update();

            Assert.IsTrue(_service.TryGet(tower, out var binding) && binding.IsReliable);
            Assert.AreEqual(book.StableId, binding.EntityId, "The world gave the same book its old ID back.");
        }

        [Test]
        public void HidePolicyHidesOnLossAndShowsAgainOnReturn()
        {
            var book = Place(1, Vector3.zero);
            var tower = Content(new Vector3(0f, 0.1f, 0f));
            _service.BindVirtualToReal(book.StableId, tower, new BindingOptions { OnLoss = LossPolicy.Hide });

            _world.MarkOccluded(1, _now + 0.1);
            Assert.IsTrue(tower.gameObject.activeSelf, "A short occlusion freezes, it does not hide.");

            _world.MarkLost(1, _now + 1.5);
            Assert.IsFalse(tower.gameObject.activeSelf);

            _now += 2.0;
            Place(1, Vector3.zero);
            Assert.IsTrue(tower.gameObject.activeSelf);
            Assert.AreEqual(1, _service.Count);
        }

        [Test]
        public void HidePolicyDoesNotShowContentTheGameHadHiddenItself()
        {
            var book = Place(1, Vector3.zero);
            var tower = Content(new Vector3(0f, 0.1f, 0f));
            tower.gameObject.SetActive(false);
            _service.BindVirtualToReal(book.StableId, tower, new BindingOptions { OnLoss = LossPolicy.Hide });

            _world.MarkLost(1, _now + 1.5);
            _now += 2.0;
            Place(1, Vector3.zero);

            Assert.IsFalse(tower.gameObject.activeSelf);
        }

        [Test]
        public void DetachPolicyDropsTheBindingAndLeavesTheContentInPlace()
        {
            var book = Place(1, Vector3.zero);
            var tower = Content(new Vector3(0f, 0.1f, 0f));
            _service.BindVirtualToReal(book.StableId, tower, new BindingOptions { OnLoss = LossPolicy.Detach });

            _world.MarkLost(1, _now + 1.5);

            Assert.AreEqual(0, _service.Count);
            Assert.IsTrue(tower.gameObject.activeSelf);
            CollectionAssert.Contains(_events, "ended " + book.StableId + " " + BindingEndReason.Detached);
        }

        [Test]
        public void AnEntityForgottenByTheWorldEndsItsBindings()
        {
            var book = Place(1, Vector3.zero);
            var tower = Content(new Vector3(0f, 0.1f, 0f));
            _service.BindVirtualToReal(book.StableId, tower, new BindingOptions { OnLoss = LossPolicy.Hide });

            _world.MarkLost(1, _now + 1.5);
            _world.Tick(_now + 1.5 + _world.Settings.LostMemorySeconds + 1.0);

            Assert.AreEqual(0, _service.Count);
            Assert.IsFalse(tower.gameObject.activeSelf, "Hidden content must not reappear where the object was seconds ago.");
            CollectionAssert.Contains(_events, "ended " + book.StableId + " " + BindingEndReason.EntityForgotten);
        }

        [Test]
        public void UnbindingHiddenContentShowsItAgain()
        {
            var book = Place(1, Vector3.zero);
            var tower = Content(new Vector3(0f, 0.1f, 0f));
            _service.BindVirtualToReal(book.StableId, tower, new BindingOptions { OnLoss = LossPolicy.Hide });
            _world.MarkLost(1, _now + 1.5);
            Assert.IsFalse(tower.gameObject.activeSelf);

            _service.Unbind(tower);
            Assert.IsTrue(tower.gameObject.activeSelf, "The game took the content back, so it gets it as it was.");
        }

        [Test]
        public void HiddenCandidatesCannotBeBound()
        {
            var candidate = _world.Apply(Obs(9, new Vector3(1f, 0f, 0f), Quaternion.identity), _now + 0.1);
            Assert.AreEqual(ObjectState.Candidate, candidate.State);
            Assert.IsNull(_service.BindVirtualToReal(candidate.StableId, Content(Vector3.zero), BindingOptions.Default));
        }

        [Test]
        public void ClearingTheWorldEndsEveryBinding()
        {
            var book = Place(1, Vector3.zero);
            _service.BindVirtualToReal(book.StableId, Content(Vector3.zero), BindingOptions.Default);

            _world.Clear();

            Assert.AreEqual(0, _service.Count, "A reused ID must never drive old content.");
            CollectionAssert.Contains(_events, "ended " + book.StableId + " " + BindingEndReason.EntityForgotten);
        }

        [Test]
        public void DestroyedContentIsCleanedUpOnTheNextUpdate()
        {
            var book = Place(1, Vector3.zero);
            var tower = Content(new Vector3(0f, 0.1f, 0f));
            _service.BindVirtualToReal(book.StableId, tower, BindingOptions.Default);

            Object.DestroyImmediate(tower.gameObject);
            _service.Update();

            Assert.AreEqual(0, _service.Count);
            CollectionAssert.Contains(_events, "ended " + book.StableId + " " + BindingEndReason.TargetDestroyed);
        }

        [Test]
        public void UnbindStopsFollowing()
        {
            var book = Place(1, Vector3.zero);
            var tower = Content(new Vector3(0f, 0.1f, 0f));
            _service.BindVirtualToReal(book.StableId, tower, BindingOptions.Default);

            Assert.IsTrue(_service.Unbind(tower));
            Assert.IsFalse(_service.Unbind(tower));
            Move(1, Vector3.zero, new Vector3(0.4f, 0f, 0f));

            Assert.AreEqual(0f, tower.position.x, 1e-5f);
        }

        [Test]
        public void GetBindingsListsOnlyThatEntitysContent()
        {
            var a = Place(1, Vector3.zero);
            var b = Place(2, new Vector3(1f, 0f, 0f));
            _service.BindVirtualToReal(a.StableId, Content(Vector3.zero), BindingOptions.Default);
            _service.BindVirtualToReal(a.StableId, Content(Vector3.up), BindingOptions.Default);
            _service.BindVirtualToReal(b.StableId, Content(Vector3.right), BindingOptions.Default);

            var list = new List<Binding>();
            _service.GetBindings(a.StableId, list);
            Assert.AreEqual(2, list.Count);
            _service.GetBindings(b.StableId, list);
            Assert.AreEqual(1, list.Count);
        }

        [Test]
        public void BindAndUnbindAHundredTimesLeaksNoListeners()
        {
            var book = Place(1, Vector3.zero);
            var tower = Content(Vector3.up * 0.1f);
            var subscribers = _world.SubscriberCount;

            for (var i = 0; i < 100; i++)
            {
                _service.BindVirtualToReal(book.StableId, tower, BindingOptions.Default);
                _service.Unbind(tower);
            }

            Assert.AreEqual(subscribers, _world.SubscriberCount);
            Assert.AreEqual(0, _service.Count);
        }

        [Test]
        public void DisposeEndsEveryBindingAndUnsubscribes()
        {
            var book = Place(1, Vector3.zero);
            var before = new ObjectRegistry().SubscriberCount;
            _service.BindVirtualToReal(book.StableId, Content(Vector3.zero), BindingOptions.Default);

            var fresh = new ObjectRegistry();
            var service = new BindingService(fresh);
            Assert.AreEqual(before + 4, fresh.SubscriberCount);
            service.Dispose();
            Assert.AreEqual(before, fresh.SubscriberCount);

            _service.Dispose();
            Assert.AreEqual(0, _service.Count);
            CollectionAssert.Contains(_events, "ended " + book.StableId + " " + BindingEndReason.Shutdown);
        }

        [Test]
        public void UpdateAllocatesNothingInSteadyState()
        {
            var book = Place(1, Vector3.zero);
            for (var i = 0; i < 5; i++) _service.BindVirtualToReal(book.StableId, Content(Vector3.up * i), BindingOptions.Default);
            _service.Update();

            AllocationAssert.None(() =>
            {
                for (var i = 0; i < 200; i++) _service.Update();
            });
        }

        // ---- Gizmo state ----

        [Test]
        public void GizmoStateReflectsTheBinding()
        {
            var book = Place(1, Vector3.zero);
            var binding = _service.BindVirtualToReal(book.StableId, Content(Vector3.zero), BindingOptions.Default);

            Assert.AreEqual(BindingGizmoState.Bound, BindingGizmo.StateFor(binding, false));
            Assert.AreEqual(BindingGizmoState.Selected, BindingGizmo.StateFor(binding, true));
            _world.MarkOccluded(1, _now + 0.1);
            Assert.AreEqual(BindingGizmoState.Unreliable, BindingGizmo.StateFor(binding, true));
            _service.Unbind(binding.Target);
            Assert.AreEqual(BindingGizmoState.Hidden, BindingGizmo.StateFor(binding, true));
            Assert.AreEqual(BindingGizmoState.Hidden, BindingGizmo.StateFor(null, true));
        }
    }
}
