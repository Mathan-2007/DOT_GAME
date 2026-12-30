// The web build (iPhone / any browser: the game served by the API at /play/).
// Browser side: Assets/Plugins/WebGL/DotWeb.jslib. Everywhere else these are harmless no-ops.
using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace DotBoard.Game.Net
{
    public static class WebPage
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        public static bool IsWeb => true;
        [DllImport("__Internal")] static extern string DotWeb_Href();
        [DllImport("__Internal")] static extern void DotWeb_ClearHash();
        [DllImport("__Internal")] static extern void DotWeb_Go(string url);
        [DllImport("__Internal")] static extern int DotWeb_IsIOS();
        [DllImport("__Internal")] static extern void DotWeb_Ready();
        [DllImport("__Internal")] static extern float DotWeb_KeyboardShare();
        [DllImport("__Internal")] static extern void DotWeb_BlurInput();
        /// <summary>Web: the phone keyboard only on screens with text boxes (the sign-in page). Off = Unity stops
        /// asking for the keyboard on every touch, and the hidden typing box is let go.</summary>
        public static void Keyboard(bool on)
        {
            WebGLInput.mobileKeyboardSupport = on;
            if (!on) DotWeb_BlurInput();
        }
        /// <summary>Share of the screen (0..1) the phone keyboard covers right now.</summary>
        public static float KeyboardShare => DotWeb_KeyboardShare();
        public static string Href => DotWeb_Href();
        public static bool IsIOS => DotWeb_IsIOS() == 1;
        public static void Go(string url) => DotWeb_Go(url);
        public static void Ready() => DotWeb_Ready();
        static void ClearHash() => DotWeb_ClearHash();
#else
        public static bool IsWeb => false;
        public static string Href => Application.absoluteURL;
        public static bool IsIOS => false;
        public static void Go(string url) => Application.OpenURL(url);
        public static void Ready() { }
        public static float KeyboardShare => 0f;
        public static void Keyboard(bool on) { }
        static void ClearHash() { }
#endif

        /// <summary>The site the page came from (https://host), which is also the API. Null outside the web build.</summary>
        public static string Origin
        {
            get
            {
                if (!IsWeb) return null;
                try { var u = new Uri(Href); return u.GetLeftPart(UriPartial.Authority); }
                catch { return null; }
            }
        }

        /// <summary>A browser has no device id: a random one is made once and kept in the browser's storage
        /// (clearing the site's data = a new device, which an admin can reset, like reinstalling the app).</summary>
        public static string DeviceId
        {
            get
            {
                var id = PlayerPrefs.GetString("web_device_id", "");
                if (id.Length < 8)
                {
                    id = "web-" + Guid.NewGuid().ToString("N");
                    PlayerPrefs.SetString("web_device_id", id);
                    PlayerPrefs.Save();
                }
                return id;
            }
        }

        /// <summary>The staff panel's "Play game" opens /play/#t=&lt;panel token&gt;: returns the token once and
        /// clears it from the address bar.</summary>
        public static string TakeStaffToken()
        {
            if (!IsWeb) return null;
            var href = Href ?? "";
            int i = href.IndexOf("#t=", StringComparison.Ordinal);
            if (i < 0) return null;
            ClearHash();
            var t = Uri.UnescapeDataString(href.Substring(i + 3));
            return t.Length > 0 ? t : null;
        }
    }
}
