// Developer overlay for the runner sandbox. R restarts the run, P pauses.
// Not the real HUD (that is UI Toolkit in step 7).
using UnityEngine;
using UnityEngine.InputSystem;

namespace DotBoard.Game
{
    public sealed class RunnerDebugHud : MonoBehaviour
    {
        public RunnerController runner;
        GUIStyle style;
        float fps;

        void Update()
        {
            fps = Mathf.Lerp(fps, 1f / Mathf.Max(Time.unscaledDeltaTime, 1e-4f), 0.05f);
            var k = Keyboard.current;
            if (k == null || runner == null) return;
            if (k.rKey.wasPressedThisFrame) runner.BeginRun(runner.Config);
            if (k.pKey.wasPressedThisFrame) Time.timeScale = Time.timeScale == 0f ? 1f : 0f;
        }

        void OnGUI()
        {
            if (runner == null || runner.Motor == null) return;
            style ??= new GUIStyle(GUI.skin.label) { fontSize = Mathf.Max(14, Screen.height / 40), richText = true };
            var m = runner.Motor;
            string pose = m.Airborne ? "JUMP" : m.Rolling ? "ROLL" : "RUN";
            GUI.Label(new Rect(12, 8, Screen.width, Screen.height),
                $"<b>t</b> {m.RunTime:0.00}s   <b>speed</b> {m.Speed:0.0} m/s   <b>dist</b> {m.Z:0.0} m\n" +
                $"<b>lane</b> {m.Lane}   <b>x</b> {m.X:0.00}   <b>y</b> {m.Y:0.00}   <b>{pose}</b>\n" +
                $"{fps:0} fps   fixed {1f / Time.fixedDeltaTime:0} Hz\n" +
                "<size=80%>←→ / A D / swipe: lane   ↑ W Space: jump   ↓ S: roll   R: restart   P: pause</size>",
                style);
        }
    }
}
