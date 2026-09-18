using System;
using System.Collections;
using RealityForge.Core;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace RealityForge.AR
{
    /// <summary>
    /// ISessionProvider on top of AR Foundation. Checks device support, installs Google Play Services for AR
    /// when needed, then enables the ARSession. Status is derived from the session state and the
    /// not-tracking reason each frame, so it never depends on a missed event.
    /// </summary>
    public sealed class ArFoundationSession : MonoBehaviour, ISessionProvider
    {
        [SerializeField] ARSession _session;

        Coroutine _routine;
        bool _tracking;

        public SessionStatus Status { get; private set; } = SessionStatus.NotStarted;
        public LimitedReason Reason { get; private set; } = LimitedReason.None;

        public event Action<SessionStatus> StatusChanged;

        public void Begin()
        {
            if (_routine != null || _tracking) return;
            _routine = StartCoroutine(BeginRoutine());
        }

        public void End()
        {
            if (_routine != null)
            {
                StopCoroutine(_routine);
                _routine = null;
            }

            _tracking = false;
            if (_session != null) _session.enabled = false;
            Reason = LimitedReason.None;
            Set(SessionStatus.NotStarted);
        }

        public void ResetSession()
        {
            if (_session != null && _tracking) _session.Reset();
        }

        void OnDisable() => End();

        IEnumerator BeginRoutine()
        {
            Set(SessionStatus.CheckingSupport);
            yield return ARSession.CheckAvailability();

            if (ARSession.state == ARSessionState.NeedsInstall)
            {
                Set(SessionStatus.Installing);
                yield return ARSession.Install();
            }

            switch (ARSession.state)
            {
                case ARSessionState.Unsupported:
                    _routine = null;
                    Set(SessionStatus.Unsupported);
                    yield break;
                case ARSessionState.NeedsInstall:
                    // The player declined the install prompt.
                    _routine = null;
                    Set(SessionStatus.NeedsInstall);
                    yield break;
                case ARSessionState.None:
                    _routine = null;
                    Set(SessionStatus.Failed);
                    yield break;
            }

            _routine = null;
            _tracking = true;
            Set(SessionStatus.Initializing);
            if (_session != null) _session.enabled = true;
        }

        void Update()
        {
            if (!_tracking) return;

            var status = Derive(ARSession.state, ARSession.notTrackingReason, out var reason);
            if (status == Status && reason == Reason) return;
            Reason = reason;
            Set(status);
        }

        static SessionStatus Derive(ARSessionState state, NotTrackingReason notTracking, out LimitedReason reason)
        {
            reason = LimitedReason.None;
            switch (state)
            {
                case ARSessionState.SessionTracking:
                    return SessionStatus.Tracking;
                case ARSessionState.SessionInitializing:
                    reason = MapReason(notTracking);
                    return reason == LimitedReason.None || reason == LimitedReason.Initializing
                        ? SessionStatus.Initializing
                        : SessionStatus.Limited;
                case ARSessionState.Unsupported:
                    return SessionStatus.Unsupported;
                default:
                    return SessionStatus.Initializing;
            }
        }

        static LimitedReason MapReason(NotTrackingReason r)
        {
            switch (r)
            {
                case NotTrackingReason.Initializing: return LimitedReason.Initializing;
                case NotTrackingReason.Relocalizing: return LimitedReason.Relocalizing;
                case NotTrackingReason.InsufficientLight: return LimitedReason.InsufficientLight;
                case NotTrackingReason.InsufficientFeatures: return LimitedReason.InsufficientFeatures;
                case NotTrackingReason.ExcessiveMotion: return LimitedReason.ExcessiveMotion;
                default: return LimitedReason.None;
            }
        }

        void Set(SessionStatus status)
        {
            if (Status == status) return;
            Status = status;
            Log.Info(LogCategory.AR, "session " + status + (Reason == LimitedReason.None ? string.Empty : " (" + Reason + ")"));
            StatusChanged?.Invoke(status);
        }
    }
}
