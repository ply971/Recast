using RealityForge.Core;
using UnityEngine;

namespace RealityForge.AR
{
    /// <summary>ICameraProvider for the AR rig camera.</summary>
    public sealed class ArFoundationCamera : MonoBehaviour, ICameraProvider
    {
        [SerializeField] Camera _camera;

        public bool HasCamera => _camera != null;

        public Transform CameraTransform => _camera != null ? _camera.transform : null;
    }
}
