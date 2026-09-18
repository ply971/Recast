using System;
using RealityForge.Core;
using UnityEngine;
#if UNITY_ANDROID && !UNITY_EDITOR
using UnityEngine.Android;
#endif

namespace RealityForge.AR
{
    /// <summary>
    /// Camera permission through the platform. On Android it uses the runtime permission API and can open
    /// the app's settings page. In the editor and on other platforms the camera is treated as granted.
    /// Platform code stays in this adapter (CODING_STANDARDS.md section 1a).
    /// </summary>
    public sealed class CameraPermission : ICameraPermission
    {
        public CameraPermissionState State { get; private set; } = CameraPermissionState.Unknown;

#if UNITY_ANDROID && !UNITY_EDITOR
        public void Refresh()
        {
            if (Permission.HasUserAuthorizedPermission(Permission.Camera)) State = CameraPermissionState.Granted;
            else if (State == CameraPermissionState.Granted) State = CameraPermissionState.Unknown; // revoked while the app ran
        }

        public void Request(Action<CameraPermissionState> done)
        {
            Refresh();
            if (State == CameraPermissionState.Granted)
            {
                done?.Invoke(State);
                return;
            }

            var callbacks = new PermissionCallbacks();
            callbacks.PermissionGranted += _ => Finish(CameraPermissionState.Granted, done);
            callbacks.PermissionDenied += _ => Finish(CameraPermissionState.Denied, done);
            callbacks.PermissionDeniedAndDontAskAgain += _ => Finish(CameraPermissionState.DeniedPermanently, done);
            Permission.RequestUserPermission(Permission.Camera, callbacks);
        }

        public void OpenAppSettings()
        {
            try
            {
                using var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity");
                using var uriClass = new AndroidJavaClass("android.net.Uri");
                using var uri = uriClass.CallStatic<AndroidJavaObject>("fromParts", "package", Application.identifier, null);
                using var intent = new AndroidJavaObject("android.content.Intent", "android.settings.APPLICATION_DETAILS_SETTINGS");
                intent.Call<AndroidJavaObject>("setData", uri);
                intent.Call<AndroidJavaObject>("addFlags", 0x10000000); // FLAG_ACTIVITY_NEW_TASK
                activity.Call("startActivity", intent);
            }
            catch (Exception e)
            {
                Log.Warning(LogCategory.AR, "Could not open app settings: " + e.Message);
            }
        }
#else
        public void Refresh() => State = CameraPermissionState.Granted;

        public void Request(Action<CameraPermissionState> done)
        {
            State = CameraPermissionState.Granted;
            done?.Invoke(State);
        }

        public void OpenAppSettings() => Log.Info(LogCategory.AR, "Open app settings is only available on a device.");
#endif

        void Finish(CameraPermissionState state, Action<CameraPermissionState> done)
        {
            State = state;
            Log.Info(LogCategory.AR, "camera permission " + state);
            done?.Invoke(state);
        }
    }
}
