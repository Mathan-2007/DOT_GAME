// Menu: Dot Board > Create Runner Sandbox Scene
// Builds Assets/Scenes/RunnerSandbox.unity: track, runner (capsule placeholder), chase camera,
// light and debug HUD, wired together, and adds it to the build's scene list.
using System.Linq;
using DotBoard.Game;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace DotBoard.EditorTools
{
    public static class RunnerSandboxBuilder
    {
        const string ScenePath = "Assets/Scenes/RunnerSandbox.unity";

        [MenuItem("Dot Board/Create Runner Sandbox Scene")]
        public static void Create()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (System.IO.File.Exists(ScenePath) &&
                !EditorUtility.DisplayDialog("Runner sandbox", ScenePath + " exists. Rebuild it?", "Rebuild", "Cancel")) return;

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Night-ish lighting placeholder (real look is step 5).
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.35f, 0.33f, 0.38f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.07f, 0.09f, 0.12f);
            RenderSettings.fogStartDistance = 60f;
            RenderSettings.fogEndDistance = 150f;

            var light = new GameObject("Moon Light").AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = new Color(1f, 0.92f, 0.82f);
            light.intensity = 1.1f;
            light.shadows = LightShadows.Soft;
            light.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

            // Runner: root moves on the track; Body child is the visible mesh (feet at y = 0).
            var runnerGo = new GameObject("Runner");
            var bodyGo = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            bodyGo.name = "Body";
            Object.DestroyImmediate(bodyGo.GetComponent<Collider>());
            bodyGo.transform.SetParent(runnerGo.transform, false);
            bodyGo.transform.localScale = new Vector3(0.7f, 0.9f, 0.7f); // 1.8 m tall
            bodyGo.transform.localPosition = new Vector3(0f, 0.9f, 0f);
            if (!AssetDatabase.IsValidFolder("Assets/Scenes")) AssetDatabase.CreateFolder("Assets", "Scenes");
            const string matPath = "Assets/Scenes/RunnerSandbox_Runner.mat";
            var orange = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (orange == null)
            {
                orange = new Material(SandboxTrack.MakeMaterial(new Color(0.95f, 0.42f, 0.13f))); // #F26A21
                AssetDatabase.CreateAsset(orange, matPath);
            }
            bodyGo.GetComponent<Renderer>().sharedMaterial = orange;

            var input = runnerGo.AddComponent<RunnerInput>();
            var runner = runnerGo.AddComponent<RunnerController>();
            runner.input = input;
            runner.body = bodyGo.transform;

            var track = new GameObject("Sandbox Track").AddComponent<SandboxTrack>();
            track.runner = runnerGo.transform;

            var cam = new GameObject("Main Camera") { tag = "MainCamera" };
            var camera = cam.AddComponent<Camera>();
            camera.fieldOfView = 60f;
            camera.nearClipPlane = 0.3f;
            camera.farClipPlane = 200f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = RenderSettings.fogColor;
            cam.AddComponent<AudioListener>();
            cam.AddComponent<ChaseCamera>().target = runnerGo.transform;
            cam.transform.position = new Vector3(0f, 3.4f, -6.5f);

            new GameObject("Debug HUD").AddComponent<RunnerDebugHud>().runner = runner;

            EditorSceneManager.SaveScene(scene, ScenePath);

            var list = EditorBuildSettings.scenes.ToList();
            if (!list.Any(s => s.path == ScenePath))
            {
                list.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
                EditorBuildSettings.scenes = list.ToArray();
            }
            Debug.Log("[Dot Board] Created " + ScenePath + ". Press Play.");
        }
    }
}
