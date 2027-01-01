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

        /// <summary>Full-width striped barricade with a glowing top rail and up arrows: jump over it.
        /// Solid, bright and lane-wide so it reads from far away even at top speed.</summary>
        public static GameObject Low(Transform parent)
        {
            var k = new MeshKit();
            const float z = 0.2f, w = 2.0f;
            foreach (float x in new[] { -1.0f, 1.0f })
            {
                k.Box(new Vector3(x, 0.5f, z), new Vector3(0.16f, 1.0f, 0.16f), P.slate);              // posts
                k.Box(new Vector3(x, 0.04f, z), new Vector3(0.26f, 0.08f, 0.8f), P.slate);             // A-frame feet
                k.Box(new Vector3(x, 0.24f, z + 0.24f), new Vector3(0.1f, 0.56f, 0.1f), P.slate, new Vector3(-35, 0, 0));
                k.Ball(new Vector3(x, 1.06f, z), Vector3.one * 0.24f, P.signGlow);                     // warning lamps
            }
            k.Box(new Vector3(0, 0.62f, z + 0.03f), new Vector3(w, 0.62f, 0.08f), P.slate);            // solid backing: no see-through
            for (int i = 0; i < 8; i++)                                                                 // bold stripes
                k.Box(new Vector3(-w / 2 + 0.125f + i * 0.25f, 0.62f, z - 0.02f), new Vector3(0.25f, 0.56f, 0.06f), i % 2 == 0 ? P.kerbOrange : P.white);
            k.Box(new Vector3(0, 0.95f, z - 0.03f), new Vector3(w + 0.1f, 0.1f, 0.12f), P.signGlow);   // glowing top rail
            k.Box(new Vector3(0, 0.30f, z - 0.03f), new Vector3(w + 0.1f, 0.06f, 0.12f), P.slate);
            k.Box(new Vector3(0, 0.008f, -0.55f), new Vector3(w, 0.012f, 0.22f), P.kerbOrange);        // warning line on the road
            k.Chevron(new Vector3(-0.45f, 1.5f, z), 0.5f, true, P.chevron);                            // "jump" arrows
            k.Chevron(new Vector3(0.45f, 1.5f, z), 0.5f, true, P.chevron);
            var g = k.Bake("Low", parent);
            Quad(g.transform, "Glow", new Vector3(0, 0.7f, 0.1f), new Vector3(3.0f, 1.6f, 1), Tint(P.glowSoft, new Color(1f, 0.5f, 0.15f, 0.38f)));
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

        /// <summary>Street tram with a steel ramp in front (glowing stripes on the deck): run up the ramp and ride on the roof.
        /// z 0..rampLen = ramp (rises to the roof height), then the tram body to rampLen + len.
        /// The roof is flat at RunSession.RoofHeight so the runner's feet sit exactly on it.</summary>
        /// <param name="withRamp">false = a tram driving toward the runner: no ramp (it starts at z 0), bright headlights.</param>
        public static GameObject Train(Transform parent, GameConfig cfg, bool withRamp = true)
        {
            var tr = cfg.trains ?? new TrainsCfg();
            float len = (float)tr.len, roof = (float)DotBoard.Runner.RunSession.RoofHeight;
            float ramp = withRamp ? (float)tr.rampLen : 0f;
            float z0 = ramp, zc = ramp + len / 2;
            var k = new MeshKit();

            if (withRamp) RampParts(k, ramp, roof);

            // body: teal and cream tram, lit window band, rounded-ish nose, bogies
            TramBody(k, z0, zc, len, roof);
            var g = k.Bake(withRamp ? "Train" : "TramMoving", parent);
            if (withRamp) Quad(g.transform, "RampGlow", new Vector3(0, 1.0f, 0.4f), new Vector3(2.6f, 1.4f, 1), Tint(P.glowSoft, new Color(1f, 0.55f, 0.15f, 0.3f)));
            else
            {
                // headlights you can see from far away, and a warm glow on the road in front of it
                foreach (float x in new[] { -0.75f, 0.75f })
                    Quad(g.transform, "Headlight", new Vector3(x, 0.75f, -0.08f), new Vector3(1.1f, 1.1f, 1), Tint(P.glowSoft, new Color(1f, 0.95f, 0.75f, 0.85f)));
                var beam = Quad(g.transform, "Beam", new Vector3(0, 0.02f, -3.5f), new Vector3(2.4f, 7f, 1), Tint(P.glowSoft, new Color(1f, 0.9f, 0.6f, 0.22f)), false);
                beam.localRotation = Quaternion.Euler(90, 0, 0); // lying on the road
            }
            return g;
        }

        static void RampParts(MeshKit k, float ramp, float roof)
        {
            // ramp: a sloped steel deck with side rails, struts and glowing "up" arrows
            float slope = Mathf.Atan2(roof, ramp) * Mathf.Rad2Deg, deck = Mathf.Sqrt(ramp * ramp + roof * roof);
            k.Box(new Vector3(0, roof / 2 - 0.06f, ramp / 2), new Vector3(2.0f, 0.12f, deck), P.rampDeck, new Vector3(-slope, 0, 0));
            foreach (float x in new[] { -1.02f, 1.02f })
            {
                k.Box(new Vector3(x, roof / 2 + 0.1f, ramp / 2), new Vector3(0.08f, 0.2f, deck), P.kerbOrange, new Vector3(-slope, 0, 0)); // rail
                for (int i = 1; i <= 3; i++)
                {
                    float zz = ramp * i / 4f, h = roof * zz / ramp;
                    k.Box(new Vector3(x * 0.9f, h / 2, zz), new Vector3(0.1f, h, 0.1f), P.slate);                         // struts
                }
            }
            for (int i = 0; i < 4; i++) // glowing stripes across the deck: "run up here"
            {
                float zz = 0.7f + i * (ramp - 1.2f) / 3f, h = roof * zz / ramp + 0.01f;
                k.Box(new Vector3(0, h, zz), new Vector3(1.7f, 0.03f, 0.22f), P.chevron, new Vector3(-slope, 0, 0));
            }
            k.Box(new Vector3(0, 0.008f, -0.35f), new Vector3(2.0f, 0.012f, 0.22f), P.chevron);                                // glowing foot line
        }

        static void TramBody(MeshKit k, float z0, float zc, float len, float roof)
        {
            k.Box(new Vector3(0, 0.35f + (roof - 0.35f) / 2, zc), new Vector3(2.2f, roof - 0.35f, len), P.tramBody);
            k.Box(new Vector3(0, 1.0f, zc), new Vector3(2.22f, 0.5f, len - 0.1f), P.tramCream);                                 // cream waist band
            k.Box(new Vector3(0, 2.05f, zc), new Vector3(2.24f, 0.75f, len - 0.6f), P.windowGlow);                              // window band
            for (int i = 0; i < 6; i++) k.Box(new Vector3(0, 2.05f, z0 + 0.6f + i * (len - 1.2f) / 5f), new Vector3(2.26f, 0.8f, 0.12f), P.tramBody); // pillars
            k.Box(new Vector3(0, roof - 0.03f, zc), new Vector3(2.1f, 0.06f, len - 0.2f), P.tramCream);                          // flat roof deck
            k.Box(new Vector3(0, roof + 0.04f, zc), new Vector3(2.16f, 0.08f, 0.1f), P.kerbOrange);                              // mid roof seam
            foreach (float x in new[] { -1.05f, 1.05f }) k.Box(new Vector3(x, roof + 0.03f, zc), new Vector3(0.08f, 0.08f, len - 0.2f), P.kerbOrange); // roof edges
            k.Box(new Vector3(0, 1.75f, z0 - 0.02f), new Vector3(1.9f, 1.1f, 0.06f), P.glass);                                  // front screen (behind the ramp)
            foreach (float x in new[] { -0.75f, 0.75f }) k.Box(new Vector3(x, 0.75f, z0 - 0.03f), new Vector3(0.3f, 0.2f, 0.05f), P.headlight);
            foreach (float zz in new[] { z0 + 2.2f, z0 + len - 2.2f })
            {
                k.Box(new Vector3(0, 0.22f, zz), new Vector3(1.9f, 0.3f, 2.4f), P.slate);                                        // bogie
                foreach (float x in new[] { -0.95f, 0.95f })
                    foreach (float dz in new[] { -0.7f, 0.7f })
                        k.Cylinder(new Vector3(x, 0.3f, zz + dz), new Vector3(0.6f, 0.12f, 0.6f), P.tire, new Vector3(0, 0, 90));
            }
            foreach (float x in new[] { -0.8f, 0.8f }) k.Box(new Vector3(x, 0.9f, z0 + len - 0.02f), new Vector3(0.22f, 0.3f, 0.05f), P.tailLight);
        }

        // ------------------------------------------------------------------ pickups

        /// <summary>Signature gold coin (see SignatureArt.CoinBody) that spins and twinkles.</summary>
        public static GameObject Coin(Transform parent)
        {
            var body = SignatureArt.CoinBody(parent);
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

        /// <summary>The Signature Gold shawarma (SignatureArt.WrapBody): lattice wrap, paper sleeve, orange seal,
        /// a warm halo, a light beam and a glowing ring on the road so it is seen from far away.</summary>
        public static GameObject Shawarma(Transform parent)
        {
            var wrap = SignatureArt.WrapBody(parent);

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

        /// <summary>Colour of each power-up (token, halo, HUD bar, burst).</summary>
        public static Color PowerColor(PowerKind k) => k switch
        {
            PowerKind.Jetpack => new Color(1f, 0.55f, 0.15f),
            PowerKind.Shoes => new Color(0.35f, 0.95f, 0.35f),
            PowerKind.Magnet => new Color(1f, 0.25f, 0.28f),
            _ => new Color(0.35f, 0.75f, 1f),
        };

        /// <summary>A floating power-up token: the item inside a glowing ring, a halo and a light beam,
        /// each kind in its own colour and shape so it reads at a glance.</summary>
        public static GameObject Power(Transform parent, PowerKind kind)
        {
            var col = PowerColor(kind);
            var root = new GameObject("Power" + kind);
            root.transform.SetParent(parent, false);
            var spin = new GameObject("Spin").transform;
            spin.SetParent(root.transform, false);
            spin.localPosition = new Vector3(0, 1.2f, 0);

            var k = new MeshKit();
            switch (kind)
            {
                case PowerKind.Jetpack:
                    foreach (float x in new[] { -0.17f, 0.17f })
                    {
                        k.Cylinder(new Vector3(x, 0.05f, 0), new Vector3(0.26f, 0.62f, 0.26f), P.jetMetal);
                        k.Ball(new Vector3(x, 0.36f, 0), new Vector3(0.26f, 0.2f, 0.26f), P.magnetRed);
                        k.Shape(ProcMesh.Frustum, new Vector3(x, -0.36f, 0), new Vector3(0.22f, 0.2f, 0.22f), P.slate, new Vector3(180, 0, 0));
                        k.Shape(ProcMesh.Frustum, new Vector3(x, -0.56f, 0), new Vector3(0.18f, 0.3f, 0.18f), P.flame, new Vector3(180, 0, 0));
                    }
                    k.Box(new Vector3(0, 0.1f, -0.1f), new Vector3(0.36f, 0.42f, 0.1f), P.slate);
                    k.Box(new Vector3(0, 0.12f, 0.14f), new Vector3(0.12f, 0.12f, 0.02f), P.chevron);
                    break;
                case PowerKind.Shoes:
                    k.Box(new Vector3(0, -0.12f, 0.02f), new Vector3(0.32f, 0.09f, 0.62f), P.white);                  // sole
                    k.Ball(new Vector3(0, 0.02f, -0.06f), new Vector3(0.32f, 0.26f, 0.5f), P.springGreen);             // upper
                    k.Ball(new Vector3(0, 0.0f, 0.2f), new Vector3(0.28f, 0.18f, 0.28f), P.springGreen);               // toe
                    k.Box(new Vector3(0, 0.18f, -0.22f), new Vector3(0.26f, 0.16f, 0.14f), P.springGreen);             // heel collar
                    for (int i = 0; i < 3; i++) k.Box(new Vector3(0, 0.08f, 0.0f + i * 0.08f), new Vector3(0.24f, 0.02f, 0.03f), P.white); // laces
                    for (int i = 0; i < 4; i++) k.Shape(ProcMesh.Torus, new Vector3(0, -0.2f - i * 0.07f, 0.02f), new Vector3(0.24f, 0.35f, 0.24f), P.chrome); // spring
                    break;
                case PowerKind.Magnet:
                    foreach (float x in new[] { -0.2f, 0.2f })
                    {
                        k.Box(new Vector3(x, 0.08f, 0), new Vector3(0.16f, 0.46f, 0.18f), P.magnetRed);
                        k.Box(new Vector3(x, 0.36f, 0), new Vector3(0.17f, 0.12f, 0.19f), P.chrome);                  // silver tips
                    }
                    k.Box(new Vector3(0, -0.18f, 0), new Vector3(0.56f, 0.16f, 0.18f), P.magnetRed);
                    k.Ball(new Vector3(-0.2f, -0.16f, 0), new Vector3(0.18f, 0.18f, 0.18f), P.magnetRed);
                    k.Ball(new Vector3(0.2f, -0.16f, 0), new Vector3(0.18f, 0.18f, 0.18f), P.magnetRed);
                    break;
                default: // shield
                    k.Box(new Vector3(0, 0.06f, 0.02f), new Vector3(0.5f, 0.46f, 0.08f), P.shieldBlue);
                    k.Ball(new Vector3(0, -0.17f, 0.02f), new Vector3(0.5f, 0.42f, 0.08f), P.shieldBlue);
                    k.Box(new Vector3(0, 0.0f, 0.07f), new Vector3(0.08f, 0.42f, 0.02f), P.white);
                    k.Box(new Vector3(0, 0.08f, 0.07f), new Vector3(0.3f, 0.08f, 0.02f), P.white);
                    break;
            }
            k.Shape(ProcMesh.Torus, Vector3.zero, new Vector3(1.05f, 0.5f, 1.05f), P.chevron, new Vector3(90, 0, 0));    // ring around the item
            var item = k.Bake("Item", spin);
            item.transform.localScale = Vector3.one * 1.1f;

            var ringTint = new Material(P.glowSoft) { color = new Color(col.r, col.g, col.b, 0.6f) };
            Quad(root.transform, "Halo", new Vector3(0, 1.2f, 0.05f), Vector3.one * 2.0f, ringTint);
            Quad(root.transform, "Beam", new Vector3(0, 2.6f, 0.1f), new Vector3(0.6f, 4.6f, 1), new Material(P.glowSoft) { color = new Color(col.r, col.g, col.b, 0.2f) });
            var floor = new MeshKit();
            floor.Shape(ProcMesh.Torus, new Vector3(0, 0.06f, 0), new Vector3(1.2f, 0.22f, 1.2f), P.chevron);
            floor.Bake("Ring", root.transform);
            var s1 = Quad(root.transform, "Sparkle1", new Vector3(0.4f, 1.65f, -0.1f), Vector3.one * 0.45f, Tint(P.sparkle, col));
            var s2 = Quad(root.transform, "Sparkle2", new Vector3(-0.42f, 0.9f, -0.1f), Vector3.one * 0.35f, Tint(P.sparkle, col));
            var parts = root.AddComponent<PickupParts>();
            parts.spin = spin; parts.baseY = 1.2f; parts.sparkles = new[] { s1, s2 };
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
            main.startSize = new ParticleSystem.MinMaxCurve(0.14f, 0.26f);
            main.startColor = new Color(1, 1, 1, 0.4f);
            main.maxParticles = 12;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            var em = ps.emission; em.rateOverTime = 7f;
            var shape = ps.shape; shape.shapeType = ParticleSystemShapeType.Circle; shape.radius = 0.1f; shape.rotation = new Vector3(-90, 0, 0);
            var col = ps.colorOverLifetime; col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                         new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(0.22f, 0.25f), new GradientAlphaKey(0, 1) });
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
