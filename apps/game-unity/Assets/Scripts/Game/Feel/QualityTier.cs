// Picks a quality tier from the phone's RAM (README step 9) and applies it before anything
// is built. Low = 2 GB phones: 30 fps lock, lower render resolution, no post effects, fewer
// string lights. Override for testing: PlayerPrefs "quality_tier" = 0/1/2.
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace DotBoard.Game.Feel
{
    public enum Tier { Low = 0, Mid = 1, High = 2 }

    public static class QualityTier
    {
        public static Tier Current { get; private set; } = Tier.High;

        public static Tier Detect()
        {
            int forced = PlayerPrefs.GetInt("quality_tier", -1);
            if (forced >= 0 && forced <= 2) return (Tier)forced;
            if (Application.isEditor) return Tier.High;
            int mb = SystemInfo.systemMemorySize;
            if (mb <= 3072) return Tier.Low;   // "2 GB" phones report ~1.8-2.9 GB
            if (mb <= 4608) return Tier.Mid;
            return Tier.High;
        }

        /// <summary>Apply frame rate + resolution. Call once at startup (GameApp.Awake).</summary>
        public static void Apply(Tier t, Camera cam, Light sun, TrackStreamer track)
        {
            Current = t;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = t == Tier.Low ? 30 : 60;

            if (!Application.isEditor)
            {
                float scale = t == Tier.Low ? 0.7f : t == Tier.Mid ? 0.85f : 1f;
                var res = Screen.currentResolution;
                int w = Mathf.RoundToInt(res.width * scale), h = Mathf.RoundToInt(res.height * scale);
                if (scale < 1f) Screen.SetResolution(w, h, FullScreenMode.FullScreenWindow);
            }

            if (cam != null)
            {
                var data = cam.GetUniversalAdditionalCameraData();
                data.renderPostProcessing = t != Tier.Low;     // bloom glow on mid / high
                data.antialiasing = AntialiasingMode.None;
                cam.farClipPlane = t == Tier.Low ? 160f : 220f;
            }
            if (sun != null) sun.shadows = LightShadows.None;  // blob shadows only (cheap)
            if (track != null) track.lightsEvery = t == Tier.Low ? 2 : 1;
        }
    }
}
