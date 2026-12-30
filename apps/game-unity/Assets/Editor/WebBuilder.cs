// Builds the web version (iPhone and any browser), served by the API at /play/.
// Menu: Dot Board > Build Web.  Batch:
//   Unity -batchmode -quit -projectPath apps/game-unity -buildTarget WebGL -executeMethod DotBoard.EditorTools.WebBuilder.Build
// Env (optional): DOTBOARD_WEB=/path/out (default Builds/Web)   DOTBOARD_VERSION=1.0.0
// Release: zip the folder's contents as DotBoardWeb.zip and attach it to the GitHub release (like the APK);
// the Render build unpacks it into apps/api/web (see render.yaml, scripts/fetch-web.sh).
// Page: Assets/WebGLTemplates/DotBoard (loading screen, iPhone full screen, Home Screen icon).
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;

namespace DotBoard.EditorTools
{
    public static class WebBuilder
    {
        [MenuItem("Dot Board/Build Web")]
        static void BuildFromMenu()
        {
            var path = Build(Path.Combine(ProjectRoot, "Builds", "Web"));
            if (path != null) EditorUtility.RevealInFinder(path);
        }

        /// <summary>Batch entry point.</summary>
        public static void Build()
        {
            var output = Environment.GetEnvironmentVariable("DOTBOARD_WEB");
            var path = Build(string.IsNullOrEmpty(output) ? Path.Combine(ProjectRoot, "Builds", "Web") : output);
            if (Application.isBatchMode) EditorApplication.Exit(path != null ? 0 : 1);
        }

        static string ProjectRoot => Path.GetDirectoryName(Application.dataPath);

        static string Build(string output)
        {
            var web = NamedBuildTarget.WebGL;
            PlayerSettings.productName = ApkBuilder.ProductName;
            PlayerSettings.companyName = "Dot Board";
            var v = Environment.GetEnvironmentVariable("DOTBOARD_VERSION");
            PlayerSettings.bundleVersion = string.IsNullOrWhiteSpace(v) ? "1.0.0" : v.Trim();

            PlayerSettings.WebGL.template = "PROJECT:DotBoard";
            // .gz files, served with Content-Encoding: gzip by the API (no slow unpacking in JavaScript)
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
            PlayerSettings.WebGL.decompressionFallback = false;
            PlayerSettings.WebGL.nameFilesAsHashes = true;    // new build = new file names: phones never mix old and new files
            PlayerSettings.WebGL.dataCaching = true;          // second open loads from the phone, not the internet
            PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.ExplicitlyThrownExceptionsOnly;
            PlayerSettings.WebGL.initialMemorySize = 64;
            PlayerSettings.WebGL.maximumMemorySize = 1024;    // iPhone Safari closes pages that grow too big
            PlayerSettings.SetGraphicsAPIs(BuildTarget.WebGL, new[] { GraphicsDeviceType.OpenGLES3 }); // WebGL 2
            PlayerSettings.SetManagedStrippingLevel(web, ManagedStrippingLevel.Low);
            // iPhones read ASTC textures directly; DXT would be unpacked at load (slow, memory hungry)
            EditorUserBuildSettings.webGLBuildSubtarget = WebGLTextureSubtarget.ASTC;

            if (Directory.Exists(output)) Directory.Delete(output, true);
            Directory.CreateDirectory(output);
            var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = output,
                target = BuildTarget.WebGL,
                targetGroup = BuildTargetGroup.WebGL,
                options = BuildOptions.None,
            });
            var sum = report.summary;
            if (sum.result != BuildResult.Succeeded)
            {
                Debug.LogError($"[Dot Board] Web build {sum.result}: {sum.totalErrors} errors.");
                return null;
            }
            long bytes = Directory.GetFiles(output, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length);
            Debug.Log($"[Dot Board] Web built: {output} ({bytes / 1048576f:0.0} MB download)");
            return output;
        }
    }
}
