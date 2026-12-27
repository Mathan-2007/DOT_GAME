// Short vibrations (README step 10). Android only (Assets/Plugins/Android/DotHaptics.java);
// a no-op in the editor. Toggle saved in PlayerPrefs ("haptics").
using UnityEngine;

namespace DotBoard.Game.Feel
{
    public static class Haptics
    {
        public static bool Enabled
        {
            get => PlayerPrefs.GetInt("haptics", 1) == 1;
            set { PlayerPrefs.SetInt("haptics", value ? 1 : 0); PlayerPrefs.Save(); }
        }

        public static void Light() => Pulse(12, 60);
        public static void Medium() => Pulse(25, 140);
        public static void Heavy() => Pulse(60, 255);

        public static void Pulse(int ms, int amplitude)
        {
            if (!Enabled) return;
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using var cls = new AndroidJavaClass("com.dotboard.DotHaptics");
                cls.CallStatic("pulse", UnityEngine.Android.AndroidApplication.currentActivity, ms, amplitude);
            }
            catch (System.Exception e)
            {
                // Plugin missing: plain vibration. Referencing Handheld.Vibrate also makes Unity add
                // the VIBRATE permission to the Android manifest, which DotHaptics needs too.
                Debug.LogWarning("[Dot Board] haptics: " + e.Message);
                if (ms >= 25) Handheld.Vibrate();
            }
#endif
        }
    }
}
