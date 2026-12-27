// Reads swipes (touch, or mouse drag in the editor) and arrow keys / WASD with the Input System.
// Actions are queued in Update and drained by RunnerController in FixedUpdate,
// so a press between two fixed steps is never lost.
using System.Collections.Generic;
using DotBoard.Runner;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DotBoard.Game
{
    public sealed class RunnerInput : MonoBehaviour
    {
        [Tooltip("Swipe distance that triggers an action, as a fraction of the screen's short side.")]
        [Range(0.02f, 0.2f)] public float swipeThreshold = 0.06f;
        [Tooltip("Treat a left-mouse drag as a swipe (handy in the editor).")]
        public bool mouseSwipes = true;

        readonly Queue<RunnerAction> queue = new Queue<RunnerAction>(8);
        Vector2 swipeStart;
        bool swipeActive, swipeFired;

        /// <summary>Next queued action, or None.</summary>
        public RunnerAction Dequeue() => queue.Count > 0 ? queue.Dequeue() : RunnerAction.None;
        public void Clear() => queue.Clear();

        void Push(RunnerAction a) { if (queue.Count < 8) queue.Enqueue(a); }

        void Update()
        {
            ReadKeyboard();
            if (!ReadPointer(Touchscreen.current?.primaryTouch.press, Touchscreen.current?.primaryTouch.position) && mouseSwipes)
                ReadPointer(Mouse.current?.leftButton, Mouse.current?.position);
        }

        void ReadKeyboard()
        {
            var k = Keyboard.current;
            if (k == null) return;
            if (k.leftArrowKey.wasPressedThisFrame || k.aKey.wasPressedThisFrame) Push(RunnerAction.Left);
            if (k.rightArrowKey.wasPressedThisFrame || k.dKey.wasPressedThisFrame) Push(RunnerAction.Right);
            if (k.upArrowKey.wasPressedThisFrame || k.wKey.wasPressedThisFrame || k.spaceKey.wasPressedThisFrame) Push(RunnerAction.Jump);
            if (k.downArrowKey.wasPressedThisFrame || k.sKey.wasPressedThisFrame) Push(RunnerAction.Roll);
        }

        /// <summary>One action per swipe, fired as soon as the finger passes the threshold (no wait for release).</summary>
        bool ReadPointer(UnityEngine.InputSystem.Controls.ButtonControl press, UnityEngine.InputSystem.Controls.Vector2Control pos)
        {
            if (press == null || pos == null) return false;

            if (press.wasPressedThisFrame) { swipeStart = pos.ReadValue(); swipeActive = true; swipeFired = false; }
            if (!press.isPressed) { bool was = swipeActive; swipeActive = false; return was; }
            if (!swipeActive || swipeFired) return true;

            Vector2 d = pos.ReadValue() - swipeStart;
            float min = Mathf.Min(Screen.width, Screen.height) * swipeThreshold;
            if (d.sqrMagnitude < min * min) return true;

            swipeFired = true;
            if (Mathf.Abs(d.x) > Mathf.Abs(d.y)) Push(d.x < 0 ? RunnerAction.Left : RunnerAction.Right);
            else Push(d.y > 0 ? RunnerAction.Jump : RunnerAction.Roll); // screen y grows upward
            return true;
        }
    }
}
