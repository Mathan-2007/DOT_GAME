// The "catch" moment (art pass 2). Shawarma: a burst of gold stars, an expanding ring and a
// bright flash at the pickup; the HUD adds a golden screen glow and the counter pop.
// Coin: a small spark. Everything is pooled and made once (Awake): nothing is created in a run.
using UnityEngine;
using UnityEngine.Rendering;

namespace DotBoard.Game.Art
{
    public sealed class PickupFx : MonoBehaviour
    {
        ParticleSystem stars, sparks;
        readonly Transform[] rings = new Transform[4];
        readonly Material[] ringMats = new Material[4];
        readonly float[] ringT = { -1, -1, -1, -1 };
        Transform flash; Material flashMat; float flashT = -1;
        int nextRing;

        public static PickupFx Create(Transform parent)
        {
            var go = new GameObject("PickupFx");
            go.transform.SetParent(parent, false);
            return go.AddComponent<PickupFx>();
        }

        void Awake()
        {
            var p = ArtPalette.Get();
            stars = Burst("Stars", p.sparkle, new Color(1f, 0.85f, 0.4f), 60, 0.75f, 3.5f, 7.5f, 0.25f, 0.6f, 1.2f);
            sparks = Burst("Sparks", p.sparkle, new Color(1f, 0.92f, 0.6f), 40, 0.35f, 1.5f, 3f, 0.12f, 0.25f, 0.4f);
            for (int i = 0; i < rings.Length; i++)
            {
                var k = new MeshKit();
                ringMats[i] = new Material(p.chevron);
                k.Shape(ProcMesh.Torus, Vector3.zero, Vector3.one, ringMats[i], new Vector3(90, 0, 0));
                rings[i] = k.Bake("Ring" + i, transform).transform;
                rings[i].gameObject.SetActive(false);
            }
            flashMat = new Material(p.glowSoft) { color = new Color(1f, 0.9f, 0.6f, 0f) };
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Destroy(q.GetComponent<Collider>());
            q.name = "Flash";
            q.transform.SetParent(transform, false);
            q.GetComponent<MeshRenderer>().sharedMaterial = flashMat;
            q.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            q.AddComponent<Billboard>();
            flash = q.transform;
            flash.gameObject.SetActive(false);
        }

        ParticleSystem Burst(string name, Material mat, Color c, int max, float life, float speedMin, float speedMax, float sizeMin, float sizeMax, float gravity)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = false; main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(life * 0.6f, life);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speedMin, speedMax);
            main.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax);
            main.startColor = c;
            main.startRotation = new ParticleSystem.MinMaxCurve(0, Mathf.PI * 2);
            main.gravityModifier = gravity;
            main.maxParticles = max;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var em = ps.emission; em.enabled = false;
            var shape = ps.shape; shape.shapeType = ParticleSystemShapeType.Sphere; shape.radius = 0.15f;
            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(c, 1) },
                      new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(1, 0.5f), new GradientAlphaKey(0, 1) });
            col.color = g;
            var size = ps.sizeOverLifetime; size.enabled = true; size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0, 1f, 1, 0.2f));
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            return ps;
        }

        public void Play(Vector3 at, bool shawarma)
        {
            if (!shawarma)
            {
                sparks.transform.position = at;
                sparks.Emit(6);
                return;
            }
            stars.transform.position = at;
            stars.Emit(28);
            int i = nextRing++ % rings.Length;
            rings[i].position = at;
            rings[i].gameObject.SetActive(true);
            ringT[i] = 0;
            flash.position = at + Vector3.back * 0.3f;
            flash.gameObject.SetActive(true);
            flashT = 0;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            for (int i = 0; i < rings.Length; i++)
            {
                if (ringT[i] < 0) continue;
                ringT[i] += dt / 0.45f;
                float t = ringT[i];
                if (t >= 1) { ringT[i] = -1; rings[i].gameObject.SetActive(false); continue; }
                float e = 1 - (1 - t) * (1 - t);
                rings[i].localScale = new Vector3(0.6f + e * 3.2f, 0.6f + e * 3.2f, 0.4f);
                var c = ringMats[i].color; c.a = 1 - t; ringMats[i].color = c;
                if (ringMats[i].HasProperty("_EmissionColor")) ringMats[i].SetColor("_EmissionColor", ArtPalette.Orange * (2.2f * (1 - t)));
            }
            if (flashT >= 0)
            {
                flashT += dt / 0.22f;
                if (flashT >= 1) { flashT = -1; flash.gameObject.SetActive(false); }
                else
                {
                    flash.localScale = Vector3.one * (1.2f + flashT * 2.4f);
                    flashMat.color = new Color(1f, 0.9f, 0.6f, 0.85f * (1 - flashT));
                }
            }
        }
    }
}
