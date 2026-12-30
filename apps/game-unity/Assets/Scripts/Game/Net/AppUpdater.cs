// In-app update. On start the app asks the server GET /download/latest.json -> {version, url};
// if that is newer than this build it offers "Update", downloads the APK and opens Android's
// installer over the current app (same signing key: account, coins and settings stay).
// Android: Plugins/Android/DotUpdater.java. Editor / other platforms: opens the URL.
using System;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.Networking;

namespace DotBoard.Game.Net
{
    public static class AppUpdater
    {
        public sealed class Latest { public string version; public string url; }

        /// <summary>The newer release, or null (none, up to date, or no answer within a few seconds).</summary>
        public static async Awaitable<Latest> Check(string apiUrl)
        {
            if (WebPage.IsWeb) return null;      // the web page is always the newest build
            try
            {
                using var req = UnityWebRequest.Get(apiUrl.TrimEnd('/') + "/download/latest.json");
                req.timeout = 6;
                await req.SendWebRequest();
                if (req.result != UnityWebRequest.Result.Success) return null;
                var l = JsonConvert.DeserializeObject<Latest>(req.downloadHandler.text);
                if (l != null && !string.IsNullOrEmpty(l.url) && IsNewer(l.version, Application.version)) return l;
                CallJava("cleanup", withActivity: true);           // up to date: free the old download
                return null;
            }
            catch (Exception e) { Debug.LogWarning("update check: " + e.Message); return null; }
        }

        public static bool IsNewer(string latest, string current)
        {
            return Version.TryParse(Pad(latest), out var a) && Version.TryParse(Pad(current), out var b) && a > b;
            static string Pad(string v) => string.IsNullOrEmpty(v) ? "" : v.Split('.').Length == 1 ? v + ".0" : v;
        }

        /// <summary>Opens Android's installer again for the APK already downloaded.</summary>
        public static void OpenInstaller() => CallJava("openInstaller", withActivity: true);

        static void CallJava(string method, bool withActivity)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                using var up = new AndroidJavaClass("com.dotboard.DotUpdater");
                if (withActivity) up.CallStatic(method, activity); else up.CallStatic(method);
            }
            catch (Exception e) { Debug.LogException(e); }
#endif
        }

        /// <summary>Starts the download; progress arrives as unityObject.unityMethod("p:0.42" | "ok" | "fail:...").</summary>
        public static void Install(string url, string unityObject, string unityMethod)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                using var up = new AndroidJavaClass("com.dotboard.DotUpdater");
                up.CallStatic("install", activity, url, unityObject, unityMethod);
                return;
            }
            catch (Exception e) { Debug.LogException(e); }
#endif
            Application.OpenURL(url);
        }
    }
}
