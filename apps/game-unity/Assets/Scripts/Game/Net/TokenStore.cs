// Keeps the refresh token (and the phone + name, for silent re-sign-in) on the device.
// Android: encrypted with an AES key that never leaves the Android Keystore
//          (Assets/Plugins/Android/DotSecureStore.java).
// Editor / other platforms: PlayerPrefs (development only).
using UnityEngine;

namespace DotBoard.Game.Net
{
    public static class TokenStore
    {
        const string RefreshKey = "refresh_token", PhoneKey = "phone", NameKey = "name";

        public static string Refresh { get => Get(RefreshKey); set => Put(RefreshKey, value); }
        public static string Phone { get => Get(PhoneKey); set => Put(PhoneKey, value); }
        public static string Name { get => Get(NameKey); set => Put(NameKey, value); }

        public static void ClearSession() => Put(RefreshKey, null);

#if UNITY_ANDROID && !UNITY_EDITOR
        static AndroidJavaClass store;
        static AndroidJavaClass Store => store ??= new AndroidJavaClass("com.dotboard.DotSecureStore");
        static AndroidJavaObject Ctx => UnityEngine.Android.AndroidApplication.currentActivity;

        static string Get(string key)
        {
            try { return Store.CallStatic<string>("get", Ctx, key); }
            catch (System.Exception e) { Debug.LogWarning("[Dot Board] secure get failed: " + e.Message); return null; }
        }

        static void Put(string key, string value)
        {
            try { Store.CallStatic("put", Ctx, key, value); }
            catch (System.Exception e) { Debug.LogWarning("[Dot Board] secure put failed: " + e.Message); }
        }
#else
        static string Get(string key) { var v = PlayerPrefs.GetString("dot_" + key, ""); return v.Length == 0 ? null : v; }

        static void Put(string key, string value)
        {
            if (string.IsNullOrEmpty(value)) PlayerPrefs.DeleteKey("dot_" + key);
            else PlayerPrefs.SetString("dot_" + key, value);
            PlayerPrefs.Save();
        }
#endif
    }
}
