using System;
using NUnit.Framework;
using RealityForge.Core;

namespace RealityForge.Tests.EditMode
{
    public class ServiceRegistryTests
    {
        sealed class Thing { }

        [Test]
        public void RegisterThenGetReturnsSameInstance()
        {
            var r = new ServiceRegistry();
            var t = new Thing();
            r.Register(t);
            Assert.That(r.Get<Thing>(), Is.SameAs(t));
            Assert.That(r.TryGet<Thing>(out var found), Is.True);
            Assert.That(found, Is.SameAs(t));
        }

        [Test]
        public void GetMissingThrowsAndTryGetReturnsFalse()
        {
            var r = new ServiceRegistry();
            Assert.Throws<InvalidOperationException>(() => r.Get<Thing>());
            Assert.That(r.TryGet<Thing>(out var none), Is.False);
            Assert.That(none, Is.Null);
        }

        [Test]
        public void DuplicateRegistrationIsRejected()
        {
            var r = new ServiceRegistry();
            r.Register(new Thing());
            Assert.Throws<InvalidOperationException>(() => r.Register(new Thing()));
        }

        [Test]
        public void UnregisterAllowsRegisteringAgain()
        {
            var r = new ServiceRegistry();
            r.Register(new Thing());
            Assert.That(r.Unregister<Thing>(), Is.True);
            Assert.DoesNotThrow(() => r.Register(new Thing()));
            Assert.That(r.Count, Is.EqualTo(1));
        }

        [Test]
        public void NullServiceIsRejected()
        {
            Assert.Throws<ArgumentNullException>(() => new ServiceRegistry().Register<Thing>(null));
        }
    }
}
