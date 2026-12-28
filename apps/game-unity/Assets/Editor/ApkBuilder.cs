// Builds the signed Android APK: "Dot Board", com.dotboard.runner, icon from Assets/Art/AppIcon.png.
// Menu: Dot Board > Build APK.  Batch:
//   Unity -batchmode -quit -projectPath apps/game-unity -executeMethod DotBoard.EditorTools.ApkBuilder.Build
// Env (optional): DOTBOARD_API_URLS="http://192.168.1.5:3000,http://10.0.0.2:3000"  (default: every LAN address of this PC)
//                 DOTBOARD_APK=/path/out.apk   DOTBOARD_VERSION=1.0.0   DOTBOARD_VERSION_CODE=1
// Signing: Signing/signing.json next to Assets/ (gitignored): {"keystore":"dotboard.keystore","alias":"dotboard",
//          "storePass":"...","keyPass":"..."}. BACK IT UP: Android only installs updates signed with the same key.
using System;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using DotBoard.Game;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace DotBoard.EditorTools
{
    public static class ApkBuilder
    {
        public const string ProductName = "Dot Board";
        public const string AppId = "com.dotboard.runner";
        const string SettingsPath = "Assets/Resources/GameSettings.asset";

        [Serializable] class Signing { public string keystore; public string alias; public string storePass; public string keyPass; }

        [MenuItem("Dot Board/Build APK")]
        static void BuildFromMenu()
        {
            var path = Build(Path.Combine(ProjectRoot, "Builds", "DotBoard.apk"));
            if (path != null) EditorUtility.RevealInFinder(path);
        }

        /// <summary>Batch entry point.</summary>
        public static void Build()
        {
            var output = Environment.GetEnvironmentVariable("DOTBOARD_APK");
            var path = Build(string.IsNullOrEmpty(output) ? Path.Combine(ProjectRoot, "Builds", "DotBoard.apk") : output);
            if (Application.isBatchMode) EditorApplication.Exit(path != null ? 0 : 1);
        }

        static string ProjectRoot => Path.GetDirectoryName(Application.dataPath);

        static string Build(string output)
        {
            var android = NamedBuildTarget.Android;
            AppIcons.Apply();
            PlayerSettings.productName = ProductName;
            PlayerSettings.companyName = "Dot Board";
            PlayerSettings.SetApplicationIdentifier(android, AppId);
            PlayerSettings.bundleVersion = Env("DOTBOARD_VERSION", "1.0.0");
            PlayerSettings.Android.bundleVersionCode = int.Parse(Env("DOTBOARD_VERSION_CODE", "1"));
            PlayerSettings.SetScriptingBackend(android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64 | AndroidArchitecture.ARMv7;
            PlayerSettings.insecureHttpOption = InsecureHttpOption.AlwaysAllowed; // Part 4: HTTPS only
            EditorUserBuildSettings.buildAppBundle = false;

            // Signing
            var signPath = Path.Combine(ProjectRoot, "Signing", "signing.json");
            if (!File.Exists(signPath)) { Debug.LogError($"[Dot Board] No {signPath}. Make a keystore first (see apps/game-unity/README.md)."); return null; }
            var sign = JsonUtility.FromJson<Signing>(File.ReadAllText(signPath));
            var ks = Path.IsPathRooted(sign.keystore) ? sign.keystore : Path.Combine(ProjectRoot, "Signing", sign.keystore);
            PlayerSettings.Android.useCustomKeystore = true;
            PlayerSettings.Android.keystoreName = ks;
            PlayerSettings.Android.keystorePass = sign.storePass;
            PlayerSettings.Android.keyaliasName = sign.alias;
            PlayerSettings.Android.keyaliasPass = sign.keyPass;

            // Server addresses the phone tries (first that answers /health wins)
            var urls = Env("DOTBOARD_API_URLS", "").Split(',').Select(u => u.Trim().TrimEnd('/')).Where(u => u.StartsWith("http")).ToList();
            if (urls.Count == 0) urls = LanIps().Select(ip => $"http://{ip}:3000").ToList();
            var settings = AssetDatabase.LoadAssetAtPath<GameSettings>(SettingsPath);
            if (settings == null) { Debug.LogError("[Dot Board] Run Dot Board > Build Game Scene first."); return null; }
            if (urls.Count > 0)
            {
                settings.deviceApiUrl = urls[0];
                settings.extraApiUrls = urls.Skip(1).ToArray();
            }
            settings.allowServerOverride = true;
            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssets();

            Directory.CreateDirectory(Path.GetDirectoryName(output));
            var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = output,
                target = BuildTarget.Android,
                targetGroup = BuildTargetGroup.Android,
                options = BuildOptions.None,
            });
            var sum = report.summary;
            if (sum.result != BuildResult.Succeeded)
            {
                Debug.LogError($"[Dot Board] APK build {sum.result}: {sum.totalErrors} errors.");
                return null;
            }
            Debug.Log($"[Dot Board] APK built: {output} ({sum.totalSize / 1048576f:0.0} MB). Servers: {string.Join(", ", urls)}");
            return output;
        }

        static string Env(string key, string fallback)
        {
            var v = Environment.GetEnvironmentVariable(key);
            return string.IsNullOrWhiteSpace(v) ? fallback : v.Trim();
        }

        /// <summary>Every up, non-loopback IPv4 of this PC (Wi-Fi first), for phones on the same network.</summary>
        static string[] LanIps()
        {
            try
            {
                return NetworkInterface.GetAllNetworkInterfaces()
                    .Where(n => n.OperationalStatus != OperationalStatus.Down && n.NetworkInterfaceType != NetworkInterfaceType.Loopback
                                && !n.Name.StartsWith("docker") && !n.Name.StartsWith("br-") && !n.Name.StartsWith("veth"))
                    .OrderBy(n => n.Name.StartsWith("wl") || n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 ? 0 : 1)
                    .SelectMany(n => n.GetIPProperties().UnicastAddresses)
                    .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork && !a.Address.ToString().StartsWith("127.") && !a.Address.ToString().StartsWith("169.254."))
                    .Select(a => a.Address.ToString()).Distinct().ToArray();
            }
            catch { return new string[0]; }
        }
    }
}
