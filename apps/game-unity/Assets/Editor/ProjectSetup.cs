// Applies the Part 2 step 1 project settings on every editor load (idempotent):
// - Android: IL2CPP, ARM64 + ARMv7, min API 26, portrait, ASTC, app id com.dotboard.runner,
//   HTTP allowed (dev API on Wi-Fi; Part 4 = HTTPS only)
// - Fixed timestep 1/60 s (runner core, step 2)
// - URP: a mobile-tuned pipeline asset at Assets/Settings/URP-Mobile.asset,
//   used by Graphics settings and every Quality level.
// Run it again any time from the menu: Dot Board > Apply Project Setup.
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace DotBoard.EditorTools
{
    [InitializeOnLoad]
    public static class ProjectSetup
    {
        const string SettingsDir = "Assets/Settings";
        const string PipelinePath = SettingsDir + "/URP-Mobile.asset";
        const string RendererPath = SettingsDir + "/URP-Mobile_Renderer.asset";
        const int MinAndroidApi = 26;

        static ProjectSetup() => EditorApplication.delayCall += () => Apply(false);

        [MenuItem("Dot Board/Apply Project Setup")]
        static void ApplyFromMenu() => Apply(true);

        static void Apply(bool verbose)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            bool changed = ApplyAndroid() | ApplyUrp();
            if (changed)
            {
                AssetDatabase.SaveAssets();
                Debug.Log("[Dot Board] Project setup applied (Android IL2CPP ARM64+ARMv7 API 26, URP Mobile).");
            }
            else if (verbose)
            {
                Debug.Log("[Dot Board] Project setup already up to date.");
            }
        }

        static bool ApplyAndroid()
        {
            bool changed = false;
            var android = NamedBuildTarget.Android;

            if (PlayerSettings.GetScriptingBackend(android) != ScriptingImplementation.IL2CPP)
            {
                PlayerSettings.SetScriptingBackend(android, ScriptingImplementation.IL2CPP);
                changed = true;
            }

            const AndroidArchitecture archs = AndroidArchitecture.ARM64 | AndroidArchitecture.ARMv7;
            if (PlayerSettings.Android.targetArchitectures != archs)
            {
                PlayerSettings.Android.targetArchitectures = archs;
                changed = true;
            }

            if ((int)PlayerSettings.Android.minSdkVersion != MinAndroidApi)
            {
                PlayerSettings.Android.minSdkVersion = (AndroidSdkVersions)MinAndroidApi;
                changed = true;
            }

            if (PlayerSettings.colorSpace != ColorSpace.Linear)
            {
                PlayerSettings.colorSpace = ColorSpace.Linear;
                changed = true;
            }

            // App icon: the wrap from the shop banner on stone (Assets/Art/AppIcon.png, made by Tools~/make_logo.py).
            var icon = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Art/AppIcon.png");
            if (icon != null)
            {
                var current = PlayerSettings.GetIcons(NamedBuildTarget.Unknown, IconKind.Any);
                if (current.Length == 0 || current[0] != icon)
                {
                    PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { icon }, IconKind.Any);
                    changed = true;
                }
            }
            if (PlayerSettings.SplashScreen.backgroundColor != new Color32(0x17, 0x1E, 0x27, 0xFF))
            {
                PlayerSettings.SplashScreen.backgroundColor = new Color32(0x17, 0x1E, 0x27, 0xFF);
                changed = true;
            }

            // Identity: only replaces Unity's placeholders, so a name set by hand is kept.
            if (PlayerSettings.companyName == "DefaultCompany") { PlayerSettings.companyName = "Dot Board"; changed = true; }
            if (PlayerSettings.productName == "game-unity" || PlayerSettings.productName == "Dot Board Runner") { PlayerSettings.productName = "Dot Board"; changed = true; }
            if (PlayerSettings.GetApplicationIdentifier(android).StartsWith("com.DefaultCompany"))
            {
                PlayerSettings.SetApplicationIdentifier(android, "com.dotboard.runner");
                changed = true;
            }

            // Portrait only: the game is built for one-thumb play.
            if (PlayerSettings.defaultInterfaceOrientation != UIOrientation.Portrait)
            {
                PlayerSettings.defaultInterfaceOrientation = UIOrientation.Portrait;
                changed = true;
            }

            // Until the HTTPS deploy (Part 4) the phone talks to the dev API over plain HTTP on Wi-Fi.
            // Part 4: switch this to NotAllowed.
            if (PlayerSettings.insecureHttpOption != InsecureHttpOption.AlwaysAllowed)
            {
                PlayerSettings.insecureHttpOption = InsecureHttpOption.AlwaysAllowed;
                changed = true;
            }

            // ASTC textures: supported by every ARM64 GPU, smaller + better than ETC2.
            if (EditorUserBuildSettings.androidBuildSubtarget != MobileTextureSubtarget.ASTC)
            {
                EditorUserBuildSettings.androidBuildSubtarget = MobileTextureSubtarget.ASTC;
                changed = true;
            }

            // Runner core steps at exactly 1/60 s (Project Settings > Time > Fixed Timestep).
            if (Mathf.Abs(Time.fixedDeltaTime - 1f / 60f) > 1e-6f)
            {
                Time.fixedDeltaTime = 1f / 60f;
                changed = true;
            }
            return changed;
        }

        static bool ApplyUrp()
        {
            var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PipelinePath);
            bool changed = false;

            if (pipeline == null)
            {
                if (!AssetDatabase.IsValidFolder(SettingsDir)) AssetDatabase.CreateFolder("Assets", "Settings");

                var renderer = ScriptableObject.CreateInstance<UniversalRendererData>();
                AssetDatabase.CreateAsset(renderer, RendererPath);

                pipeline = UniversalRenderPipelineAsset.Create(renderer);
                // Mobile tuning: 2 GB phones must hold 30 fps.
                pipeline.supportsHDR = false;
                pipeline.msaaSampleCount = 1;
                pipeline.renderScale = 1f;
                pipeline.shadowDistance = 30f;
                AssetDatabase.CreateAsset(pipeline, PipelinePath);
                changed = true;
            }

            if (GraphicsSettings.defaultRenderPipeline != pipeline)
            {
                GraphicsSettings.defaultRenderPipeline = pipeline;
                changed = true;
            }

            int current = QualitySettings.GetQualityLevel();
            for (int i = 0; i < QualitySettings.names.Length; i++)
            {
                QualitySettings.SetQualityLevel(i, false);
                if (QualitySettings.renderPipeline != pipeline)
                {
                    QualitySettings.renderPipeline = pipeline;
                    changed = true;
                }
            }
            QualitySettings.SetQualityLevel(current, false);
            return changed;
        }
    }
}
