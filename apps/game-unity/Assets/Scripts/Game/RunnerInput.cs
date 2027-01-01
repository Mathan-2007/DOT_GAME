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
        bool swipeActive;
        int lastDir = -1; // this touch's last swipe: 0 left, 1 right, 2 up, 3 down (-1 = none yet)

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

        static readonly Vector2[] DirVec = { Vector2.left, Vector2.right, Vector2.up, Vector2.down };
        static readonly RunnerAction[] DirAction = { RunnerAction.Left, RunnerAction.Right, RunnerAction.Jump, RunnerAction.Roll };

        /// <summary>Fires as soon as the finger passes the threshold (no wait for release). One finger can chain
        /// moves without lifting (left-right-left for a zigzag of coins): keeping on in the same direction never
        /// fires twice, a clear turn (well past the threshold, mostly along the new direction) fires again.</summary>
        bool ReadPointer(UnityEngine.InputSystem.Controls.ButtonControl press, UnityEngine.InputSystem.Controls.Vector2Control pos)
        {
            if (press == null || pos == null) return false;

            if (press.wasPressedThisFrame) { swipeStart = pos.ReadValue(); swipeActive = true; lastDir = -1; }
            if (!press.isPressed) { bool was = swipeActive; swipeActive = false; return was; }
            if (!swipeActive) return true;

            Vector2 p = pos.ReadValue(), d = p - swipeStart;
            float min = Mathf.Min(Screen.width, Screen.height) * swipeThreshold;
            if (lastDir >= 0)
            {
                // follow the finger while it keeps going the way it last swiped: the turn is measured from its far point
                float along = Vector2.Dot(d, DirVec[lastDir]);
                if (along > 0) { swipeStart += DirVec[lastDir] * along; d = p - swipeStart; }
                min *= 1.2f;
            }
            if (d.sqrMagnitude < min * min) return true;

            bool horizontal = Mathf.Abs(d.x) > Mathf.Abs(d.y);
            int dir = horizontal ? (d.x < 0 ? 0 : 1) : (d.y > 0 ? 2 : 3); // screen y grows upward
            if (lastDir >= 0)
            {
                float major = horizontal ? Mathf.Abs(d.x) : Mathf.Abs(d.y), minor = horizontal ? Mathf.Abs(d.y) : Mathf.Abs(d.x);
                if (dir == lastDir || major < 2f * minor) { swipeStart = p; return true; } // drift, not a new swipe
            }
            Push(DirAction[dir]);
            lastDir = dir;
            swipeStart = p;
            return true;
        }
    }
}
