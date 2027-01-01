// The delivery boy (README step 5): orange cap and tee, gold delivery bag with an orange dot.
// Built from primitives at startup and animated procedurally from the runner's state:
// run cycle: a natural ~2 strides/s cadence that rises gently over the run (visual only).
// Power-ups show on him: jetpack on the back (flames, superhero flying pose), glowing spring
// shoes (a front flip on every high jump), a magnet held up high, a shield bubble around him.
// Each one blinks during its last 2 seconds so the player knows it is about to run out.
// Accents: a pull-up when climbing onto a roof (eased, never a pop), a squash on every landing, and a
// wobble with flailing arms when bouncing off the side of a vehicle.
using DotBoard.Runner;
using DotBoard.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace DotBoard.Game.Art
{
    public sealed class RunnerAvatar : MonoBehaviour
    {
        public RunnerController runner;
        public float strideMeters = 2.4f; // (unused since the cadence became time-based)
        float runPhase; double lastRunTime;

        Transform body, pelvis, torso, head, legL, legR, armL, armR, kneeL, kneeR, elbowL, elbowR, shadow;
        float crashT = -1, leanVel, lean, rollSpin;

        // power-up gear
        GameObject jetpack, shoesL, shoesR, magnet, bubble;
        ParticleSystem flameL, flameR;
        Material bubbleMat;
        float bubblePop = -1, pickupPunch = -1, flyBlend, flyVel;
        float climbT = -1, climbRise, landT = -1, stumbleT = -1, stumbleDir = 1;
        bool wasAirborne;

        void Awake()
        {
            if (runner == null) runner = GetComponentInParent<RunnerController>();
            Build();
            if (runner != null)
            {
                runner.RunStarted += _ => { crashT = -1; rollSpin = 0; climbT = landT = stumbleT = -1; };
                runner.Revived += _ => { crashT = -1; rollSpin = 0; climbT = landT = stumbleT = -1; };
                runner.RunEvent += e =>
                {
                    if (e.Kind == RunEventKind.Crash && e.Crash != CrashKind.None && e.Crash != CrashKind.TimeUp) crashT = 0;
                    else if (e.Kind == RunEventKind.ShieldSave) bubblePop = 0;   // the bubble bursts
                    else if (e.Kind == RunEventKind.PowerUp) pickupPunch = 0;    // a quick "power up!" stretch
                    else if (e.Kind == RunEventKind.Climb && runner.Motor != null) { climbT = 0; climbRise = (float)runner.Motor.LastClimbRise; }
                    else if (e.Kind == RunEventKind.Stumble && runner.Motor != null) { stumbleT = 0; stumbleDir = e.Lane < runner.Motor.Lane ? 1f : -1f; }
                };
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

        static Material hair, eyeWhite, denim, sole;

        void Build()
        {
            var p = ArtPalette.Get();
            if (hair == null) hair = ArtPalette.Lit("Hair", new Color(0.08f, 0.06f, 0.05f), 0.35f);
            if (eyeWhite == null) eyeWhite = ArtPalette.Lit("EyeWhite", new Color(0.97f, 0.97f, 0.95f), 0.6f);
            if (denim == null) denim = ArtPalette.Lit("Denim", new Color(0.16f, 0.24f, 0.45f), 0.25f);
            if (sole == null) sole = ArtPalette.Lit("Sole", new Color(0.78f, 0.78f, 0.76f), 0.4f);
            var C = PrimitiveType.Capsule; var S = PrimitiveType.Sphere; var B = PrimitiveType.Cube; var Y = PrimitiveType.Cylinder;

            body = Pivot(transform, "Body", Vector3.zero);
            pelvis = Pivot(body, "Pelvis", new Vector3(0, 0.95f, 0));
            Part(pelvis, C, new Vector3(0, -0.02f, 0), new Vector3(0.42f, 0.16f, 0.28f), denim, "Hips");

            // legs: thigh + knee pivot + shin + sneaker
            legL = Pivot(pelvis, "LegL", new Vector3(-0.12f, -0.04f, 0));
            legR = Pivot(pelvis, "LegR", new Vector3(0.12f, -0.04f, 0));
            foreach (var leg in new[] { legL, legR })
            {
                Part(leg, C, new Vector3(0, -0.2f, 0), new Vector3(0.19f, 0.24f, 0.2f), denim, "Thigh");
                var knee = Pivot(leg, "Knee", new Vector3(0, -0.43f, 0));
                Part(knee, C, new Vector3(0, -0.2f, 0), new Vector3(0.16f, 0.23f, 0.17f), denim, "Shin");
                Part(knee, C, new Vector3(0, -0.43f, 0.07f), new Vector3(0.17f, 0.12f, 0.17f), p.navy, "Shoe").localEulerAngles = new Vector3(90, 0, 0);
                Part(knee, B, new Vector3(0, -0.495f, 0.07f), new Vector3(0.16f, 0.03f, 0.25f), sole, "Sole");
                if (leg == legL) kneeL = knee; else kneeR = knee;
            }

            torso = Pivot(pelvis, "Torso", Vector3.zero);
            Part(torso, C, new Vector3(0, 0.3f, 0), new Vector3(0.46f, 0.32f, 0.3f), p.capOrange, "Tee");
            Part(torso, Y, new Vector3(0, 0.6f, 0), new Vector3(0.24f, 0.03f, 0.2f), p.white, "Collar");
            Part(torso, Y, new Vector3(0, 0.3f, 0.145f), new Vector3(0.12f, 0.005f, 0.12f), p.white, "ChestDot").localEulerAngles = new Vector3(90, 0, 0);
            // delivery bag on the back (runner faces +z): rounded box, lid, orange dot, straps
            Part(torso, B, new Vector3(0, 0.38f, -0.34f), new Vector3(0.5f, 0.5f, 0.32f), p.bagGold, "Bag");
            Part(torso, B, new Vector3(0, 0.64f, -0.34f), new Vector3(0.53f, 0.06f, 0.35f), p.slate, "BagLid");
            foreach (float x in new[] { -0.25f, 0.25f })
                Part(torso, Y, new Vector3(x, 0.38f, -0.34f), new Vector3(0.06f, 0.25f, 0.06f), p.bagGold, "BagEdge"); // softened corners
            var dot = Part(torso, Y, new Vector3(0, 0.4f, -0.505f), new Vector3(0.22f, 0.01f, 0.22f), p.orange, "BagDot");
            dot.localEulerAngles = new Vector3(90, 0, 0);
            Part(torso, B, new Vector3(-0.15f, 0.36f, -0.07f), new Vector3(0.05f, 0.42f, 0.34f), p.slate, "StrapL");
            Part(torso, B, new Vector3(0.15f, 0.36f, -0.07f), new Vector3(0.05f, 0.42f, 0.34f), p.slate, "StrapR");

            // arms: sleeve + elbow pivot + forearm + hand
            armL = Pivot(torso, "ArmL", new Vector3(-0.29f, 0.53f, 0));
            armR = Pivot(torso, "ArmR", new Vector3(0.29f, 0.53f, 0));
            foreach (var arm in new[] { armL, armR })
            {
                Part(arm, C, new Vector3(0, -0.1f, 0), new Vector3(0.15f, 0.14f, 0.15f), p.capOrange, "Sleeve");
                Part(arm, C, new Vector3(0, -0.2f, 0), new Vector3(0.13f, 0.13f, 0.13f), p.skin, "UpperArm");
                var elbow = Pivot(arm, "Elbow", new Vector3(0, -0.3f, 0));
                Part(elbow, C, new Vector3(0, -0.13f, 0), new Vector3(0.12f, 0.15f, 0.12f), p.skin, "Forearm");
                Part(elbow, S, new Vector3(0, -0.29f, 0), Vector3.one * 0.12f, p.skin, "Hand");
                if (arm == armL) elbowL = elbow; else elbowR = elbow;
            }

            head = Pivot(torso, "Head", new Vector3(0, 0.6f, 0));
            Part(head, Y, new Vector3(0, 0.04f, 0), new Vector3(0.15f, 0.06f, 0.15f), p.skin, "Neck");
            Part(head, S, new Vector3(0, 0.2f, 0), new Vector3(0.3f, 0.33f, 0.3f), p.skin, "Face");
            Part(head, S, new Vector3(0, 0.25f, -0.03f), new Vector3(0.31f, 0.3f, 0.3f), hair, "Hair");
            foreach (float x in new[] { -0.15f, 0.15f }) Part(head, S, new Vector3(x, 0.2f, -0.01f), new Vector3(0.05f, 0.08f, 0.05f), p.skin, "Ear");
            foreach (float x in new[] { -0.065f, 0.065f })
            {
                Part(head, S, new Vector3(x, 0.22f, 0.13f), new Vector3(0.07f, 0.075f, 0.04f), eyeWhite, "Eye");
                Part(head, S, new Vector3(x, 0.22f, 0.15f), new Vector3(0.035f, 0.04f, 0.02f), p.slate, "Pupil");
            }
            Part(head, S, new Vector3(0, 0.17f, 0.15f), new Vector3(0.05f, 0.06f, 0.05f), p.skin, "Nose");
            Part(head, B, new Vector3(0, 0.1f, 0.135f), new Vector3(0.09f, 0.018f, 0.02f), p.slate, "Smile");
            // cap: dome + band + brim
            Part(head, S, new Vector3(0, 0.33f, -0.01f), new Vector3(0.33f, 0.2f, 0.33f), p.capOrange, "Cap");
            Part(head, Y, new Vector3(0, 0.31f, -0.01f), new Vector3(0.335f, 0.02f, 0.335f), p.white, "CapBand");
            Part(head, Y, new Vector3(0, 0.3f, 0.17f), new Vector3(0.28f, 0.012f, 0.2f), p.capOrange, "Brim");
            Part(head, Y, new Vector3(0, 0.38f, 0.155f), new Vector3(0.09f, 0.004f, 0.09f), p.white, "CapDot").localEulerAngles = new Vector3(70, 0, 0);

            BuildGear(p);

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

        void BuildGear(ArtPalette p)
        {
            var Y = PrimitiveType.Cylinder; var S = PrimitiveType.Sphere; var B = PrimitiveType.Cube;
            // jetpack: two tanks over the delivery bag, red caps, nozzles with flames
            jetpack = Pivot(torso, "Jetpack", new Vector3(0, 0.4f, -0.56f)).gameObject;
            foreach (float x in new[] { -0.16f, 0.16f })
            {
                Part(jetpack.transform, Y, new Vector3(x, 0, 0), new Vector3(0.2f, 0.26f, 0.2f), p.jetMetal, "Tank");
                Part(jetpack.transform, S, new Vector3(x, 0.27f, 0), new Vector3(0.2f, 0.14f, 0.2f), p.magnetRed, "Cap");
                Part(jetpack.transform, Y, new Vector3(x, -0.3f, 0), new Vector3(0.13f, 0.06f, 0.13f), p.slate, "Nozzle");
                var fl = Flame(jetpack.transform, new Vector3(x, -0.36f, 0), p);
                if (x < 0) flameL = fl; else flameR = fl;
            }
            Part(jetpack.transform, B, new Vector3(0, 0.05f, 0.08f), new Vector3(0.18f, 0.3f, 0.06f), p.slate, "Frame");
            jetpack.SetActive(false);

            // spring shoes: glowing green shoe covers with a chrome coil under each sole
            shoesL = ShoeGear(kneeL, p); shoesR = ShoeGear(kneeR, p);

            // magnet held in the right hand
            magnet = Pivot(elbowR, "Magnet", new Vector3(0, -0.36f, 0.02f)).gameObject;
            foreach (float x in new[] { -0.07f, 0.07f })
            {
                Part(magnet.transform, B, new Vector3(x, -0.08f, 0), new Vector3(0.06f, 0.16f, 0.07f), p.magnetRed, "Arm");
                Part(magnet.transform, B, new Vector3(x, -0.18f, 0), new Vector3(0.065f, 0.05f, 0.075f), p.chrome, "Tip");
            }
            Part(magnet.transform, B, new Vector3(0, 0.0f, 0), new Vector3(0.2f, 0.06f, 0.07f), p.magnetRed, "Bridge");
            magnet.SetActive(false);

            // shield bubble: a soft glowing sphere around the whole body
            bubbleMat = new Material(p.glowSoft) { color = new Color(0.45f, 0.78f, 1f, 0.35f) };
            var bub = GameObject.CreatePrimitive(S);
            Destroy(bub.GetComponent<Collider>());
            bub.name = "ShieldBubble";
            bub.transform.SetParent(transform, false);
            bub.transform.localPosition = new Vector3(0, 1.0f, 0);
            bub.transform.localScale = new Vector3(1.5f, 2.2f, 1.5f);
            var br = bub.GetComponent<MeshRenderer>();
            br.sharedMaterial = bubbleMat;
            br.shadowCastingMode = ShadowCastingMode.Off;
            br.receiveShadows = false;
            bubble = bub;
            bubble.SetActive(false);
        }

        GameObject ShoeGear(Transform knee, ArtPalette p)
        {
            var g = Pivot(knee, "SpringShoe", Vector3.zero);
            Part(g, PrimitiveType.Capsule, new Vector3(0, -0.43f, 0.07f), new Vector3(0.19f, 0.135f, 0.19f), p.springGreen, "Cover").localEulerAngles = new Vector3(90, 0, 0);
            for (int i = 0; i < 3; i++)
                Part(g, PrimitiveType.Cylinder, new Vector3(0, -0.53f - i * 0.045f, 0.07f), new Vector3(0.13f - i * 0.01f, 0.012f, 0.13f - i * 0.01f), p.chrome, "Coil");
            g.gameObject.SetActive(false);
            return g.gameObject;
        }

        static ParticleSystem Flame(Transform parent, Vector3 at, ArtPalette p)
        {
            var go = new GameObject("Flame");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = at;
            go.transform.localRotation = Quaternion.Euler(90, 0, 0); // emit downward
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true; main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.12f, 0.25f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(3f, 5f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.18f, 0.32f);
            main.startColor = new Color(1f, 0.6f, 0.2f, 0.9f);
            main.maxParticles = 40;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var em = ps.emission; em.rateOverTime = 70f;
            var shape = ps.shape; shape.shapeType = ParticleSystemShapeType.Cone; shape.angle = 8f; shape.radius = 0.03f;
            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(new Color(1f, 0.95f, 0.6f), 0), new GradientColorKey(new Color(1f, 0.35f, 0.05f), 0.6f), new GradientColorKey(new Color(0.3f, 0.3f, 0.3f), 1) },
                      new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(0.7f, 0.5f), new GradientAlphaKey(0, 1) });
            col.color = g;
            var size = ps.sizeOverLifetime; size.enabled = true; size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0, 1f, 1, 0.3f));
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = p.glowSoft;
            r.shadowCastingMode = ShadowCastingMode.Off;
            return ps;
        }

        static void SetFlame(ParticleSystem fl, bool on)
        {
            if (fl == null) return;
            if (on && !fl.isPlaying) fl.Play();
            else if (!on && fl.isPlaying) fl.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }

        /// <summary>Show the gear of the active power-ups; blink in the last 2 seconds.</summary>
        void UpdateGear(RunSession sess, in RunnerState s, float dt)
        {
            float t = Time.time;
            bool Show(PowerKind k) => sess != null && sess.PowerActive(k) && (sess.PowerLeft(k) > 2.0 || Mathf.Repeat(t * 6f, 1f) < 0.6f);

            bool flying = s.Flying;
            bool jet = flying || Show(PowerKind.Jetpack);
            if (jetpack.activeSelf != jet) jetpack.SetActive(jet);
            SetFlame(flameL, flying);
            SetFlame(flameR, flying);

            bool shoes = Show(PowerKind.Shoes);
            if (shoesL.activeSelf != shoes) { shoesL.SetActive(shoes); shoesR.SetActive(shoes); }

            bool mag = Show(PowerKind.Magnet);
            if (magnet.activeSelf != mag) magnet.SetActive(mag);
            if (mag) magnet.transform.localRotation = Quaternion.Euler(0, 0, Mathf.Sin(t * 20f) * 6f); // humming

            bool shield = sess != null && sess.ShieldUp && (sess.PowerLeft(PowerKind.Shield) > 2.0 || Mathf.Repeat(t * 6f, 1f) < 0.6f);
            if (bubblePop >= 0)
            {
                // burst: the bubble swells and fades out
                bubblePop += dt / 0.3f;
                if (!bubble.activeSelf) bubble.SetActive(true);
                float k = Mathf.Clamp01(bubblePop);
                bubble.transform.localScale = new Vector3(1.5f, 2.2f, 1.5f) * (1f + k * 0.8f);
                bubbleMat.color = new Color(0.6f, 0.85f, 1f, 0.55f * (1 - k));
                if (bubblePop >= 1) { bubblePop = -1; bubble.SetActive(false); }
            }
            else
            {
                if (bubble.activeSelf != shield) bubble.SetActive(shield);
                if (shield)
                {
                    float w = 1f + Mathf.Sin(t * 5f) * 0.04f;
                    bubble.transform.localScale = new Vector3(1.5f * w, 2.2f * (2f - w), 1.5f * w);
                    bubbleMat.color = new Color(0.45f, 0.78f, 1f, 0.28f + Mathf.Sin(t * 3f) * 0.07f);
                }
            }
        }

        void LateUpdate()
        {
            if (runner == null || runner.Session == null) return;
            var m = runner.Motor;
            var s = runner.Visual;
            float dt = Time.deltaTime;

            UpdateGear(runner.Mode == RunMode.Idle ? null : runner.Session, s, dt);

            // menu: the camera is in front of him, so he already faces it
            if (runner.Mode == RunMode.Idle) { IdlePose(); return; }

            // shadow stays on what is under him (road, ramp, roof) and shrinks while airborne
            float air = Mathf.Clamp01((float)(s.Y - s.Floor) / 1.5f);
            shadow.position = new Vector3(transform.position.x, (float)s.Floor + 0.02f, transform.position.z);
            shadow.localScale = Vector3.one * Mathf.Lerp(0.95f, 0.55f, air);
            flyBlend = Mathf.SmoothDamp(flyBlend, s.Flying ? 1f : 0f, ref flyVel, 0.15f);

            // lean into lane changes
            float targetLean = (float)(RunnerMotor.LaneX[s.Lane] - s.X) * -9f;
            lean = Mathf.SmoothDamp(lean, targetLean, ref leanVel, 0.06f);

            if (crashT >= 0)
            {
                crashT += dt;
                float k = Mathf.Clamp01(crashT / 0.35f);
                body.localRotation = Quaternion.Euler(-85f * k, 0, 0);
                body.localPosition = new Vector3(0, Mathf.Sin(k * Mathf.PI) * 0.25f, -0.4f * k);
                Pose(-40, 40, 60, 60, 0, 30f, 10f);
                return;
            }

            // natural cadence: about 2 strides a second, rising gently with the run (never "turbo" legs)
            if (s.Time < lastRunTime) runPhase = 0;
            lastRunTime = s.Time;
            runPhase += dt * Mathf.PI * 2f * Mathf.Min(2.7f, 1.9f + 0.004f * (float)s.Time);
            float phase = runPhase;
            float punch = 1f;
            if (pickupPunch >= 0) { pickupPunch += dt / 0.25f; punch = 1f + Mathf.Sin(Mathf.Clamp01(pickupPunch) * Mathf.PI) * 0.15f; if (pickupPunch >= 1) pickupPunch = -1; }
            if (s.Flying || flyBlend > 0.5f)
            {
                // superhero flight: leaning forward, legs trailing, arms forward, a gentle bob and sway
                rollSpin = 0;
                float bob = Mathf.Sin(Time.time * 3f);
                body.localRotation = Quaternion.Euler(Mathf.Lerp(10f, 32f, flyBlend), 0, lean * 1.6f + bob * 3f);
                body.localPosition = new Vector3(0, bob * 0.06f, 0);
                body.localScale = new Vector3(1, punch, 1);
                Pose(28f + bob * 5f, 42f - bob * 5f, -165f, -20f, 0, 35f, 15f);
            }
            else if (s.Rolling)
            {
                rollSpin += dt * 360f / (float)RunnerMotor.RollTime;
                body.localRotation = Quaternion.Euler(rollSpin % 360f, 0, lean);
                body.localPosition = new Vector3(0, 0.45f, 0);
                body.localScale = new Vector3(1, 0.6f, 1);
                Pose(-80, -80, 90, 90, 0, 110f, 60f);
            }
            else if (s.Airborne && m != null && m.InHighJump)
            {
                // spring-shoe jump: a tucked front flip over the obstacle
                float k = Mathf.Clamp01((float)((s.Time - m.LastJumpAt) / RunnerMotor.HighJumpTime));
                float flip = Mathf.SmoothStep(0f, 360f, Mathf.InverseLerp(0.1f, 0.8f, k));
                var rot = Quaternion.Euler(flip, 0, lean);
                body.localRotation = rot;
                body.localPosition = Vector3.up * 0.9f - rot * (Vector3.up * 0.9f); // spin around the belly, not the feet
                body.localScale = Vector3.one;
                Pose(-95, -95, -120, -120, 0, 120f, 60f);
            }
            else if (s.Airborne)
            {
                rollSpin = 0;
                body.localRotation = Quaternion.Euler(8, 0, lean);
                body.localPosition = Vector3.zero;
                body.localScale = Vector3.one;
                Pose(-55, -20, -150, -150, 0, 70f, 20f);
            }
            else
            {
                rollSpin = 0;
                float swing = Mathf.Sin(phase);
                body.localRotation = Quaternion.Euler(10, 0, lean);
                body.localPosition = new Vector3(0, Mathf.Abs(Mathf.Cos(phase)) * 0.07f, 0);
                body.localScale = Vector3.one;
                Pose(swing * 46f, -swing * 46f, -swing * 50f, swing * 50f, Mathf.Sin(phase * 2) * 2f, -1, 80f);
                body.localScale = new Vector3(1, punch, 1);
            }
            Accents(s, dt);
            // magnet: held up high in front, whatever the legs are doing
            if (magnet.activeSelf && !s.Rolling) { armR.localRotation = Quaternion.Euler(-150f, 0, 10f); elbowR.localRotation = Quaternion.Euler(-10f, 0, 0); }
        }

        /// <summary>Short moves layered over the current pose: pull-up, landing squash, side-bump wobble.</summary>
        void Accents(in RunnerState s, float dt)
        {
            if (wasAirborne && !s.Airborne && !s.Flying && climbT < 0) landT = 0;
            wasAirborne = s.Airborne;
            if (climbT >= 0)
            {
                // the rules put the feet on the roof at once; the body catches up over 0.18 s with a mantle pose
                climbT += dt / 0.18f;
                float k = Mathf.Clamp01(climbT), e = 1f - (1f - k) * (1f - k);
                body.localPosition += Vector3.up * (-climbRise * (1f - e));
                if (k < 0.75f) Pose(-75f, -15f, -150f, -140f, 0, 105f, 35f);
                if (climbT >= 1) { climbT = -1; landT = 0; }
            }
            if (landT >= 0)
            {
                landT += dt / 0.2f;
                float sq = Mathf.Sin(Mathf.Clamp01(landT) * Mathf.PI) * 0.14f;
                body.localScale = new Vector3(1f + sq * 0.5f, body.localScale.y * (1f - sq), 1f + sq * 0.5f);
                kneeL.localRotation = Quaternion.Euler(30f + sq * 250f, 0, 0);
                kneeR.localRotation = Quaternion.Euler(30f + sq * 250f, 0, 0);
                if (landT >= 1) landT = -1;
            }
            if (stumbleT >= 0)
            {
                stumbleT += dt / 0.4f;
                float k = Mathf.Clamp01(stumbleT), w = Mathf.Sin(k * Mathf.PI);
                body.localRotation *= Quaternion.Euler(-8f * w, 0, stumbleDir * 24f * w * Mathf.Cos(k * Mathf.PI * 1.5f));
                armL.localRotation = Quaternion.Euler(-110f * w, 0, -50f * w);
                armR.localRotation = Quaternion.Euler(-90f * w, 0, 50f * w);
                if (stumbleT >= 1) stumbleT = -1;
            }
        }

        /// <summary>Standing on the menu: breathing, a little sway, a wave now and then.</summary>
        void IdlePose()
        {
            crashT = -1; rollSpin = 0; flyBlend = 0; bubblePop = -1; pickupPunch = -1;
            float t = Time.unscaledTime;
            body.localRotation = Quaternion.Euler(0, 0, Mathf.Sin(t * 1.3f) * 2f);
            body.localPosition = new Vector3(0, Mathf.Sin(t * 2.6f) * 0.015f, 0);
            body.localScale = Vector3.one;
            shadow.position = new Vector3(transform.position.x, 0.02f, transform.position.z);
            shadow.localScale = Vector3.one * 0.95f;
            float wave = Mathf.Repeat(t, 5f) < 1.4f ? Mathf.Sin(Mathf.Repeat(t, 5f) * Mathf.PI * 4f) * 25f : 0f;
            float armUp = Mathf.Repeat(t, 5f) < 1.4f ? -160f : 0f;
            Pose(0, 0, Mathf.Sin(t * 1.3f) * 4f, armUp, Mathf.Sin(t * 0.9f) * 6f, 3f, 10f);
            armR.localRotation = Quaternion.Euler(armUp, 0, 6 + wave);
        }

        void Pose(float legLx, float legRx, float armLx, float armRx, float torsoTwist, float kneeBend = -1, float elbowBend = -1)
        {
            legL.localRotation = Quaternion.Euler(legLx, 0, 0);
            legR.localRotation = Quaternion.Euler(legRx, 0, 0);
            armL.localRotation = Quaternion.Euler(armLx, 0, -6);
            armR.localRotation = Quaternion.Euler(armRx, 0, 6);
            torso.localRotation = Quaternion.Euler(0, torsoTwist, 0);
            // knees bend most when the leg swings back (natural run); elbows stay bent like a sprinter
            float kl = kneeBend >= 0 ? kneeBend : Mathf.Max(0, legLx) * 1.6f + 10f;
            float kr = kneeBend >= 0 ? kneeBend : Mathf.Max(0, legRx) * 1.6f + 10f;
            kneeL.localRotation = Quaternion.Euler(kl, 0, 0);
            kneeR.localRotation = Quaternion.Euler(kr, 0, 0);
            float e = elbowBend >= 0 ? elbowBend : 0;
            elbowL.localRotation = Quaternion.Euler(-e, 0, 0);
            elbowR.localRotation = Quaternion.Euler(-e, 0, 0);
        }
    }
}
