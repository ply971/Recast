using System;
using System.Collections.Generic;

namespace RealityForge.Core
{
    /// <summary>
    /// Small service locator for cross-cutting services. It is the only global state in the app.
    /// Instances are owned by the app root. Tests create their own instance.
    /// </summary>
    public sealed class ServiceRegistry
    {
        readonly Dictionary<Type, object> _services = new Dictionary<Type, object>();

        public int Count => _services.Count;

        public void Register<T>(T service) where T : class
        {
            if (service == null) throw new ArgumentNullException(nameof(service));
            if (_services.ContainsKey(typeof(T)))
                throw new InvalidOperationException($"Service {typeof(T).Name} is already registered. Unregister it first.");
            _services[typeof(T)] = service;
        }

        public bool TryGet<T>(out T service) where T : class
        {
            if (_services.TryGetValue(typeof(T), out var s))
            {
                service = (T)s;
                return true;
            }
            service = null;
            return false;
        }

        public T Get<T>() where T : class
        {
            if (TryGet<T>(out var s)) return s;
            throw new InvalidOperationException($"Service {typeof(T).Name} is not registered.");
        }

        public bool Unregister<T>() where T : class => _services.Remove(typeof(T));

        public void Clear() => _services.Clear();
    }

    /// <summary>Holds the one registry the running app uses. Reset between tests.</summary>
    public static class Services
    {
        public static ServiceRegistry Current { get; private set; } = new ServiceRegistry();

        public static void ResetForTests() => Current = new ServiceRegistry();
    }
}
