// Cinemachine follow camera (README step 5): behind and above the runner, FOV 60 -> 68 as
// speed rises, small shake on crash. Built at startup so the scene stays simple.
using DotBoard.Runner;
using Unity.Cinemachine;
using UnityEngine;

namespace DotBoard.Game
{
    [DefaultExecutionOrder(80)]
    public sealed class CameraRig : MonoBehaviour
    {
        public RunnerController runner;
        public Vector3 offset = new Vector3(0f, 4.3f, -6.2f);
        public float lookAhead = 9f;
        [Range(0f, 1f)] public float followX = 0.6f;
        [Range(0f, 1f)] public float followY = 0.35f;
        [Range(0f, 1f)] public float followHigh = 0.85f; // roofs and jetpack flight
        public float fovMin = 60f, fovMax = 68f;
        float kick; // short FOV punch on a shawarma catch

        /// <summary>A quick zoom-out punch (shawarma caught).</summary>
        public void Kick(float degrees = 3.5f) => kick = Mathf.Max(kick, degrees);
        public float shakeForce = 0.6f;

        [Header("Menu view (runner idle, facing the camera)")]
        public Vector3 menuOffset = new Vector3(0.7f, 1.35f, 6.6f);
        public Vector3 menuLook = new Vector3(0f, 1.15f, 0f); // body centre: he stands whole inside the home screen window
        public float blendSeconds = 0.6f;

        Transform target, look;
        CinemachineCamera cam;
        CinemachineFollow follow;
        float menu = 1f, menuVel;
        CinemachineImpulseSource impulse;
        float x, y, vx, vy;

        void Awake()
        {
            if (runner == null) runner = FindAnyObjectByType<RunnerController>();
            var main = Camera.main;
            if (main != null && main.GetComponent<CinemachineBrain>() == null) main.gameObject.AddComponent<CinemachineBrain>();

            target = new GameObject("Camera Target").transform;
            target.SetParent(transform, false);
            look = new GameObject("Camera Look").transform;
            look.SetParent(target, false);
            look.localPosition = new Vector3(0, 1f - offset.y * 0f, lookAhead);

            var go = new GameObject("CM Run Camera");
            go.transform.SetParent(transform, false);
            cam = go.AddComponent<CinemachineCamera>();
            cam.Follow = target;
            cam.LookAt = look;
            var lens = cam.Lens;
            lens.FieldOfView = fovMin;
            lens.NearClipPlane = 0.3f;
            lens.FarClipPlane = 220f;
            cam.Lens = lens;

            follow = go.AddComponent<CinemachineFollow>();
            follow.FollowOffset = offset;
            var ts = follow.TrackerSettings;
            ts.BindingMode = Unity.Cinemachine.TargetTracking.BindingMode.WorldSpace;
            ts.PositionDamping = Vector3.zero; // the target is already smoothed; no z lag = no jitter
            follow.TrackerSettings = ts;

            var aim = go.AddComponent<CinemachineRotationComposer>();
            aim.Damping = Vector2.zero;

            go.AddComponent<CinemachineImpulseListener>();
            impulse = go.AddComponent<CinemachineImpulseSource>();

            if (runner != null) runner.RunEvent += OnRunEvent;
        }

        void OnDestroy() { if (runner != null) runner.RunEvent -= OnRunEvent; }

        void OnRunEvent(RunEvent e)
        {
            if (e.Kind == RunEventKind.Crash && e.Crash != CrashKind.None && e.Crash != CrashKind.TimeUp && impulse != null)
                impulse.GenerateImpulseWithForce(shakeForce);
        }

        void LateUpdate()
        {
            if (runner == null) return;
            // menu <-> run camera: swing from in front of the runner to behind him
            menu = Mathf.SmoothDamp(menu, runner.Mode == RunMode.Idle ? 1f : 0f, ref menuVel, blendSeconds * 0.5f, Mathf.Infinity, Time.unscaledDeltaTime);
            float e = menu * menu * (3 - 2 * menu);
            if (follow != null) follow.FollowOffset = Vector3.Lerp(offset, menuOffset, e);
            look.localPosition = Vector3.Lerp(new Vector3(0, 1f, lookAhead), menuLook, e);
            Vector3 p = runner.transform.position;
            x = Mathf.SmoothDamp(x, p.x * followX, ref vx, 0.08f);
            // jumps barely move the camera; riding a roof or flying lifts it almost all the way
            var vis = runner.Visual;
            float lifted = vis.Flying ? p.y : (float)vis.Floor;
            y = Mathf.SmoothDamp(y, (p.y - lifted) * followY + lifted * followHigh, ref vy, vis.Flying ? 0.35f : 0.16f);
            target.position = new Vector3(x, y, p.z);

            if (runner.Motor != null)
            {
                var c = runner.Config;
                // widen the lens from the start speed up to the speed ~2 minutes in (any curve shape;
                // never 0/0: a NaN field of view draws an empty sky)
                double v0 = c.speed.@base, v1 = c.speed.@base + c.speed.gain + c.speed.drift * 120;
                float k = v1 - v0 > 0.5 ? Mathf.Clamp01((float)((runner.Motor.Speed - v0) / (v1 - v0))) : 0f;
                var lens = cam.Lens;
                kick = Mathf.MoveTowards(kick, 0, Time.deltaTime * 14f);
                lens.FieldOfView = Mathf.Lerp(fovMin, fovMax, k) + kick;
                cam.Lens = lens;
            }
        }
    }
}
