// Staff counter panel inside the app. Android: full-screen WebView (Plugins/Android/DotWebView.java)
// with a "Back to game" bar. Web build: the same browser tab. Editor / other platforms: the system browser.
using UnityEngine;

namespace DotBoard.Game.Net
{
    public static class AdminPanel
    {
        /// <summary>Opens {api}/admin/. With a panel token the staff member is signed in straight away.</summary>
        /// <param name="unityObject">GameObject that receives <paramref name="unityMethod"/>("play") when the panel's "Play game" is tapped.</param>
        public static void Open(string apiUrl, string panelToken, string backLabel, string unityObject = null, string unityMethod = null)
        {
            string url = apiUrl.TrimEnd('/') + "/admin/?inapp=" + (WebPage.IsWeb ? "web" : "1") + (string.IsNullOrEmpty(panelToken) ? "" : "#/auth/" + panelToken);
            // web build: the panel opens in this tab; its "Play game" comes back to /play/#t=<token>
            if (WebPage.IsWeb) { WebPage.Go(url); return; }
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                using var web = new AndroidJavaClass("com.dotboard.DotWebView");
                web.CallStatic("open", activity, url, backLabel, unityObject, unityMethod);
                return;
            }
            catch (System.Exception e) { Debug.LogException(e); }
#endif
            Application.OpenURL(url);
        }
    }
}
