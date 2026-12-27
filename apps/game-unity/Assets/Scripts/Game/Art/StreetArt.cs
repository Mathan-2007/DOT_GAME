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
        /// <summary>Any mesh (ProcMesh shapes), placed like the others.</summary>
        public MeshKit Shape(Mesh mesh, Vector3 pos, Vector3 size, Material m, Vector3 euler = default) => Add(mesh, pos, size, m, euler);
        /// <summary>A flat "V" (down) or "^" (up) arrow facing -z, centred on pos.</summary>
        public MeshKit Chevron(Vector3 pos, float size, bool up, Material m)
        {
            float a = up ? 45f : -45f, w = size * 0.62f, t = size * 0.17f, d = size * 0.22f;
            Box(pos + new Vector3(-d, 0, 0), new Vector3(w, t, 0.03f), m, new Vector3(0, 0, a));
            Box(pos + new Vector3(d, 0, 0), new Vector3(w, t, 0.03f), m, new Vector3(0, 0, -a));
            return this;
        }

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

    /// <summary>Procedural meshes the built-in primitives do not have (cached, built once).</summary>
    public static class ProcMesh
    {
        static Mesh torus, frustum;

        /// <summary>Ring in the XZ plane: major radius 0.5, tube radius 0.12 (scale it).</summary>
        public static Mesh Torus => torus ? torus : torus = BuildTorus(0.5f, 0.12f, 28, 10);
        /// <summary>Capped tube along Y, height 1 (-0.5..0.5): bottom radius 0.5, top radius 0.5 * 1.3.</summary>
        public static Mesh Frustum => frustum ? frustum : frustum = BuildFrustum(0.5f, 0.65f, 1f, 22);

        static Mesh BuildTorus(float R, float r, int su, int sv)
        {
            var v = new List<Vector3>(); var n = new List<Vector3>(); var tri = new List<int>();
            for (int i = 0; i <= su; i++)
            {
                float u = i / (float)su * Mathf.PI * 2;
                var c = new Vector3(Mathf.Cos(u), 0, Mathf.Sin(u));
                for (int j = 0; j <= sv; j++)
                {
                    float w = j / (float)sv * Mathf.PI * 2;
                    var dir = c * Mathf.Cos(w) + Vector3.up * Mathf.Sin(w);
                    v.Add(c * R + dir * r); n.Add(dir);
                }
            }
            for (int i = 0; i < su; i++)
                for (int j = 0; j < sv; j++)
                {
                    int a = i * (sv + 1) + j, b = a + sv + 1;
                    tri.AddRange(new[] { a, a + 1, b, b, a + 1, b + 1 });
                }
            var m = new Mesh { name = "Torus" };
            m.SetVertices(v); m.SetNormals(n); m.SetTriangles(tri, 0); m.RecalculateBounds();
            return m;
        }

        static Mesh BuildFrustum(float rb, float rt, float h, int seg)
        {
            var v = new List<Vector3>(); var n = new List<Vector3>(); var tri = new List<int>();
            float y0 = -h / 2, y1 = h / 2, slope = (rb - rt) / h;
            for (int i = 0; i <= seg; i++)
            {
                float u = i / (float)seg * Mathf.PI * 2;
                var c = new Vector3(Mathf.Cos(u), 0, Mathf.Sin(u));
                var nn = (c + Vector3.up * slope).normalized;
                v.Add(c * rb + Vector3.up * y0); n.Add(nn);
                v.Add(c * rt + Vector3.up * y1); n.Add(nn);
            }
            for (int i = 0; i < seg; i++) { int a = i * 2; tri.AddRange(new[] { a, a + 1, a + 2, a + 2, a + 1, a + 3 }); }
            foreach (var (y, r, up) in new[] { (y0, rb, false), (y1, rt, true) })
            {
                int centre = v.Count;
                v.Add(new Vector3(0, y, 0)); n.Add(up ? Vector3.up : Vector3.down);
                for (int i = 0; i <= seg; i++)
                {
                    float u = i / (float)seg * Mathf.PI * 2;
                    v.Add(new Vector3(Mathf.Cos(u) * r, y, Mathf.Sin(u) * r)); n.Add(up ? Vector3.up : Vector3.down);
                }
                for (int i = 0; i < seg; i++)
                    tri.AddRange(up ? new[] { centre, centre + i + 2, centre + i + 1 } : new[] { centre, centre + i + 1, centre + i + 2 });
            }
            var m = new Mesh { name = "Frustum" };
            m.SetVertices(v); m.SetNormals(n); m.SetTriangles(tri, 0); m.RecalculateBounds();
            return m;
        }
    }

    /// <summary>Parts the track streamer animates (no per-object Update: one loop moves them all).</summary>
    public sealed class PickupParts : MonoBehaviour
    {
        public Transform spin;        // turns around Y (and bobs)
        public Transform[] sparkles;  // twinkle
        public float baseY;           // spin's resting height
    }

    public static class StreetArt
    {
        static ArtPalette P => ArtPalette.Get();

        static Material Tint(Material sprite, Color c) => new Material(sprite) { color = c };

        static Transform Quad(Transform parent, string name, Vector3 pos, Vector3 scale, Material m, bool billboard = true)
        {
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Object.Destroy(q.GetComponent<Collider>());
            q.name = name;
            q.transform.SetParent(parent, false);
            q.transform.localPosition = pos;
            q.transform.localScale = scale;
            var r = q.GetComponent<MeshRenderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            if (billboard) q.AddComponent<Billboard>();
            return q.transform;
        }

        // ------------------------------------------------------------------ obstacles
        // Each obstacle says what to do: low hurdle with UP arrows = jump; high banner with
        // DOWN arrows and a lit gap under it = roll; truck = change lane.

        /// <summary>Knee-high striped hurdle with glowing up arrows: jump over it.</summary>
        public static GameObject Low(Transform parent)
        {
            var k = new MeshKit();
            foreach (float x in new[] { -0.88f, 0.88f })
            {
                k.Box(new Vector3(x, 0.38f, 0.2f), new Vector3(0.14f, 0.76f, 0.14f), P.white);
                k.Box(new Vector3(x, 0.04f, 0.2f), new Vector3(0.22f, 0.08f, 0.7f), P.slate);       // A-frame feet
                k.Box(new Vector3(x, 0.2f, 0.42f), new Vector3(0.1f, 0.5f, 0.1f), P.slate, new Vector3(-35, 0, 0));
                k.Ball(new Vector3(x, 0.8f, 0.2f), Vector3.one * 0.16f, P.signGlow);                  // warning lamps
            }
            for (int i = 0; i < 6; i++) // chunky diagonal-striped board
                k.Box(new Vector3(-0.79f + i * 0.316f, 0.55f, 0.2f), new Vector3(0.316f, 0.36f, 0.12f), i % 2 == 0 ? P.kerbOrange : P.white);
            k.Box(new Vector3(0, 0.73f, 0.2f), new Vector3(1.86f, 0.04f, 0.13f), P.slate);
            k.Box(new Vector3(0, 0.37f, 0.2f), new Vector3(1.86f, 0.04f, 0.13f), P.slate);
            // two up arrows hovering above: "jump"
            k.Chevron(new Vector3(-0.42f, 1.15f, 0.2f), 0.42f, true, P.chevron);
            k.Chevron(new Vector3(0.42f, 1.15f, 0.2f), 0.42f, true, P.chevron);
            var g = k.Bake("Low", parent);
            Quad(g.transform, "Glow", new Vector3(0, 0.55f, 0.12f), new Vector3(2.4f, 1.1f, 1), Tint(P.glowSoft, new Color(1f, 0.45f, 0.12f, 0.25f)));
            return g;
        }

        /// <summary>High "DOT BOARD" banner on tall posts, open and lit underneath: roll under it.</summary>
        public static GameObject Bar(Transform parent)
        {
            var k = new MeshKit();
            foreach (float x in new[] { -1.02f, 1.02f })
            {
                k.Box(new Vector3(x, 1.5f, 0.2f), new Vector3(0.14f, 3.0f, 0.14f), P.slate);
                for (int i = 0; i < 4; i++) k.Box(new Vector3(x, 0.2f + i * 0.28f, 0.2f), new Vector3(0.16f, 0.14f, 0.16f), i % 2 == 0 ? P.kerbOrange : P.white); // striped feet
            }
            k.Box(new Vector3(0, 1.9f, 0.2f), new Vector3(2.2f, 1.1f, 0.16f), P.slate);               // banner (bottom at 1.35 m)
            k.Box(new Vector3(0, 1.9f, 0.11f), new Vector3(2.06f, 0.96f, 0.02f), P.bagGold);
            k.Box(new Vector3(0, 1.36f, 0.12f), new Vector3(2.2f, 0.06f, 0.06f), P.signGlow);         // glowing bottom edge
            k.Cylinder(new Vector3(-0.66f, 1.95f, 0.09f), new Vector3(0.46f, 0.03f, 0.46f), P.orange, new Vector3(90, 0, 0)); // the dot
            for (int i = 0; i < 3; i++) k.Chevron(new Vector3(0.0f + i * 0.36f, 1.95f, 0.08f), 0.34f, false, P.chevron); // "roll" arrows
            k.Box(new Vector3(0, 2.52f, 0.2f), new Vector3(2.3f, 0.12f, 0.2f), P.slate);
            var g = k.Bake("Bar", parent);
            // light spilling into the gap so it reads as "go under"
            Quad(g.transform, "Gap", new Vector3(0, 0.62f, 0.25f), new Vector3(1.9f, 1.2f, 1), Tint(P.glowSoft, new Color(1f, 0.75f, 0.4f, 0.16f)));
            return g;
        }

        /// <summary>Dot Board delivery truck, cab and headlights toward the runner: change lane.</summary>
        public static GameObject Truck(Transform parent, GameConfig cfg)
        {
            float len = (float)cfg.density.truckLen, boxLen = len - 2.4f, boxZ = 2.4f + boxLen / 2;
            var k = new MeshKit();
            k.Box(new Vector3(0, 1.1f, 1.2f), new Vector3(2.0f, 1.5f, 2.2f), P.orange);               // cab
            k.Box(new Vector3(0, 2.0f, 1.45f), new Vector3(1.92f, 0.45f, 1.7f), P.orange, new Vector3(-8, 0, 0)); // sloped roof
            k.Box(new Vector3(0, 2.32f, 1.6f), new Vector3(1.6f, 0.12f, 0.3f), P.signGlow);           // roof light bar
            k.Box(new Vector3(0, 1.55f, 0.09f), new Vector3(1.76f, 0.72f, 0.05f), P.glass);           // windscreen
            k.Box(new Vector3(0, 1.93f, 0.1f), new Vector3(1.84f, 0.06f, 0.06f), P.slate);            // frame
            k.Box(new Vector3(0, 0.82f, 0.06f), new Vector3(1.1f, 0.42f, 0.06f), P.chrome);           // grille
            for (int i = 0; i < 4; i++) k.Box(new Vector3(0, 0.66f + i * 0.1f, 0.03f), new Vector3(1.0f, 0.03f, 0.03f), P.slate);
            k.Box(new Vector3(0, 0.42f, 0.05f), new Vector3(2.1f, 0.26f, 0.14f), P.slate);            // bumper
            foreach (float x in new[] { -0.78f, 0.78f })
            {
                k.Box(new Vector3(x, 0.84f, 0.03f), new Vector3(0.32f, 0.22f, 0.06f), P.headlight);
                k.Box(new Vector3(x * 1.32f, 1.6f, 0.4f), new Vector3(0.08f, 0.32f, 0.2f), P.slate);  // mirrors
            }
            k.Box(new Vector3(0, 1.75f, boxZ), new Vector3(2.16f, 2.7f, boxLen), P.white);            // cargo box
            k.Box(new Vector3(0, 0.6f, boxZ), new Vector3(2.18f, 0.24f, boxLen - 0.1f), P.orange);    // stripe
            k.Box(new Vector3(0, 3.12f, boxZ), new Vector3(2.0f, 0.06f, boxLen - 0.2f), P.kerbOrange);// roof trim
            foreach (float side in new[] { -1.09f, 1.09f })
            {
                k.Cylinder(new Vector3(side, 1.95f, boxZ - 0.6f), new Vector3(1.3f, 0.04f, 1.3f), P.orange, new Vector3(0, 0, 90));   // logo dot
                k.Box(new Vector3(side, 1.95f, boxZ + 1.0f), new Vector3(0.03f, 0.5f, 1.6f), P.slate);                              // name panel
                foreach (float z in new[] { 1.3f, boxZ - boxLen * 0.25f, boxZ + boxLen * 0.3f })
                {
                    k.Cylinder(new Vector3(side * 0.88f, 0.42f, z), new Vector3(0.86f, 0.34f, 0.86f), P.tire, new Vector3(0, 0, 90));
                    k.Cylinder(new Vector3(side * 0.97f, 0.42f, z), new Vector3(0.42f, 0.04f, 0.42f), P.chrome, new Vector3(0, 0, 90)); // hub
                }
            }
            foreach (float x in new[] { -0.9f, 0.9f }) k.Box(new Vector3(x, 0.9f, len - 0.02f), new Vector3(0.22f, 0.3f, 0.05f), P.tailLight);
            return k.Bake("Truck", parent);
        }

        // ------------------------------------------------------------------ pickups

        /// <summary>Thick gold coin: rounded rim, recessed face, orange Dot Board dot, twinkle.</summary>
        public static GameObject Coin(Transform parent)
        {
            var k = new MeshKit();
            var face = new Vector3(90, 0, 0);
            k.Cylinder(Vector3.zero, new Vector3(0.62f, 0.1f, 0.62f), P.coinFace, face);                     // body (recessed face)
            k.Shape(ProcMesh.Torus, Vector3.zero, new Vector3(0.64f, 0.75f, 0.64f), P.coin, face);            // rounded rim, stands proud
            foreach (float z in new[] { -0.052f, 0.052f })
            {
                k.Cylinder(new Vector3(0, 0, z), new Vector3(0.3f, 0.012f, 0.3f), P.coin, face);              // raised medallion
                k.Cylinder(new Vector3(0, 0, z * 1.18f), new Vector3(0.17f, 0.012f, 0.17f), P.kerbOrange, face); // orange dot
            }
            var body = k.Bake("Coin", parent);
            var root = new GameObject("Coin");
            root.transform.SetParent(parent, false);
            var spin = new GameObject("Spin").transform;
            spin.SetParent(root.transform, false);
            spin.localPosition = new Vector3(0, 1.0f, 0);
            body.transform.SetParent(spin, false);
            var sp = Quad(root.transform, "Sparkle", new Vector3(0.2f, 1.22f, -0.1f), Vector3.one * 0.45f, Tint(P.sparkle, new Color(1f, 0.95f, 0.75f, 0.9f)));
            var parts = root.AddComponent<PickupParts>();
            parts.spin = spin; parts.baseY = 1.0f; parts.sparkles = new[] { sp };
            return root;
        }

        /// <summary>The golden shawarma: grilled wrap in a Dot Board paper sleeve, filling on top,
        /// a warm halo, a light beam and a glowing ring on the road so it is seen from far away.</summary>
        public static GameObject Shawarma(Transform parent)
        {
            // a tall rolled wrap (not a cup): tortilla roll with a rounded lip, filling peeking out,
            // Dot Board paper sleeve on the lower half
            var k = new MeshKit();
            k.Cylinder(new Vector3(0, 0.02f, 0), new Vector3(0.36f, 0.86f, 0.36f), P.tortilla);              // roll
            k.Shape(ProcMesh.Torus, new Vector3(0, 0.45f, 0), new Vector3(0.36f, 0.5f, 0.36f), P.tortilla);  // rounded top lip
            k.Box(new Vector3(0.0f, 0.18f, -0.17f), new Vector3(0.05f, 0.5f, 0.02f), P.grill, new Vector3(0, 0, 25)); // wrap fold line
            k.Ball(new Vector3(0, 0.5f, 0), new Vector3(0.3f, 0.22f, 0.3f), P.chicken);                      // filling
            for (int i = 0; i < 6; i++)
            {
                float a = i * 60f * Mathf.Deg2Rad;
                k.Ball(new Vector3(Mathf.Cos(a) * 0.12f, 0.58f, Mathf.Sin(a) * 0.12f), new Vector3(0.13f, 0.14f, 0.13f), i % 2 == 0 ? P.lettuce : P.tomato);
            }
            k.Ball(new Vector3(0.02f, 0.66f, 0), new Vector3(0.14f, 0.05f, 0.14f), P.sauce);                  // garlic sauce
            k.Cylinder(new Vector3(0, -0.2f, 0), new Vector3(0.39f, 0.5f, 0.39f), P.paper);                  // paper sleeve
            k.Cylinder(new Vector3(0, 0.03f, 0), new Vector3(0.4f, 0.06f, 0.4f), P.kerbOrange);              // sleeve band
            k.Cylinder(new Vector3(0, -0.22f, -0.19f), new Vector3(0.14f, 0.02f, 0.14f), P.orange, new Vector3(90, 0, 0)); // logo dots
            k.Cylinder(new Vector3(0, -0.22f, 0.19f), new Vector3(0.14f, 0.02f, 0.14f), P.orange, new Vector3(90, 0, 0));
            var wrap = k.Bake("Wrap", parent);

            var root = new GameObject("Shawarma");
            root.transform.SetParent(parent, false);
            var spin = new GameObject("Spin").transform;
            spin.SetParent(root.transform, false);
            spin.localPosition = new Vector3(0, 1.25f, 0);
            wrap.transform.SetParent(spin, false);
            wrap.transform.localEulerAngles = new Vector3(0, 0, 16);
            wrap.transform.localScale = Vector3.one * 1.25f;

            Quad(root.transform, "Halo", new Vector3(0, 1.3f, 0.05f), Vector3.one * 2.1f, Tint(P.glowSoft, new Color(1f, 0.62f, 0.18f, 0.55f)));
            Quad(root.transform, "Beam", new Vector3(0, 2.6f, 0.1f), new Vector3(0.7f, 5.2f, 1), Tint(P.glowSoft, new Color(1f, 0.8f, 0.35f, 0.22f)));
            var ring = new MeshKit();
            ring.Shape(ProcMesh.Torus, new Vector3(0, 0.06f, 0), new Vector3(1.3f, 0.25f, 1.3f), P.chevron);
            ring.Bake("Ring", root.transform);
            var s1 = Quad(root.transform, "Sparkle1", new Vector3(0.35f, 1.7f, -0.1f), Vector3.one * 0.5f, Tint(P.sparkle, new Color(1f, 0.9f, 0.6f, 1f)));
            var s2 = Quad(root.transform, "Sparkle2", new Vector3(-0.4f, 1.0f, -0.1f), Vector3.one * 0.38f, Tint(P.sparkle, new Color(1f, 0.9f, 0.6f, 1f)));
            Steam(root.transform, new Vector3(0, 1.95f, 0));
            var parts = root.AddComponent<PickupParts>();
            parts.spin = spin; parts.baseY = 1.25f; parts.sparkles = new[] { s1, s2 };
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
        // Subway Surfers trick: the play lanes are the brightest, warmest thing on screen; the
        // sides are dark and cool and fade into fog. Paver seams across the lanes sell the speed.

        /// <summary>One 10 m piece of the food street. variant picks the roadside dressing.</summary>
        public static GameObject Chunk(Transform parent, float length, int variant, bool lightsAcross)
        {
            var k = new MeshKit();
            float L = length, mid = L / 2;
            k.Box(new Vector3(0, -0.06f, mid), new Vector3(7.2f, 0.1f, L), P.gutter);                          // dark base
            foreach (float lx in new[] { -2.2f, 0f, 2.2f })
            {
                k.Box(new Vector3(lx, -0.005f, mid), new Vector3(1.76f, 0.03f, L), P.laneBed);               // bright lane bed, raised a touch
                for (int i = 0; i < 4; i++)                                                                    // paver seams (speed lines)
                    k.Box(new Vector3(lx, 0.012f, 1.25f + i * 2.5f), new Vector3(1.74f, 0.006f, 0.06f), P.seam);
            }
            foreach (float x in new[] { -1.1f, 1.1f })                                                         // dashed lane dividers
                for (int i = 0; i < 3; i++) k.Box(new Vector3(x, 0.0f, 0.9f + i * 3.33f), new Vector3(0.08f, 0.012f, 1.4f), P.laneDash);
            foreach (float s in new[] { -1f, 1f })
            {
                for (int i = 0; i < 5; i++)                                                                    // orange/white kerb blocks
                    k.Box(new Vector3(s * 3.45f, 0.12f, 1f + i * 2f), new Vector3(0.4f, 0.26f, 2f), (i + variant) % 2 == 0 ? P.kerbOrange : P.white);
                k.Box(new Vector3(s * 4.95f, 0.1f, mid), new Vector3(2.6f, 0.2f, L), P.sidewalk);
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
                float t = i / (float)(bulbs - 1), x = Mathf.Lerp(-6.4f, 6.4f, t), y = 7.6f - 0.6f * (1 - (2 * t - 1) * (2 * t - 1)); // sags to 7 m: well above the camera
                k.Ball(new Vector3(x, y - 0.08f, z), Vector3.one * 0.1f, P.bulbGlow);
                if (i > 0)
                {
                    var a = new Vector3(prevX, prevY, z); var b = new Vector3(x, y, z);
                    k.Box((a + b) / 2, new Vector3(Vector3.Distance(a, b), 0.025f, 0.025f), P.slate, new Vector3(0, 0, Mathf.Atan2(b.y - a.y, b.x - a.x) * Mathf.Rad2Deg));
                }
                prevX = x; prevY = y;
            }
            foreach (float s in new[] { -1f, 1f }) k.Cylinder(new Vector3(s * 6.4f, 3.8f, z), new Vector3(0.1f, 7.6f, 0.1f), P.slate);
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
