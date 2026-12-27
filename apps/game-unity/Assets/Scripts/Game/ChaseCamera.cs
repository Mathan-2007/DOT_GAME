// Simple behind-the-runner camera until the Cinemachine rig in step 5.
// Z is locked to the runner (no lag = no jitter); X and Y follow softly.
using UnityEngine;

namespace DotBoard.Game
{
    [DefaultExecutionOrder(100)] // after RunnerController.Update
    public sealed class ChaseCamera : MonoBehaviour
    {
        public Transform target;
        public Vector3 offset = new Vector3(0f, 3.4f, -6.5f);
        [Range(0f, 1f)] public float followX = 0.65f;
        [Range(0f, 1f)] public float followY = 0.35f;
        public float smoothTime = 0.08f;
        public float lookAhead = 8f;

        float x, y, vx, vy;

        void Start() { if (target != null) { x = target.position.x * followX; y = target.position.y * followY; } }

        void LateUpdate()
        {
            if (target == null) return;
            Vector3 t = target.position;
            x = Mathf.SmoothDamp(x, t.x * followX, ref vx, smoothTime);
            y = Mathf.SmoothDamp(y, t.y * followY, ref vy, smoothTime * 2f);
            transform.position = new Vector3(x + offset.x, y + offset.y, t.z + offset.z);
            transform.LookAt(new Vector3(x, 1f + y, t.z + lookAhead));
        }
    }
}
