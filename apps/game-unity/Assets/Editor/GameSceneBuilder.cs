// Dot Board > Build Game Scene: creates everything the game needs as real project assets,
// then builds Assets/Scenes/Game.unity and makes it the only scene in the build.
// Safe to run again: existing assets are reused (delete one to have it recreated).
//
//   Resources/ArtPalette.asset          materials for the procedural street + runner
//   Resources/GameSettings.asset        API address (editor: localhost, phone: this PC's Wi-Fi IP)
//   Resources/UI/Fonts/*.asset          Outfit Regular/Bold with Noto Sans Tamil fallback (SDF)
//   Settings/UI/*                       PanelSettings (1080x1920), theme, text settings
//   Settings/PostFX.asset               bloom + vignette (switched off on low-end phones)
//   Scenes/Game.unity                   the game
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using DotBoard.Game;
using DotBoard.Game.Art;
using DotBoard.Game.Feel;
using DotBoard.Game.UI;
using Unity.Cinemachine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;

namespace DotBoard.EditorTools
{
    public static class GameSceneBuilder
    {
        const string ScenePath = "Assets/Scenes/Game.unity";
        const string PalettePath = "Assets/Resources/ArtPalette.asset";
        const string SettingsPath = "Assets/Resources/GameSettings.asset";
        const string FontDir = "Assets/Resources/UI/Fonts";
        const string UiDir = "Assets/Settings/UI";
        const string PostFxPath = "Assets/Settings/PostFX.asset";
        const string UssPath = "Assets/Resources/UI/DotBoard.uss";

        static readonly Color Sky = new Color32(0x2C, 0x3D, 0x56, 0xFF); // early-evening blue: clean, not too dark

        [MenuItem("Dot Board/Build Game Scene", priority = 0)]
        public static void Build()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) { Debug.LogWarning("[Dot Board] Stop Play mode first."); return; }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            Folder("Assets/Resources"); Folder("Assets/Resources/UI"); Folder(FontDir);
            Folder("Assets/Settings"); Folder(UiDir); Folder("Assets/Scenes");

            var palette = BuildPalette();
            var settings = BuildSettings();
            var fonts = BuildFonts();
            var panel = BuildPanel(fonts);
            var postFx = BuildPostFx();
            AssetDatabase.SaveAssets();
            // the stylesheet's resource("UI/Fonts/...") links resolve at import: re-import now the fonts exist
            AssetDatabase.ImportAsset(UssPath, ImportAssetOptions.ForceUpdate);

            BuildScene(panel, postFx);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            AssetDatabase.SaveAssets();
            Debug.Log($"[Dot Board] Game scene built: {ScenePath}. Phone API = {settings.deviceApiUrl}. Press Play.");
            _ = palette;
        }

        // ------------------------------------------------------------------ assets

        static ArtPalette BuildPalette()
        {
            var p = AssetDatabase.LoadAssetAtPath<ArtPalette>(PalettePath);
            if (p == null) { p = ScriptableObject.CreateInstance<ArtPalette>(); AssetDatabase.CreateAsset(p, PalettePath); }
            var before = Materials(p).Where(m => m != null).ToList();
            p.FillMissing(); // creates missing materials and re-applies every colour
            foreach (var m in Materials(p))
            {
                if (m != null) EditorUtility.SetDirty(m);
                if (m == null || before.Contains(m) || AssetDatabase.Contains(m)) continue;
                AssetDatabase.AddObjectToAsset(m, p);
                if (m.mainTexture != null && !AssetDatabase.Contains(m.mainTexture))
                {
                    m.mainTexture.name = m.name + "Tex";
                    AssetDatabase.AddObjectToAsset(m.mainTexture, p);
                }
            }
            EditorUtility.SetDirty(p);
            return p;
        }

        static IEnumerable<Material> Materials(ArtPalette p) =>
            typeof(ArtPalette).GetFields().Where(f => f.FieldType == typeof(Material)).Select(f => (Material)f.GetValue(p));

        static GameSettings BuildSettings()
        {
            var s = AssetDatabase.LoadAssetAtPath<GameSettings>(SettingsPath);
            if (s == null)
            {
                s = ScriptableObject.CreateInstance<GameSettings>();
                var ip = LanIp();
                if (ip != null) s.deviceApiUrl = $"http://{ip}:3000";
                AssetDatabase.CreateAsset(s, SettingsPath);
            }
            return s;
        }

        /// <summary>This PC's Wi-Fi / LAN IPv4, so a phone on the same Wi-Fi can reach the dev API.</summary>
        static string LanIp()
        {
            try
            {
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus == OperationalStatus.Down || ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue; // Mono on Linux reports "Unknown" for up links
                    var n = ni.Name.ToLowerInvariant();
                    if (n.StartsWith("docker") || n.StartsWith("br-") || n.StartsWith("veth") || n.StartsWith("virbr") || n.StartsWith("tun")) continue;
                    foreach (var a in ni.GetIPProperties().UnicastAddresses)
                        if (a.Address.AddressFamily == AddressFamily.InterNetwork)
                        {
                            var ip = a.Address.ToString();
                            if (ip.StartsWith("192.168.") || ip.StartsWith("10.") || ip.StartsWith("172.")) return ip;
                        }
                }
            }
            catch { /* fall back to the default in GameSettings */ }
            return null;
        }

        struct Fonts { public FontAsset regular, bold, tamil, tamilBold; }

        static Fonts BuildFonts()
        {
            var f = new Fonts
            {
                tamil = Font("NotoSansTamil-Regular", null),
                tamilBold = Font("NotoSansTamil-Bold", null),
            };
            f.regular = Font("Outfit-Regular", f.tamil);
            f.bold = Font("Outfit-Bold", f.tamilBold != null ? f.tamilBold : f.tamil);
            return f;
        }

        /// <summary>Dynamic SDF font asset (glyphs added on demand, so Tamil needs no pre-baked atlas).</summary>
        static FontAsset Font(string name, FontAsset fallback)
        {
            string path = $"{FontDir}/{name}.asset";
            var fa = AssetDatabase.LoadAssetAtPath<FontAsset>(path);
            if (fa == null)
            {
                var ttf = AssetDatabase.LoadAssetAtPath<Font>($"Assets/Fonts/{name}.ttf");
                if (ttf == null) { Debug.LogError($"[Dot Board] missing Assets/Fonts/{name}.ttf"); return null; }
                fa = FontAsset.CreateFontAsset(ttf, 90, 9, GlyphRenderMode.SDFAA, 1024, 1024, AtlasPopulationMode.Dynamic, true);
                if (fa == null) { Debug.LogError($"[Dot Board] could not create a font asset from {name}.ttf"); return null; }
                fa.name = name;
                AssetDatabase.CreateAsset(fa, path);
                foreach (var tex in fa.atlasTextures)
                    if (tex != null && !AssetDatabase.Contains(tex)) { tex.name = name + " Atlas"; AssetDatabase.AddObjectToAsset(tex, fa); }
                if (fa.material != null && !AssetDatabase.Contains(fa.material)) { fa.material.name = name + " Material"; AssetDatabase.AddObjectToAsset(fa.material, fa); }
            }
            if (fallback != null)
            {
                fa.fallbackFontAssetTable ??= new List<FontAsset>();
                if (!fa.fallbackFontAssetTable.Contains(fallback)) fa.fallbackFontAssetTable.Add(fallback);
            }
            EditorUtility.SetDirty(fa);
            return fa;
        }

        static PanelSettings BuildPanel(Fonts fonts)
        {
            string themePath = UiDir + "/DotBoardTheme.tss";
            if (!File.Exists(themePath))
            {
                File.WriteAllText(themePath, "@import url(\"unity-theme://default\");\n");
                AssetDatabase.ImportAsset(themePath);
            }
            var theme = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(themePath);

            string textPath = UiDir + "/DotBoardText.asset";
            var text = AssetDatabase.LoadAssetAtPath<PanelTextSettings>(textPath);
            if (text == null) { text = ScriptableObject.CreateInstance<PanelTextSettings>(); AssetDatabase.CreateAsset(text, textPath); }
            text.fallbackFontAssets ??= new List<FontAsset>();
            if (fonts.regular != null && !text.fallbackFontAssets.Contains(fonts.regular)) text.fallbackFontAssets.Insert(0, fonts.regular);
            if (fonts.tamil != null && !text.fallbackFontAssets.Contains(fonts.tamil)) text.fallbackFontAssets.Add(fonts.tamil);
            EditorUtility.SetDirty(text);

            string panelPath = UiDir + "/DotBoardPanel.asset";
            var p = AssetDatabase.LoadAssetAtPath<PanelSettings>(panelPath);
            if (p == null) { p = ScriptableObject.CreateInstance<PanelSettings>(); AssetDatabase.CreateAsset(p, panelPath); }
            p.themeStyleSheet = theme;
            p.textSettings = text;
            p.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            p.referenceResolution = new Vector2Int(1080, 1920);
            p.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            p.match = 0.5f;
            p.clearColor = false;
            EditorUtility.SetDirty(p);
            return p;
        }

        static VolumeProfile BuildPostFx()
        {
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(PostFxPath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, PostFxPath);
            }
            // Night look: glow on lit windows, bulbs and pickups, soft vignette.
            var bloom = Get<Bloom>(profile);
            bloom.threshold.Override(0.8f);
            bloom.intensity.Override(0.9f);
            bloom.scatter.Override(0.55f);
            bloom.highQualityFiltering.Override(false);
            bloom.downscale.Override(BloomDownscaleMode.Quarter);   // cheap on budget phones
            bloom.maxIterations.Override(4);
            var vignette = Get<Vignette>(profile);
            vignette.intensity.Override(0.3f);
            vignette.smoothness.Override(0.5f);
            var color = Get<ColorAdjustments>(profile);
            color.saturation.Override(10f);
            color.contrast.Override(10f);
            color.postExposure.Override(0f);
            EditorUtility.SetDirty(profile);
            return profile;
        }

        static T Get<T>(VolumeProfile profile) where T : VolumeComponent
        {
            if (profile.TryGet<T>(out var c)) return c;
            c = profile.Add<T>(true);
            c.name = typeof(T).Name;
            AssetDatabase.AddObjectToAsset(c, profile);
            return c;
        }

        // ------------------------------------------------------------------ scene

        static void BuildScene(PanelSettings panel, VolumeProfile postFx)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Night food street (the shop's look): slate-blue night, warm key light from the stalls,
            // fog in the sky colour hides where the street is generated.
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.46f, 0.52f, 0.66f);
            RenderSettings.ambientEquatorColor = new Color(0.38f, 0.35f, 0.36f);
            RenderSettings.ambientGroundColor = new Color(0.10f, 0.09f, 0.09f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = Sky;
            RenderSettings.fogStartDistance = 55f;
            RenderSettings.fogEndDistance = 150f;

            var sunGo = new GameObject("Key Light");
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1f, 0.84f, 0.66f);
            sun.intensity = 1.15f;
            sun.shadows = LightShadows.None;
            sunGo.transform.rotation = Quaternion.Euler(42f, -28f, 0f);
            RenderSettings.sun = sun;

            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Sky;
            cam.fieldOfView = 60f;
            cam.nearClipPlane = 0.3f;
            cam.farClipPlane = 220f;
            camGo.transform.position = new Vector3(0, 4.3f, -6.2f);
            var camData = camGo.AddComponent<UniversalAdditionalCameraData>();
            camData.renderPostProcessing = true;
            camGo.AddComponent<AudioListener>();
            camGo.AddComponent<CinemachineBrain>();

            var volGo = new GameObject("Post FX");
            var vol = volGo.AddComponent<Volume>();
            vol.isGlobal = true;
            vol.sharedProfile = postFx;

            var runnerGo = new GameObject("Runner");
            var input = runnerGo.AddComponent<RunnerInput>();
            var runner = runnerGo.AddComponent<RunnerController>();
            runner.input = input;
            var avatarGo = new GameObject("Avatar");
            avatarGo.transform.SetParent(runnerGo.transform, false);
            avatarGo.AddComponent<RunnerAvatar>().runner = runner;

            var trackGo = new GameObject("Track");
            var track = trackGo.AddComponent<TrackStreamer>();
            track.runner = runner;

            var rigGo = new GameObject("Camera Rig");
            rigGo.AddComponent<CameraRig>().runner = runner;

            var audioGo = new GameObject("Audio");
            var audio = audioGo.AddComponent<AudioManager>();
            audio.runner = runner;

            // No EventSystem: in Unity 6, UI Toolkit reads touches through the Input System on its own.
            var uiGo = new GameObject("UI");
            var doc = uiGo.AddComponent<UIDocument>();
            // Set through the serialized field: assigning doc.panelSettings in edit mode was not saved
            // into the scene (the menus then never draw).
            var so = new SerializedObject(doc);
            so.FindProperty("m_PanelSettings").objectReferenceValue = panel;
            so.ApplyModifiedPropertiesWithoutUndo();
            var ui = uiGo.AddComponent<AppUI>();
            ui.panelSettings = panel;

            var appGo = new GameObject("Game App");
            var app = appGo.AddComponent<GameApp>();
            app.runner = runner;
            app.track = track;
            app.ui = ui;
            app.sound = audio;
            app.mainCamera = cam;
            app.sun = sun;

            EditorUtility.SetDirty(doc);
            EditorUtility.SetDirty(ui);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);
            // Unity 6.7 may clear UIDocument.panelSettings when the scene is saved; AppUI.panelSettings
            // (saved fine) puts it back at startup, so the menus always draw.
        }

        static void Folder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            var parent = Path.GetDirectoryName(path).Replace('\\', '/');
            Folder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
