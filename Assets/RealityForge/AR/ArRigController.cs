using RealityForge.Core;
using UnityEngine;

namespace RealityForge.AR
{
    /// <summary>
    /// Root of the AR rig prefab. Registers the AR providers in the service registry while the rig exists
    /// and removes them when it goes away, so game code always finds the providers of the current scene only.
    /// </summary>
    [DefaultExecutionOrder(-500)]
    public sealed class ArRigController : MonoBehaviour
    {
        [SerializeField] ArFoundationSession _session;
        [SerializeField] ArFoundationPlanes _planes;
        [SerializeField] ArFoundationCamera _camera;

        readonly CameraPermission _permission = new CameraPermission();

        void OnEnable()
        {
            var services = Services.Current;
            Replace<ISessionProvider>(services, _session);
            Replace<IPlaneProvider>(services, _planes);
            Replace<ICameraProvider>(services, _camera);
            Replace<ICameraPermission>(services, _permission);
        }

        void OnDisable()
        {
            var services = Services.Current;
            Remove<ISessionProvider>(services, _session);
            Remove<IPlaneProvider>(services, _planes);
            Remove<ICameraProvider>(services, _camera);
            Remove<ICameraPermission>(services, _permission);
        }

        static void Replace<T>(ServiceRegistry services, T instance) where T : class
        {
            services.Unregister<T>();
            services.Register(instance);
        }

        static void Remove<T>(ServiceRegistry services, T instance) where T : class
        {
            // Only remove our own registration. A newer rig may already have replaced it.
            if (services.TryGet<T>(out var current) && ReferenceEquals(current, instance)) services.Unregister<T>();
        }
    }
}
