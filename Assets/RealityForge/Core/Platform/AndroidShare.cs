using UnityEngine;

namespace RealityForge.Core
{
    /// <summary>
    /// Opens the Android share sheet with plain text, so a log can be sent by mail, chat or Drive without extra
    /// plugins or file providers. Platform code lives in Core/Platform only (CODING_STANDARDS.md section 1a).
    /// </summary>
    public static class AndroidShare
    {
        // Keep well under the 1 MB binder limit for intents.
        public const int MaxChars = 100000;

        public static bool IsSupported =>
#if UNITY_ANDROID && !UNITY_EDITOR
            true;
#else
            false;
#endif

        public static bool ShareText(string subject, string text)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                if (text.Length > MaxChars) text = text.Substring(text.Length - MaxChars);
                using var intent = new AndroidJavaObject("android.content.Intent", "android.intent.action.SEND");
                intent.Call<AndroidJavaObject>("setType", "text/plain");
                intent.Call<AndroidJavaObject>("putExtra", "android.intent.extra.SUBJECT", subject);
                intent.Call<AndroidJavaObject>("putExtra", "android.intent.extra.TEXT", text);
                using var chooserClass = new AndroidJavaClass("android.content.Intent");
                using var chooser = chooserClass.CallStatic<AndroidJavaObject>("createChooser", intent, subject);
                using var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity");
                activity.Call("startActivity", chooser);
                return true;
            }
            catch (System.Exception e)
            {
                Log.Warning(LogCategory.App, "Share failed: " + e.Message);
                return false;
            }
#else
            return false;
#endif
        }
    }
}
