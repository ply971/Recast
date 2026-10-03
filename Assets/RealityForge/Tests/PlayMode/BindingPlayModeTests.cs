using System.Collections;
using NUnit.Framework;
using RealityForge.Core;
using RealityForge.PhysicsProxies;
using RealityForge.WorldModel;
using UnityEngine;
using UnityEngine.TestTools;

namespace RealityForge.Tests.PlayMode
{
    /// <summary>S3-T04: the binding runtime in real frames, driven by the scripted mock world.</summary>
    public class BindingPlayModeTests
    {
        static readonly Vector3 Extents = new Vector3(0.2f, 0.04f, 0.15f);

        GameObject _host;
        GameObject _tower;
        MockWorldProvider _mock;

        [SetUp]
        public void SetUp()
        {
            _mock = new MockWorldProvider();
            Services.Current.Unregister<IRealityWorld>();
            Services.Current.Unregister<IBindingService>();
            Services.Current.Register<IRealityWorld>(_mock.World);
        }

        [TearDown]
        public void TearDown()
        {
            if (_tower != null) Object.Destroy(_tower);
            if (_host != null) Object.Destroy(_host);
            Services.Current.Unregister<IRealityWorld>();
            Services.Current.Unregister<IBindingService>();
        }

        IEnumerator Run(double until)
        {
            while (_mock.Now < until)
            {
                _mock.Update(_mock.Now + Time.deltaTime);
                yield return null;
            }
        }

        IEnumerator StartRuntime()
        {
            _host = new GameObject("Bindings");
            _host.AddComponent<BindingRuntime>();
            yield return null;
            yield return null;
        }

        [UnityTest]
        public IEnumerator ATowerRidesTheBookThroughAMoveAnOcclusionAndAReturn()
        {
            _mock.Hold(0, 1.0, 1, "book", Vector3.zero, Extents)
                .Slide(1.0, 2.0, 1, "book", Vector3.zero, new Vector3(0.3f, 0f, 0f), Extents)
                .Hold(2.0, 3.0, 1, "book", new Vector3(0.3f, 0f, 0f), Extents)
                .Occlude(3.05, 1)
                .Hold(3.6, 4.6, 1, "book", new Vector3(0.3f, 0f, 0.1f), Extents);

            yield return StartRuntime();
            yield return Run(0.9);

            Assert.IsTrue(Services.Current.TryGet(out IBindingService bindings), "The runtime registers the binding service.");
            _tower = new GameObject("Tower");
            _tower.transform.position = new Vector3(0f, 0.1f, 0f);
            var entityId = _mock.World.Objects[0].StableId;
            Assert.IsNotNull(bindings.BindVirtualToReal(entityId, _tower.transform, BindingOptions.Default));

            yield return Run(2.9);
            Assert.AreEqual(0.3f, _tower.transform.position.x, 0.03f, "The tower followed the book.");

            yield return Run(3.4);
            var frozen = _tower.transform.position;
            Assert.IsTrue(bindings.TryGet(_tower.transform, out var during));
            Assert.IsFalse(during.IsReliable);

            yield return Run(4.5);
            Assert.AreEqual(1, bindings.Count, "One binding, no duplicate after the occlusion.");
            Assert.IsTrue(bindings.TryGet(_tower.transform, out var after) && after.IsReliable);
            Assert.AreEqual(0.1f, _tower.transform.position.z, 0.03f, "Following again after the return.");
            Assert.AreNotEqual(frozen.z, _tower.transform.position.z);
        }

        [UnityTest]
        public IEnumerator ClosingTheModeReleasesEveryBinding()
        {
            _mock.Hold(0, 1.0, 1, "book", Vector3.zero, Extents);
            yield return StartRuntime();
            yield return Run(0.9);

            Services.Current.TryGet(out IBindingService bindings);
            _tower = new GameObject("Tower");
            bindings.BindVirtualToReal(_mock.World.Objects[0].StableId, _tower.transform, BindingOptions.Default);
            var subscribers = _mock.Registry.SubscriberCount;
            Assert.Greater(subscribers, 0);

            _host.SetActive(false);
            yield return null;

            Assert.AreEqual(0, bindings.Count);
            Assert.AreEqual(0, _mock.Registry.SubscriberCount, "No subscription outlives the mode.");
            Assert.IsFalse(Services.Current.TryGet(out IBindingService _));
        }

        [UnityTest]
        public IEnumerator ANewWorldGetsAFreshServiceAndTheOldOneLetsGo()
        {
            _mock.Hold(0, 1.0, 1, "book", Vector3.zero, Extents);
            yield return StartRuntime();
            yield return Run(0.5);
            Services.Current.TryGet(out IBindingService first);

            var replacement = new MockWorldProvider();
            Services.Current.Unregister<IRealityWorld>();
            Services.Current.Register<IRealityWorld>(replacement.World);
            yield return null;

            Assert.IsTrue(Services.Current.TryGet(out IBindingService second));
            Assert.AreNotSame(first, second);
            Assert.AreEqual(0, _mock.Registry.SubscriberCount);
            Assert.AreEqual(4, replacement.Registry.SubscriberCount);
        }
    }
}
