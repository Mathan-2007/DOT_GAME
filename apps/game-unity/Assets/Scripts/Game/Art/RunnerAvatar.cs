// The delivery boy (README step 5): orange cap and tee, gold delivery bag with an orange dot.
// Built from primitives at startup and animated procedurally from the runner's state:
// run cycle phase comes from distance travelled (never frame time), so legs match the ground.
using DotBoard.Runner;
using UnityEngine;
using UnityEngine.Rendering;

namespace DotBoard.Game.Art
{
    public sealed class RunnerAvatar : MonoBehaviour
    {
        public RunnerController runner;
        public float strideMeters = 2.4f;

        Transform body, pelvis, torso, head, legL, legR, armL, armR, shadow;
        float crashT = -1, leanVel, lean, rollSpin;

        void Awake()
        {
            if (runner == null) runner = GetComponentInParent<RunnerController>();
            Build();
            if (runner != null)
            {
                runner.RunStarted += _ => { crashT = -1; rollSpin = 0; };
                runner.RunEvent += e => { if (e.Kind == RunEventKind.Crash && e.Crash != CrashKind.None && e.Crash != CrashKind.TimeUp) crashT = 0; };
            }
        }

        static Transform Part(Transform parent, PrimitiveType type, Vector3 pos, Vector3 size, Material m, string name)
        {
            var go = GameObject.CreatePrimitive(type);
            Destroy(go.GetComponent<Collider>());
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = size;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.lightProbeUsage = LightProbeUsage.Off;
            return go.transform;
        }

        static Transform Pivot(Transform parent, string name, Vector3 pos)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = pos;
            return t;
        }

        void Build()
        {
            var p = ArtPalette.Get();
            body = Pivot(transform, "Body", Vector3.zero);
            pelvis = Pivot(body, "Pelvis", new Vector3(0, 0.95f, 0));

            legL = Pivot(pelvis, "LegL", new Vector3(-0.15f, 0, 0));
            legR = Pivot(pelvis, "LegR", new Vector3(0.15f, 0, 0));
            foreach (var leg in new[] { legL, legR })
            {
                Part(leg, PrimitiveType.Cube, new Vector3(0, -0.45f, 0), new Vector3(0.2f, 0.85f, 0.22f), p.navy, "Leg");
                Part(leg, PrimitiveType.Cube, new Vector3(0, -0.9f, 0.06f), new Vector3(0.22f, 0.12f, 0.34f), p.white, "Shoe");
            }

            torso = Pivot(pelvis, "Torso", Vector3.zero);
            Part(torso, PrimitiveType.Cube, new Vector3(0, 0.32f, 0), new Vector3(0.5f, 0.62f, 0.3f), p.capOrange, "Tee");
            Part(torso, PrimitiveType.Cube, new Vector3(0, 0.02f, 0), new Vector3(0.48f, 0.08f, 0.3f), p.navy, "Belt");
            // gold delivery bag with an orange dot, on the back (runner faces +z)
            Part(torso, PrimitiveType.Cube, new Vector3(0, 0.38f, -0.33f), new Vector3(0.52f, 0.5f, 0.36f), p.bagGold, "Bag");
            var dot = Part(torso, PrimitiveType.Cylinder, new Vector3(0, 0.4f, -0.52f), new Vector3(0.22f, 0.01f, 0.22f), p.orange, "BagDot");
            dot.localEulerAngles = new Vector3(90, 0, 0);
            Part(torso, PrimitiveType.Cube, new Vector3(-0.18f, 0.5f, -0.1f), new Vector3(0.05f, 0.45f, 0.3f), p.slate, "StrapL");
            Part(torso, PrimitiveType.Cube, new Vector3(0.18f, 0.5f, -0.1f), new Vector3(0.05f, 0.45f, 0.3f), p.slate, "StrapR");

            armL = Pivot(torso, "ArmL", new Vector3(-0.32f, 0.56f, 0));
            armR = Pivot(torso, "ArmR", new Vector3(0.32f, 0.56f, 0));
            foreach (var arm in new[] { armL, armR })
            {
                Part(arm, PrimitiveType.Cube, new Vector3(0, -0.12f, 0), new Vector3(0.16f, 0.26f, 0.18f), p.capOrange, "Sleeve");
                Part(arm, PrimitiveType.Cube, new Vector3(0, -0.38f, 0), new Vector3(0.12f, 0.3f, 0.13f), p.skin, "Forearm");
            }

            head = Pivot(torso, "Head", new Vector3(0, 0.72f, 0));
            Part(head, PrimitiveType.Cube, new Vector3(0, 0.14f, 0), new Vector3(0.3f, 0.32f, 0.3f), p.skin, "Face");
            Part(head, PrimitiveType.Cube, new Vector3(0, 0.33f, -0.01f), new Vector3(0.33f, 0.12f, 0.33f), p.capOrange, "Cap");
            Part(head, PrimitiveType.Cube, new Vector3(0, 0.29f, 0.22f), new Vector3(0.3f, 0.03f, 0.18f), p.capOrange, "Brim");
            Part(head, PrimitiveType.Cube, new Vector3(0, 0.15f, 0.155f), new Vector3(0.2f, 0.04f, 0.01f), p.slate, "Eyes");

            // blob shadow (README: blob shadows, no real-time shadow cost)
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Destroy(q.GetComponent<Collider>());
            q.name = "BlobShadow";
            shadow = q.transform;
            shadow.SetParent(transform, false);
            shadow.localRotation = Quaternion.Euler(90, 0, 0);
            var sr = q.GetComponent<MeshRenderer>();
            sr.sharedMaterial = p.blobShadow;
            sr.shadowCastingMode = ShadowCastingMode.Off;
        }

        void LateUpdate()
        {
            if (runner == null || runner.Session == null) return;
            var m = runner.Motor;
            var s = runner.Visual;
            float dt = Time.deltaTime;

            // menu: the camera is in front of him, so he already faces it
            if (runner.Mode == RunMode.Idle) { IdlePose(); return; }

            // shadow stays on the ground and shrinks while airborne
            float air = Mathf.Clamp01((float)s.Y / 1.5f);
            shadow.position = new Vector3(transform.position.x, 0.02f, transform.position.z);
            shadow.localScale = Vector3.one * Mathf.Lerp(0.95f, 0.55f, air);

            // lean into lane changes
            float targetLean = (float)(RunnerMotor.LaneX[s.Lane] - s.X) * -9f;
            lean = Mathf.SmoothDamp(lean, targetLean, ref leanVel, 0.06f);

            if (crashT >= 0)
            {
                crashT += dt;
                float k = Mathf.Clamp01(crashT / 0.35f);
                body.localRotation = Quaternion.Euler(-85f * k, 0, 0);
                body.localPosition = new Vector3(0, Mathf.Sin(k * Mathf.PI) * 0.25f, -0.4f * k);
                Pose(-40, 40, 60, 60, 0);
                return;
            }

            float phase = (float)(s.Z / strideMeters) * Mathf.PI * 2f;
            if (s.Rolling)
            {
                rollSpin += dt * 360f / (float)RunnerMotor.RollTime;
                body.localRotation = Quaternion.Euler(rollSpin % 360f, 0, lean);
                body.localPosition = new Vector3(0, 0.45f, 0);
                body.localScale = new Vector3(1, 0.6f, 1);
                Pose(-80, -80, 90, 90, 0);
            }
            else if (s.Airborne)
            {
                rollSpin = 0;
                body.localRotation = Quaternion.Euler(8, 0, lean);
                body.localPosition = Vector3.zero;
                body.localScale = Vector3.one;
                Pose(-55, -20, -150, -150, 0);
            }
            else
            {
                rollSpin = 0;
                float swing = Mathf.Sin(phase);
                body.localRotation = Quaternion.Euler(10, 0, lean);
                body.localPosition = new Vector3(0, Mathf.Abs(Mathf.Cos(phase)) * 0.07f, 0);
                body.localScale = Vector3.one;
                Pose(swing * 40f, -swing * 40f, -swing * 45f, swing * 45f, Mathf.Sin(phase * 2) * 2f);
            }
        }

        /// <summary>Standing on the menu: breathing, a little sway, a wave now and then.</summary>
        void IdlePose()
        {
            crashT = -1; rollSpin = 0;
            float t = Time.unscaledTime;
            body.localRotation = Quaternion.Euler(0, 0, Mathf.Sin(t * 1.3f) * 2f);
            body.localPosition = new Vector3(0, Mathf.Sin(t * 2.6f) * 0.015f, 0);
            body.localScale = Vector3.one;
            shadow.position = new Vector3(transform.position.x, 0.02f, transform.position.z);
            shadow.localScale = Vector3.one * 0.95f;
            float wave = Mathf.Repeat(t, 5f) < 1.4f ? Mathf.Sin(Mathf.Repeat(t, 5f) * Mathf.PI * 4f) * 25f : 0f;
            float armUp = Mathf.Repeat(t, 5f) < 1.4f ? -160f : 0f;
            Pose(0, 0, Mathf.Sin(t * 1.3f) * 4f, armUp, Mathf.Sin(t * 0.9f) * 6f);
            armR.localRotation = Quaternion.Euler(armUp, 0, 6 + wave);
        }

        void Pose(float legLx, float legRx, float armLx, float armRx, float torsoTwist)
        {
            legL.localRotation = Quaternion.Euler(legLx, 0, 0);
            legR.localRotation = Quaternion.Euler(legRx, 0, 0);
            armL.localRotation = Quaternion.Euler(armLx, 0, -6);
            armR.localRotation = Quaternion.Euler(armRx, 0, 6);
            torso.localRotation = Quaternion.Euler(0, torsoTwist, 0);
        }
    }
}
