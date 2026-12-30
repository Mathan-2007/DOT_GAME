// Picks a quality tier from the phone's RAM (README step 9) and applies it before anything
// is built. Low = 2 GB phones: 30 fps lock, no post effects, fewer string lights.
// The 3D street is drawn at a fixed pixel height (URP render scale) and stretched to the screen;
// text and buttons stay at full sharpness. A 1080x2400 phone no longer draws 2.6 million pixels a frame.
// During runs Watch() checks the real frame rate: a phone that cannot keep up drops one tier
// (and remembers it for this app version). Override for testing: PlayerPrefs "quality_tier" = 0/1/2.
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace DotBoard.Game.Feel
{
    public enum Tier { Low = 0, Mid = 1, High = 2 }

    public static class QualityTier
    {
        public static Tier Current { get; private set; } = Tier.High;

        const string AutoKey = "quality_auto", AutoVerKey = "quality_auto_ver";

        public static Tier Detect()
        {
            int forced = PlayerPrefs.GetInt("quality_tier", -1);
            if (forced >= 0 && forced <= 2) return (Tier)forced;
            if (Application.isEditor) return Tier.High;
            Tier t;
            if (Net.WebPage.IsWeb) t = Tier.Mid;      // browsers hide the RAM size; the page caps the pixel ratio
            else
            {
                int mb = SystemInfo.systemMemorySize;
                t = mb <= 3072 ? Tier.Low : mb <= 4608 ? Tier.Mid : Tier.High;   // "2 GB" phones report ~1.8-2.9 GB
            }
            // a lower tier this phone fell back to in an earlier run (same app version)
            if (PlayerPrefs.GetString(AutoVerKey, "") == Application.version)
            {
                int auto = PlayerPrefs.GetInt(AutoKey, 2);
                if (auto >= 0 && auto < (int)t) t = (Tier)auto;
            }
            return t;
        }

        /// <summary>Height in pixels the 3D street is drawn at (the screen's own height if smaller).</summary>
        public static int RenderHeight(Tier t) => t == Tier.Low ? 1000 : t == Tier.Mid ? 1250 : 1500;

        static Camera cam;
        static Light sun;
        static TrackStreamer track;

        /// <summary>Apply frame rate, resolution and effects. Call at startup (GameApp.Awake); Watch() calls it again to step down.</summary>
        public static void Apply(Tier t, Camera camera, Light light, TrackStreamer streamer)
        {
            Current = t;
            cam = camera; sun = light; track = streamer;
            QualitySettings.vSyncCount = 0;
            // web: -1 = the browser's own frame clock (60 fps on iPhone); a fixed rate there makes it judder
            Application.targetFrameRate = Net.WebPage.IsWeb ? -1 : t == Tier.Low ? 30 : 60;

            if (!Application.isEditor && GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)
            {
                // same on the web: the page draws at the phone's full sharpness (text stays crisp),
                // only the 3D street is drawn smaller and stretched
                int h = Mathf.Max(Screen.height, 1);
                urp.renderScale = Mathf.Clamp(RenderHeight(t) / (float)h, 0.5f, 1f);
            }

            if (cam != null)
            {
                var data = cam.GetUniversalAdditionalCameraData();
                data.renderPostProcessing = t != Tier.Low;     // bloom glow on mid / high
                data.antialiasing = AntialiasingMode.None;
                cam.farClipPlane = t == Tier.Low ? 160f : 220f;
            }
            CheapBloom();
            if (sun != null) sun.shadows = LightShadows.None;  // blob shadows only (cheap)
            if (track != null) track.lightsEvery = t == Tier.Low ? 4 : 3;
        }

        // the glow at a quarter of the screen with 4 blur steps: same look, about a third of the cost
        static void CheapBloom()
        {
            foreach (var v in Object.FindObjectsByType<Volume>(FindObjectsSortMode.None))
            {
                var p = v.sharedProfile;
                if (p != null && p.TryGet<Bloom>(out var bloom))
                {
                    bloom.downscale.Override(BloomDownscaleMode.Quarter);
                    bloom.maxIterations.Override(4);
                    bloom.highQualityFiltering.Override(false);
                }
            }
        }

        // ---------------------------------------------------------------- frame-rate watch

        static float slowFor, sampleAvg = -1f, graceUntil;

        /// <summary>Call every frame while a run is playing (not paused). Steps down a tier after ~3 s
        /// of clearly missed frames; the new tier is kept for later launches of this version.</summary>
        public static void Watch(float unscaledDt)
        {
            if (Current == Tier.Low || Application.isEditor) return;
            if (Time.unscaledTime < graceUntil || unscaledDt <= 0f || unscaledDt > 0.5f) return;   // a hitch or pause, not a trend
            sampleAvg = sampleAvg < 0 ? unscaledDt : Mathf.Lerp(sampleAvg, unscaledDt, 0.05f);
            float target = 1f / 60f;
            if (sampleAvg > target * 1.35f) slowFor += unscaledDt;       // under ~44 fps
            else slowFor = Mathf.Max(0f, slowFor - unscaledDt * 0.5f);
            if (slowFor < 3f) return;

            var next = Current - 1;
            Debug.Log($"[Dot Board] {1f / sampleAvg:0} fps on {Current}: stepping down to {next}");
            Apply(next, cam, sun, track);
            PlayerPrefs.SetInt(AutoKey, (int)next);
            PlayerPrefs.SetString(AutoVerKey, Application.version);
            PlayerPrefs.Save();
            slowFor = 0f; sampleAvg = -1f; graceUntil = Time.unscaledTime + 2f;
        }

        /// <summary>Start of a run: the countdown and first frames are not measured.</summary>
        public static void ResetWatch() { slowFor = 0f; sampleAvg = -1f; graceUntil = Time.unscaledTime + 2f; }
    }
}
