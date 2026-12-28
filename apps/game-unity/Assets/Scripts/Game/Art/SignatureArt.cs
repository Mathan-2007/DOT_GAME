using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DotBoard.Game.Art
{
    /// <summary>
    /// The pickups in the Dot Board signature look (gold line-art wrap, diamond lattice, orange dot):
    /// a thick runner-game gold coin and the "Signature Gold" shawarma, all procedural.
    /// </summary>
    public static class SignatureArt
    {
        static ArtPalette P => ArtPalette.Get();

        // ------------------------------------------------------------------ materials (built once)
        static Material goldLine, tortillaLattice, paperLines, paperClean, charred, seal, roast;

        static Material GoldLine
        {
            get
            {
                if (goldLine) return goldLine;
                // inverted-hull outline: the back faces of a slightly bigger copy, bright gold
                goldLine = ArtPalette.Lit("GoldLine", new Color(0.95f, 0.72f, 0.28f), 0.6f, new Color(1f, 0.66f, 0.2f) * 1.1f);
                if (goldLine.HasProperty("_Cull")) goldLine.SetFloat("_Cull", (float)CullMode.Front);
                return goldLine;
            }
        }

        static Material TortillaLattice
        {
            get
            {
                if (tortillaLattice) return tortillaLattice;
                tortillaLattice = ArtPalette.Lit("TortillaLattice", Color.white, 0.3f, new Color(0.32f, 0.18f, 0.05f));
                tortillaLattice.mainTexture = LatticeTexture(256);
                tortillaLattice.mainTextureScale = new Vector2(8, 2.6f);
                if (tortillaLattice.HasProperty("_BaseMap")) { tortillaLattice.SetTexture("_BaseMap", tortillaLattice.mainTexture); tortillaLattice.SetTextureScale("_BaseMap", new Vector2(8, 2.6f)); }
                return tortillaLattice;
            }
        }

        static Material PaperLines
        {
            get
            {
                if (paperLines) return paperLines;
                paperLines = ArtPalette.Lit("PaperLines", Color.white, 0.2f, new Color(0.22f, 0.2f, 0.17f));
                var tex = PaperTexture(256);
                paperLines.mainTexture = tex;
                paperLines.mainTextureScale = new Vector2(3, 1);
                if (paperLines.HasProperty("_BaseMap")) { paperLines.SetTexture("_BaseMap", tex); paperLines.SetTextureScale("_BaseMap", new Vector2(3, 1)); }
                return paperLines;
            }
        }

        static Material PaperClean => paperClean ? paperClean : paperClean = ArtPalette.Lit("PaperClean", new Color(0.97f, 0.94f, 0.87f), 0.35f, new Color(0.2f, 0.19f, 0.16f));
        static Material Charred => charred ? charred : charred = ArtPalette.Lit("Charred", new Color(0.42f, 0.2f, 0.08f), 0.35f, new Color(0.16f, 0.06f, 0.01f));
        static Material Roast => roast ? roast : roast = ArtPalette.Lit("Roast", new Color(0.86f, 0.47f, 0.18f), 0.45f, new Color(0.35f, 0.14f, 0.02f));
        static Material Seal => seal ? seal : seal = ArtPalette.Lit("Seal", new Color(0.95f, 0.40f, 0.12f), 0.55f, new Color(0.95f, 0.35f, 0.08f) * 0.45f);

        // ------------------------------------------------------------------ coin
        const float CoinR = 0.34f, FaceR = 0.245f;

        /// <summary>Thick bevelled gold coin (faces +-z): raised rim, recessed face with the wrap's
        /// diamond lattice embossed in it, an orange dot dome in a gold ring, reeded edge.</summary>
        public static GameObject CoinBody(Transform parent)
        {
            var k = new MeshKit();
            // one smooth polished piece: soft rounded rim, gently dished face (smooth-shaded, many segments)
            var prof = new List<Vector2> { new Vector2(0, 0.036f) };
            prof.Add(new Vector2(FaceR * 0.9f, 0.036f));
            prof.Add(new Vector2(FaceR, 0.040f));
            for (int i = 0; i <= 10; i++)                                   // rounded rim, half circle over the edge
            {
                float a = Mathf.PI * 0.5f - i / 10f * Mathf.PI;
                prof.Add(new Vector2(0.30f + Mathf.Cos(a) * 0.04f * 1.0f, Mathf.Sin(a) * 0.062f));
            }
            prof.Add(new Vector2(FaceR, -0.040f));
            prof.Add(new Vector2(FaceR * 0.9f, -0.036f));
            prof.Add(new Vector2(0, -0.036f));
            k.Shape(Lathe(prof.ToArray(), 64, true), Vector3.zero, Vector3.one, P.coin);
            foreach (float s in new[] { 1f, -1f })
            {
                // the Dot: a flat orange disc with a soft bevel, set in a thin bright gold ring
                k.Shape(Lathe(new[] { new Vector2(0, 0.012f), new Vector2(0.088f, 0.012f), new Vector2(0.1f, 0.0f) }, 48, true),
                        Vector3.up * (s * 0.036f), Vector3.one, Seal, s > 0 ? Vector3.zero : new Vector3(180, 0, 0));
                k.Shape(ProcMesh.Torus, Vector3.up * (s * 0.038f), new Vector3(0.215f, 0.08f, 0.215f), P.coin);
                k.Shape(ProcMesh.Torus, Vector3.up * (s * 0.04f), new Vector3(0.47f, 0.035f, 0.47f), P.coin);   // thin minted ring
            }
            var body = k.Bake("CoinBody", parent);
            body.transform.localEulerAngles = new Vector3(90, 0, 0); // faces look along z (towards the runner)
            return body;
        }

        // ------------------------------------------------------------------ shawarma
        /// <summary>The Signature Gold wrap: golden tortilla roll with the diamond lattice, a cream paper
        /// sleeve with a slanted fold and gold line edges, the orange Dot seal, grilled chicken spilling
        /// out of the top with a bite taken, and a gold outline like the logo's line art.</summary>
        public static GameObject WrapBody(Transform parent)
        {
            var k = new MeshKit();
            const float R = 0.19f;
            // golden tortilla roll (smooth, soft lattice), rounded at the top
            var roll = new[]
            {
                new Vector2(0.0f, 0.33f), new Vector2(R * 0.82f, 0.335f), new Vector2(R * 0.99f, 0.31f), new Vector2(R * 1.04f, 0.26f),
                new Vector2(R * 1.05f, 0.05f), new Vector2(R * 1.0f, -0.4f), new Vector2(0, -0.42f),
            };
            k.Shape(Lathe(roll, 40, true), Vector3.zero, Vector3.one, TortillaLattice);
            // cream paper sleeve with one clean slanted fold and a gold edge
            const float pr = R * 1.12f, yb = -0.46f;
            k.Shape(Sleeve(pr, yb, -0.04f, 0.1f, 48), Vector3.zero, Vector3.one, PaperClean);
            k.Shape(EdgeBand(pr + 0.003f, -0.04f, 0.1f, 0.026f, 48), Vector3.zero, Vector3.one, P.coin);
            k.Shape(Lathe(new[] { new Vector2(pr, yb), new Vector2(pr * 0.9f, yb - 0.03f), new Vector2(0, yb - 0.035f) }, 48, true), Vector3.zero, Vector3.one, PaperClean);
            // the orange Dot seal on the front, in a gold ring
            var front = new Vector3(0, -0.25f, -pr - 0.006f);
            k.Shape(Lathe(new[] { new Vector2(0, 0.01f), new Vector2(0.07f, 0.01f), new Vector2(0.08f, 0f) }, 40, true), front, Vector3.one, Seal, new Vector3(-90, 0, 0));
            k.Shape(ProcMesh.Torus, front + new Vector3(0, 0, -0.002f), new Vector3(0.17f, 0.1f, 0.17f), P.coin, new Vector3(90, 0, 0));
            // filling: a low roast mound heaped with big chunks, lettuce poking out at the rim
            k.Shape(Lathe(new[] { new Vector2(0, 0.42f), new Vector2(0.1f, 0.41f), new Vector2(0.17f, 0.37f), new Vector2(0.19f, 0.33f), new Vector2(0, 0.32f) }, 32, true),
                    Vector3.zero, Vector3.one, Roast);
            foreach (var (a, rr, y, dark) in new[] { (0f, 0.1f, 0.44f, false), (52f, 0.12f, 0.43f, true), (104f, 0.09f, 0.46f, false), (156f, 0.12f, 0.43f, false),
                                                     (208f, 0.1f, 0.45f, true), (250f, 0.11f, 0.44f, false), (90f, 0.02f, 0.49f, false), (230f, 0.03f, 0.5f, true) })
            {
                var p = Quaternion.Euler(0, a, 0) * new Vector3(rr, 0, 0) + Vector3.up * y;
                k.Ball(p, Half(new Vector3(0.1f, 0.075f, 0.2f)), dark ? Charred : Roast, new Vector3(-25, a + 70, 20));
            }
            foreach (float a in new[] { 25f, 120f, 200f, 275f })
            {
                var p = Quaternion.Euler(0, a, 0) * new Vector3(0.18f, 0, 0) + Vector3.up * 0.38f;
                k.Ball(p, Half(new Vector3(0.15f, 0.05f, 0.12f)), P.lettuce, new Vector3(0, a, 40));
            }
            k.Ball(new Vector3(-0.05f, 0.5f, -0.05f), Half(new Vector3(0.07f, 0.055f, 0.07f)), P.tomato);
            k.Ball(new Vector3(0.07f, 0.48f, 0.04f), Half(new Vector3(0.06f, 0.05f, 0.06f)), P.tomato);
            return k.Bake("WrapBody", parent);
        }

        // the built-in sphere and cylinder meshes have radius 1 here: sizes below are written as diameters
        static Vector3 Half(Vector3 v) => v * 0.5f;
        static Vector3 HalfXZ(Vector3 v) => new Vector3(v.x * 0.5f, v.y, v.z * 0.5f);

        // ------------------------------------------------------------------ mesh builders
        static Vector2[] Grow(Vector2[] prof, float t)
        {
            var o = new Vector2[prof.Length];
            for (int i = 0; i < prof.Length; i++)
                o[i] = new Vector2(prof[i].x > 0 ? prof[i].x + t : 0, prof[i].y + (i == 0 ? t : i == prof.Length - 1 ? -t : 0));
            return o;
        }

        /// <summary>Surface of revolution around Y from a (radius, height) profile, outward facing.
        /// smooth=false keeps each profile segment flat (crisp bevels).</summary>
        public static Mesh Lathe(Vector2[] prof, int seg, bool smooth)
        {
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            int m = prof.Length;
            var segN = new Vector2[m - 1];
            float total = 0;
            var lens = new float[m];
            for (int j = 0; j < m - 1; j++)
            {
                var d = prof[j + 1] - prof[j];
                segN[j] = new Vector2(-d.y, d.x).normalized;
                total += d.magnitude;
                lens[j + 1] = total;
            }
            if (smooth)
            {
                var pn = new Vector2[m];
                for (int j = 0; j < m; j++)
                    pn[j] = (j == 0 ? segN[0] : j == m - 1 ? segN[m - 2] : (segN[j - 1] + segN[j])).normalized;
                for (int i = 0; i <= seg; i++)
                {
                    float u = i / (float)seg, a = u * Mathf.PI * 2;
                    var c = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                    for (int j = 0; j < m; j++)
                    {
                        v.Add(c * prof[j].x + Vector3.up * prof[j].y);
                        n.Add((c * pn[j].x + Vector3.up * pn[j].y).normalized);
                        uv.Add(new Vector2(u, 1 - lens[j] / total));
                    }
                }
                for (int i = 0; i < seg; i++)
                    for (int j = 0; j < m - 1; j++)
                        Quad(v, n, tri, i * m + j, i * m + j + 1, (i + 1) * m + j, (i + 1) * m + j + 1);
            }
            else
            {
                for (int j = 0; j < m - 1; j++)
                {
                    int start = v.Count;
                    for (int i = 0; i <= seg; i++)
                    {
                        float u = i / (float)seg, a = u * Mathf.PI * 2;
                        var c = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                        var nn = (c * segN[j].x + Vector3.up * segN[j].y).normalized;
                        v.Add(c * prof[j].x + Vector3.up * prof[j].y); n.Add(nn); uv.Add(new Vector2(u, 1 - lens[j] / total));
                        v.Add(c * prof[j + 1].x + Vector3.up * prof[j + 1].y); n.Add(nn); uv.Add(new Vector2(u, 1 - lens[j + 1] / total));
                    }
                    for (int i = 0; i < seg; i++)
                    {
                        int a0 = start + i * 2;
                        Quad(v, n, tri, a0, a0 + 1, a0 + 2, a0 + 3);
                    }
                }
            }
            var mesh = new Mesh { name = "Lathe" };
            mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetUVs(0, uv); mesh.SetTriangles(tri, 0); mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>Open tube from yBottom up to a slanted top edge (yTop + tilt * cos(angle from the back)).
        /// inverted = faces point inward (for the back-face outline material, which culls front faces).</summary>
        static Mesh Sleeve(float r, float yBottom, float yTop, float tilt, int seg, bool inverted = false)
        {
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            const int rows = 6;
            for (int i = 0; i <= seg; i++)
            {
                float u = i / (float)seg, a = u * Mathf.PI * 2;
                var c = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                float top = yTop + tilt * c.z + (inverted ? 0.012f : 0); // +z = back (higher), -z = front (lower)
                for (int j = 0; j <= rows; j++)
                {
                    float y = Mathf.Lerp(yBottom, top, j / (float)rows);
                    v.Add(c * r + Vector3.up * y); n.Add(c); uv.Add(new Vector2(u, (y - yBottom) / (top - yBottom)));
                }
            }
            for (int i = 0; i < seg; i++)
                for (int j = 0; j < rows; j++)
                    Quad(v, n, tri, i * (rows + 1) + j, i * (rows + 1) + j + 1, (i + 1) * (rows + 1) + j, (i + 1) * (rows + 1) + j + 1);
            var mesh = new Mesh { name = "Sleeve" };
            mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetUVs(0, uv); mesh.SetTriangles(tri, 0); mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>Thin band following the sleeve's slanted top edge.</summary>
        static Mesh EdgeBand(float r, float yTop, float tilt, float h, int seg)
        {
            var v = new List<Vector3>(); var n = new List<Vector3>(); var tri = new List<int>();
            for (int i = 0; i <= seg; i++)
            {
                float a = i / (float)seg * Mathf.PI * 2;
                var c = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                float top = yTop + tilt * c.z;
                v.Add(c * r + Vector3.up * (top - h)); n.Add(c);
                v.Add(c * r + Vector3.up * (top + 0.004f)); n.Add(c);
            }
            for (int i = 0; i < seg; i++) Quad(v, n, tri, i * 2, i * 2 + 1, i * 2 + 2, i * 2 + 3);
            var mesh = new Mesh { name = "EdgeBand" };
            mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetTriangles(tri, 0); mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>Adds quad a-b (one ring) / c-d (next ring) wound so its face points along the normals.</summary>
        static void Quad(List<Vector3> v, List<Vector3> n, List<int> tri, int a, int b, int c, int d)
        {
            var cross = Vector3.Cross(v[b] - v[a], v[c] - v[a]);
            if (cross.sqrMagnitude < 1e-12f) cross = Vector3.Cross(v[d] - v[b], v[c] - v[b]);
            var avg = n[a] + n[b] + n[c] + n[d];
            if (Vector3.Dot(cross, avg) > 0) tri.AddRange(new[] { a, b, c, c, b, d });
            else tri.AddRange(new[] { a, c, b, c, d, b });
        }

        // ------------------------------------------------------------------ textures
        /// <summary>Golden tortilla with the logo's diamond lattice scored into it.</summary>
        static Texture2D LatticeTexture(int s)
        {
            var t = new Texture2D(s, s, TextureFormat.RGBA32, true) { name = "Lattice", wrapMode = TextureWrapMode.Repeat, anisoLevel = 4 };
            var px = new Color32[s * s];
            var baseA = new Color(0.97f, 0.74f, 0.40f); var baseB = new Color(0.84f, 0.55f, 0.26f);
            var line = new Color(0.50f, 0.28f, 0.07f); var hi = new Color(1f, 0.88f, 0.55f);
            for (int y = 0; y < s; y++)
                for (int x = 0; x < s; x++)
                {
                    float u = x / (float)s, w = y / (float)s;
                    float n = Mathf.PerlinNoise(u * 6f, w * 6f) * 0.8f + Mathf.PerlinNoise(u * 20f, w * 20f) * 0.2f;
                    var c = Color.Lerp(baseB, baseA, n);
                    // two diagonal line families -> diamonds (one diamond per tile)
                    float d1 = Mathf.Abs(Mathf.Repeat(u + w, 1f) - 0.5f), d2 = Mathf.Abs(Mathf.Repeat(u - w, 1f) - 0.5f);
                    float g = Mathf.Min(d1, d2);
                    float lineA = 1 - Mathf.Clamp01((g - 0.03f) / 0.025f);
                    float lightA = 1 - Mathf.Clamp01(Mathf.Abs(g - 0.075f) / 0.03f);
                    c = Color.Lerp(c, hi, lightA * 0.35f);
                    c = Color.Lerp(c, line, lineA * 0.55f);
                    px[y * s + x] = c;
                }
            t.SetPixels32(px); t.Apply(true, false);
            return t;
        }

        /// <summary>Cream paper with a few gold-brown crease strokes, like the logo's sleeve.</summary>
        static Texture2D PaperTexture(int s)
        {
            var t = new Texture2D(s, s, TextureFormat.RGBA32, true) { name = "Paper", wrapMode = TextureWrapMode.Repeat, anisoLevel = 4 };
            var px = new Color[s * s];
            for (int y = 0; y < s; y++)
                for (int x = 0; x < s; x++)
                {
                    float n = Mathf.PerlinNoise(x * 0.05f, y * 0.05f);
                    px[y * s + x] = Color.Lerp(new Color(0.93f, 0.89f, 0.80f), new Color(0.99f, 0.97f, 0.92f), n);
                }
            var rnd = new System.Random(3);
            var ink = new Color(0.72f, 0.52f, 0.2f);
            for (int k = 0; k < 22; k++)
            {
                float x0 = (float)rnd.NextDouble() * s, y0 = (float)rnd.NextDouble() * s;
                float ang = (float)(rnd.NextDouble() * Mathf.PI), len = 10 + (float)rnd.NextDouble() * 28;
                for (float q = 0; q < len; q += 0.5f)
                {
                    int x = (int)(x0 + Mathf.Cos(ang) * q) & (s - 1), y = (int)(y0 + Mathf.Sin(ang) * q) & (s - 1);
                    px[y * s + x] = Color.Lerp(px[y * s + x], ink, 0.75f);
                    px[y * s + ((x + 1) & (s - 1))] = Color.Lerp(px[y * s + ((x + 1) & (s - 1))], ink, 0.35f);
                }
            }
            t.SetPixels(px); t.Apply(true, false);
            return t;
        }
    }
}
