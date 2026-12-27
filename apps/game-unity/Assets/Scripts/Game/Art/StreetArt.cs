// Procedural low-poly art for the night food street (README step 5), built from Unity's
// built-in primitive meshes and merged into one mesh per material (few draw calls).
// Everything is built once (pool prewarm), never during a run.
//
// Convention shared with any future real prefabs: pivot on the ground (y = 0), lane centre
// (x = 0), the obstacle's leading edge at z = 0, extending toward +z. No colliders.
using System.Collections.Generic;
using DotBoard.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace DotBoard.Game.Art
{
    /// <summary>Collects primitive parts per material, then bakes them into merged meshes.</summary>
    public sealed class MeshKit
    {
        static Mesh cube, cyl, sphere;
        static Mesh Cube => cube ? cube : cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
        static Mesh Cyl => cyl ? cyl : cyl = Resources.GetBuiltinResource<Mesh>("Cylinder.fbx");
        static Mesh Sphere => sphere ? sphere : sphere = Resources.GetBuiltinResource<Mesh>("Sphere.fbx");

        readonly Dictionary<Material, List<CombineInstance>> parts = new Dictionary<Material, List<CombineInstance>>();

        MeshKit Add(Mesh mesh, Vector3 pos, Vector3 size, Material m, Vector3 euler)
        {
            if (m == null) return this;
            if (!parts.TryGetValue(m, out var list)) parts[m] = list = new List<CombineInstance>();
            list.Add(new CombineInstance { mesh = mesh, transform = Matrix4x4.TRS(pos, Quaternion.Euler(euler), size) });
            return this;
        }

        public MeshKit Box(Vector3 pos, Vector3 size, Material m, Vector3 euler = default) => Add(Cube, pos, size, m, euler);
        /// <summary>Cylinder along Y; size.y = full height.</summary>
        public MeshKit Cylinder(Vector3 pos, Vector3 size, Material m, Vector3 euler = default) => Add(Cyl, pos, new Vector3(size.x, size.y / 2, size.z), m, euler);
        public MeshKit Ball(Vector3 pos, Vector3 size, Material m, Vector3 euler = default) => Add(Sphere, pos, size, m, euler);

        public GameObject Bake(string name, Transform parent, bool castShadows = false)
        {
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            foreach (var kv in parts)
            {
                var mesh = new Mesh { name = name + "/" + kv.Key.name };
                int verts = 0;
                foreach (var ci in kv.Value) verts += ci.mesh.vertexCount;
                if (verts > 65000) mesh.indexFormat = IndexFormat.UInt32;
                mesh.CombineMeshes(kv.Value.ToArray(), true, true);
                mesh.RecalculateBounds();
                mesh.UploadMeshData(true); // free the CPU copy: saves memory on 2 GB phones
                var go = new GameObject(kv.Key.name);
                go.transform.SetParent(root.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = kv.Key;
                r.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
                r.receiveShadows = false;
                r.lightProbeUsage = LightProbeUsage.Off;
                r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            }
            parts.Clear();
            return root;
        }
    }

    public static class StreetArt
    {
        static ArtPalette P => ArtPalette.Get();

        // ------------------------------------------------------------------ obstacles

        /// <summary>Waist-high striped barrier (0.9 m): jump over it.</summary>
        public static GameObject Low(Transform parent)
        {
            var k = new MeshKit();
            foreach (float x in new[] { -0.85f, 0.85f })
            {
                k.Box(new Vector3(x, 0.45f, 0.2f), new Vector3(0.12f, 0.9f, 0.12f), P.white);
                k.Box(new Vector3(x, 0.03f, 0.2f), new Vector3(0.35f, 0.06f, 0.5f), P.slate); // feet
            }
            for (int i = 0; i < 5; i++) // striped board
                k.Box(new Vector3(-0.76f + i * 0.38f, 0.66f, 0.2f), new Vector3(0.38f, 0.32f, 0.1f), i % 2 == 0 ? P.orange : P.white);
            k.Box(new Vector3(0, 0.34f, 0.2f), new Vector3(1.8f, 0.1f, 0.08f), P.orange);
            k.Ball(new Vector3(-0.7f, 0.9f, 0.2f), Vector3.one * 0.12f, P.signGlow); // warning lamps
            k.Ball(new Vector3(0.7f, 0.9f, 0.2f), Vector3.one * 0.12f, P.signGlow);
            return k.Bake("Low", parent);
        }

        /// <summary>Overhead shop sign on two posts (bottom edge 1.2 m): roll under it.</summary>
        public static GameObject Bar(Transform parent)
        {
            var k = new MeshKit();
            foreach (float x in new[] { -1.0f, 1.0f }) k.Box(new Vector3(x, 1.25f, 0.2f), new Vector3(0.12f, 2.5f, 0.12f), P.slate);
            k.Box(new Vector3(0, 1.65f, 0.2f), new Vector3(2.1f, 0.9f, 0.14f), P.bagGold);
            k.Box(new Vector3(0, 1.32f, 0.12f), new Vector3(2.0f, 0.14f, 0.02f), P.signGlow);
            k.Cylinder(new Vector3(-0.62f, 1.72f, 0.11f), new Vector3(0.48f, 0.03f, 0.48f), P.orange, new Vector3(90, 0, 0)); // the orange dot
            for (int i = 0; i < 3; i++) k.Box(new Vector3(0.05f + i * 0.32f, 1.78f, 0.12f), new Vector3(0.22f, 0.22f, 0.02f), P.white);
            return k.Bake("Bar", parent);
        }

        /// <summary>Dot Board delivery truck, cab and headlights toward the runner: change lane.</summary>
        public static GameObject Truck(Transform parent, GameConfig cfg)
        {
            float len = (float)cfg.density.truckLen, boxLen = len - 2.3f, boxZ = 2.3f + boxLen / 2;
            var k = new MeshKit();
            k.Box(new Vector3(0, 1.15f, 1.15f), new Vector3(2.0f, 1.6f, 2.1f), P.orange);              // cab
            k.Box(new Vector3(0, 2.05f, 1.35f), new Vector3(1.9f, 0.35f, 1.6f), P.orange);
            k.Box(new Vector3(0, 1.5f, 0.07f), new Vector3(1.7f, 0.7f, 0.06f), P.glass);             // windscreen
            k.Box(new Vector3(0, 0.55f, 0.05f), new Vector3(2.05f, 0.3f, 0.12f), P.slate);           // bumper
            foreach (float x in new[] { -0.72f, 0.72f }) k.Box(new Vector3(x, 0.78f, 0.03f), new Vector3(0.36f, 0.2f, 0.06f), P.headlight);
            k.Box(new Vector3(0, 1.7f, boxZ), new Vector3(2.15f, 2.6f, boxLen), P.white);            // cargo box
            k.Box(new Vector3(0, 0.62f, boxZ), new Vector3(2.17f, 0.22f, boxLen - 0.1f), P.orange);  // stripe
            foreach (float side in new[] { -1.09f, 1.09f })
            {
                k.Cylinder(new Vector3(side, 1.9f, boxZ), new Vector3(1.4f, 0.04f, 1.4f), P.orange, new Vector3(0, 0, 90)); // logo dot
                k.Box(new Vector3(side, 1.9f, boxZ + 1.4f), new Vector3(0.03f, 0.5f, 1.4f), P.slate);                     // "DOT BOARD" bar
            }
            foreach (float z in new[] { 1.3f, boxZ - boxLen * 0.25f, boxZ + boxLen * 0.3f })
                foreach (float x in new[] { -0.95f, 0.95f })
                    k.Cylinder(new Vector3(x, 0.42f, z), new Vector3(0.84f, 0.32f, 0.84f), P.tire, new Vector3(0, 0, 90));
            return k.Bake("Truck", parent);
        }

        // ------------------------------------------------------------------ pickups

        public static GameObject Coin(Transform parent)
        {
            var k = new MeshKit();
            k.Cylinder(Vector3.zero, new Vector3(0.62f, 0.08f, 0.62f), P.coin, new Vector3(90, 0, 0));
            k.Cylinder(new Vector3(0, 0, -0.045f), new Vector3(0.36f, 0.02f, 0.36f), P.bagGold, new Vector3(90, 0, 0));
            var g = k.Bake("Coin", parent);
            var root = new GameObject("Coin");
            root.transform.SetParent(parent, false);
            g.transform.SetParent(root.transform, false);
            g.transform.localPosition = new Vector3(0, 1.0f, 0); // spin pivot at coin centre
            return root;
        }

        /// <summary>Golden shawarma wrap with orange glow and rising steam.</summary>
        public static GameObject Shawarma(Transform parent)
        {
            var k = new MeshKit();
            k.Cylinder(new Vector3(0, 0, 0), new Vector3(0.36f, 0.7f, 0.36f), P.shawarma);           // the roll
            k.Ball(new Vector3(0, 0.36f, 0), new Vector3(0.36f, 0.22f, 0.36f), P.shawarma);          // filled top
            k.Cylinder(new Vector3(0, -0.12f, 0), new Vector3(0.4f, 0.4f, 0.4f), P.paper);           // paper wrap
            for (int i = 0; i < 3; i++)
                k.Box(new Vector3(0, 0.05f + i * 0.13f, 0), new Vector3(0.375f, 0.025f, 0.375f), P.bagGold, new Vector3(0, i * 30, 0)); // line-art bands
            var wrap = k.Bake("Wrap", parent);
            var root = new GameObject("Shawarma");
            root.transform.SetParent(parent, false);
            wrap.transform.SetParent(root.transform, false);
            wrap.transform.localPosition = new Vector3(0, 1.25f, 0);
            wrap.transform.localEulerAngles = new Vector3(0, 0, 18);

            var glow = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Object.Destroy(glow.GetComponent<Collider>());
            glow.name = "Glow";
            glow.transform.SetParent(root.transform, false);
            glow.transform.localPosition = new Vector3(0, 1.25f, 0.05f);
            glow.transform.localScale = Vector3.one * 1.6f;
            var gm = new Material(P.steam) { color = new Color(1f, 0.55f, 0.15f, 0.55f) };
            glow.GetComponent<MeshRenderer>().sharedMaterial = gm;
            glow.AddComponent<Billboard>();

            Steam(root.transform, new Vector3(0, 1.75f, 0));
            return root;
        }

        static void Steam(Transform parent, Vector3 at)
        {
            var go = new GameObject("Steam");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = at;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true;
            main.startLifetime = 1.1f;
            main.startSpeed = 0.5f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.25f, 0.45f);
            main.startColor = new Color(1, 1, 1, 0.4f);
            main.maxParticles = 12;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            var em = ps.emission; em.rateOverTime = 7f;
            var shape = ps.shape; shape.shapeType = ParticleSystemShapeType.Circle; shape.radius = 0.1f; shape.rotation = new Vector3(-90, 0, 0);
            var col = ps.colorOverLifetime; col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                         new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(0.45f, 0.25f), new GradientAlphaKey(0, 1) });
            col.color = grad;
            var size = ps.sizeOverLifetime; size.enabled = true; size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0, 0.6f, 1, 1.6f));
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = P.steam;
            r.shadowCastingMode = ShadowCastingMode.Off;
            ps.Play();
        }

        // ------------------------------------------------------------------ street chunk

        /// <summary>One 10 m piece of the food street. variant picks the roadside dressing.</summary>
        public static GameObject Chunk(Transform parent, float length, int variant, bool lightsAcross)
        {
            var k = new MeshKit();
            float L = length, mid = L / 2;
            k.Box(new Vector3(0, -0.05f, mid), new Vector3(7.2f, 0.1f, L), P.road);
            foreach (float x in new[] { -1.1f, 1.1f }) k.Box(new Vector3(x, 0.006f, L * 0.25f), new Vector3(0.09f, 0.012f, L * 0.45f), P.laneGold);
            foreach (float s in new[] { -1f, 1f })
            {
                k.Box(new Vector3(s * 3.72f, 0.1f, mid), new Vector3(0.24f, 0.22f, L), variant % 2 == 0 ? P.kerbWhite : P.laneGold);
                k.Box(new Vector3(s * 5.0f, 0.1f, mid), new Vector3(2.3f, 0.2f, L), P.sidewalk);
                Roadside(k, s, L, (variant + (s > 0 ? 1 : 0)) % 4);
                Buildings(k, s, L, variant);
            }
            if (lightsAcross) StringLights(k, 0.5f);
            return k.Bake("Chunk", parent);
        }

        static void Roadside(MeshKit k, float s, float L, int kind)
        {
            float x = s * 7.4f, z = L / 2;
            switch (kind)
            {
                case 0: // food stall with striped awning
                case 2:
                    k.Box(new Vector3(x, 0.55f, z), new Vector3(2.4f, 1.1f, 3.4f), P.wood);                       // counter
                    k.Box(new Vector3(x + s * 0.2f, 1.13f, z), new Vector3(2.0f, 0.06f, 3.3f), P.white);           // counter top
                    k.Box(new Vector3(x + s * 1.3f, 1.6f, z), new Vector3(0.2f, 3.2f, 3.6f), P.wall);              // back wall
                    for (int i = 0; i < 6; i++)                                                                     // awning stripes
                        k.Box(new Vector3(x - s * 0.1f, 2.75f, z - 1.5f + i * 0.6f), new Vector3(2.7f, 0.06f, 0.6f), i % 2 == 0 ? P.orange : P.white, new Vector3(0, 0, s * 14f));
                    k.Box(new Vector3(x + s * 0.4f, 3.55f, z), new Vector3(0.12f, 0.6f, 2.6f), kind == 0 ? P.signGlow : P.windowGlow); // lit sign
                    foreach (float dz in new[] { -1.6f, 1.6f }) k.Box(new Vector3(x - s * 1.1f, 1.35f, z + dz), new Vector3(0.08f, 2.7f, 0.08f), P.slate);
                    for (int i = 0; i < 4; i++) k.Ball(new Vector3(x - s * 1.2f, 2.45f, z - 1.35f + i * 0.9f), Vector3.one * 0.13f, P.bulbGlow);
                    break;
                case 1: // shawarma cart under an umbrella
                    k.Box(new Vector3(x, 0.75f, z), new Vector3(1.4f, 0.9f, 2.0f), P.orange);
                    k.Box(new Vector3(x, 1.22f, z), new Vector3(1.5f, 0.05f, 2.1f), P.white);
                    k.Cylinder(new Vector3(x, 1.65f, z - 0.4f), new Vector3(0.35f, 0.8f, 0.35f), P.shawarma);   // the spit
                    foreach (float dz in new[] { -0.8f, 0.8f }) k.Cylinder(new Vector3(x - s * 0.5f, 0.3f, z + dz), new Vector3(0.6f, 0.12f, 0.6f), P.tire, new Vector3(0, 0, 90));
                    k.Cylinder(new Vector3(x + s * 0.5f, 1.6f, z + 0.5f), new Vector3(0.06f, 3.0f, 0.06f), P.slate);
                    k.Cylinder(new Vector3(x + s * 0.5f, 3.1f, z + 0.5f), new Vector3(2.6f, 0.12f, 2.6f), P.white);
                    k.Cylinder(new Vector3(x + s * 0.5f, 3.16f, z + 0.5f), new Vector3(1.6f, 0.06f, 1.6f), P.orange);
                    break;
                default: // lamp post and stools
                    k.Cylinder(new Vector3(x - s * 0.8f, 2.2f, z), new Vector3(0.12f, 4.4f, 0.12f), P.slate);
                    k.Box(new Vector3(x - s * 0.35f, 4.4f, z), new Vector3(0.9f, 0.1f, 0.2f), P.slate);
                    k.Ball(new Vector3(x + s * 0.05f, 4.28f, z), new Vector3(0.35f, 0.22f, 0.35f), P.bulbGlow);
                    for (int i = 0; i < 3; i++) k.Cylinder(new Vector3(x + s * 0.4f, 0.3f, z - 1.6f + i * 1.6f), new Vector3(0.5f, 0.6f, 0.5f), i == 1 ? P.orange : P.wood);
                    break;
            }
        }

        static void Buildings(MeshKit k, float s, float L, int variant)
        {
            float h = 6f + (variant * 37 % 5) * 1.3f;
            float x = s * 11.5f;
            k.Box(new Vector3(x, h / 2, L / 2), new Vector3(5f, h, L - 0.4f), P.BuildingFor(variant));
            for (int row = 0; row < (int)(h / 1.8f) - 1; row++)
                for (int col = 0; col < 3; col++)
                {
                    if (((variant * 7 + row * 3 + col) % 4) == 0) continue; // some windows dark
                    k.Box(new Vector3(x - s * 2.52f, 2.2f + row * 1.8f, 1.6f + col * 3.3f), new Vector3(0.05f, 0.9f, 1.2f), P.windowGlow);
                }
        }

        static void StringLights(MeshKit k, float z)
        {
            const int bulbs = 11;
            float prevX = 0, prevY = 0;
            for (int i = 0; i < bulbs; i++)
            {
                float t = i / (float)(bulbs - 1), x = Mathf.Lerp(-6.4f, 6.4f, t), y = 6.5f - 0.7f * (1 - (2 * t - 1) * (2 * t - 1)); // sags to 5.8 m: above the camera
                k.Ball(new Vector3(x, y - 0.12f, z), Vector3.one * 0.16f, P.bulbGlow);
                if (i > 0)
                {
                    var a = new Vector3(prevX, prevY, z); var b = new Vector3(x, y, z);
                    k.Box((a + b) / 2, new Vector3(Vector3.Distance(a, b), 0.025f, 0.025f), P.slate, new Vector3(0, 0, Mathf.Atan2(b.y - a.y, b.x - a.x) * Mathf.Rad2Deg));
                }
                prevX = x; prevY = y;
            }
            foreach (float s in new[] { -1f, 1f }) k.Cylinder(new Vector3(s * 6.4f, 3.3f, z), new Vector3(0.1f, 6.6f, 0.1f), P.slate);
        }
    }

    /// <summary>Keeps a quad facing the camera (shawarma glow).</summary>
    public sealed class Billboard : MonoBehaviour
    {
        static Camera cam;
        void LateUpdate()
        {
            if (!cam) cam = Camera.main;
            if (cam) transform.rotation = cam.transform.rotation;
        }
    }
}
