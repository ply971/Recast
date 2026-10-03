using System;
using UnityEngine;

namespace RealityForge.Core
{
    // Provider interfaces (ARCHITECTURE.md section 5). Game and shell code depend on these only.
    // Implementations live in the AR assembly (AR Foundation) or in test mocks.

    public enum CameraPermissionState
    {
        /// <summary>Not asked yet, or not known yet.</summary>
        Unknown,
        Granted,
        /// <summary>Denied, but the system will show the prompt again.</summary>
        Denied,
        /// <summary>Denied with "don't ask again". Only the system settings screen can fix it.</summary>
        DeniedPermanently,
    }

    public interface ICameraPermission
    {
        CameraPermissionState State { get; }

        /// <summary>Re-reads the current permission from the system, for example after returning from settings.</summary>
        void Refresh();

        /// <summary>Shows the system prompt. The callback receives the resulting state.</summary>
        void Request(Action<CameraPermissionState> done);

        /// <summary>Opens the app's page in the system settings.</summary>
        void OpenAppSettings();
    }

    public enum SessionStatus
    {
        NotStarted,
        CheckingSupport,
        Unsupported,
        NeedsInstall,
        Installing,
        Initializing,
        Tracking,
        Limited,
        Failed,
    }

    public enum LimitedReason
    {
        None,
        Initializing,
        Relocalizing,
        InsufficientLight,
        InsufficientFeatures,
        ExcessiveMotion,
    }

    public interface ISessionProvider
    {
        SessionStatus Status { get; }
        LimitedReason Reason { get; }
        event Action<SessionStatus> StatusChanged;

        /// <summary>Checks device support, installs services if needed and starts tracking.</summary>
        void Begin();

        /// <summary>Stops tracking and releases the camera.</summary>
        void End();

        /// <summary>Clears the world. Used by "reset" after tracking problems.</summary>
        void ResetSession();
    }

    public struct PlaneHit
    {
        public Pose Pose;
        public float Distance;
        public string PlaneId;
    }

    public interface IPlaneProvider
    {
        int PlaneCount { get; }
        event Action PlanesChanged;

        /// <summary>Casts from a screen point onto detected horizontal planes.</summary>
        bool TryRaycast(Vector2 screenPoint, out PlaneHit hit);

        /// <summary>
        /// The infinite plane of the desk that objects rest on: the highest detected horizontal surface below the camera
        /// that is big enough to be a table, or the largest one when none qualifies (DeskPlaneRule).
        /// Returns false when no horizontal plane is known yet.
        /// </summary>
        bool TryGetSupportPlane(out Plane plane);
    }

    public interface ICameraProvider
    {
        bool HasCamera { get; }
        Transform CameraTransform { get; }
    }
}
