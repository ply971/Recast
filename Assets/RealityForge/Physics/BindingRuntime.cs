using RealityForge.Core;
using RealityForge.WorldModel;
using UnityEngine;

namespace RealityForge.PhysicsProxies
{
    /// <summary>
    /// Owns the binding service of a mode scene and registers it as IBindingService. It connects to the world as soon
    /// as one exists and releases every binding when the scene closes, so no subscription outlives the mode.
    /// </summary>
    [DefaultExecutionOrder(85)]
    public sealed class BindingRuntime : MonoBehaviour
    {
        BindingService _service;
        IRealityWorld _world;

        public BindingService Service => _service;

        void OnDisable() => Release();

        void LateUpdate()
        {
            Services.Current.TryGet(out IRealityWorld world);
            if (!ReferenceEquals(world, _world))
            {
                Release();
                if (world != null) Connect(world);
            }

            _service?.Update();
        }

        void Connect(IRealityWorld world)
        {
            _world = world;
            _service = new BindingService(world);
            var services = Services.Current;
            services.Unregister<IBindingService>();
            services.Register<IBindingService>(_service);
        }

        void Release()
        {
            if (_service != null)
            {
                var services = Services.Current;
                if (services.TryGet<IBindingService>(out var current) && ReferenceEquals(current, _service)) services.Unregister<IBindingService>();
                _service.Dispose();
            }

            _service = null;
            _world = null;
        }
    }
}
