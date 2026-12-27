// All materials the procedural art uses. The asset (Resources/ArtPalette.asset) is created by
// Dot Board > Build Game Scene, so the materials are real project assets: Android builds then
// keep the shader variants they need. If the asset is missing (fresh checkout before the
// builder ran), materials are created at runtime so Play mode still works in the editor.
using UnityEngine;

namespace DotBoard.Game.Art
{
    [CreateAssetMenu(menuName = "Dot Board/Art Palette")]
    public sealed class ArtPalette : ScriptableObject
    {
        public Material road, laneGold, kerbWhite, sidewalk, wood, wall, building, buildingB, buildingC, buildingD, windowGlow, bulbGlow,
            signGlow, orange, white, slate, glass, tire, headlight, skin, navy, capOrange, bagGold,
            coin, shawarma, paper, blobShadow, steam;

        // Brand colours (CLAUDE.md): slate #1C2530, orange #F26A21, gold #C9A15A
        public static readonly Color Slate = new Color32(0x1C, 0x25, 0x30, 0xFF);
        public static readonly Color Orange = new Color32(0xF2, 0x6A, 0x21, 0xFF);
        public static readonly Color Gold = new Color32(0xC9, 0xA1, 0x5A, 0xFF);

        static ArtPalette cached;

        public static ArtPalette Get()
        {
            if (cached != null) return cached;
            cached = Resources.Load<ArtPalette>("ArtPalette");
            if (cached == null) { cached = CreateInstance<ArtPalette>(); cached.FillMissing(); }
            return cached;
        }

        /// <summary>Create any material that is not set, and (re)apply the colours to all of them.
        /// Used by the scene builder (then saved) and at runtime as a fallback.</summary>
        public void FillMissing()
        {
            // Night food street in the shop's colours: slate buildings, warm lit windows and bulbs,
            // gold lane lines, orange and white stalls. Bloom picks up the emissive parts.
            Set(ref road, "Road", new Color(0.16f, 0.19f, 0.23f), 0.25f);
            Set(ref laneGold, "LaneGold", Gold, 0.3f, Gold * 0.55f);
            Set(ref kerbWhite, "KerbWhite", new Color(0.80f, 0.80f, 0.78f));
            Set(ref sidewalk, "Sidewalk", new Color(0.24f, 0.27f, 0.31f));
            Set(ref wood, "Wood", new Color(0.42f, 0.27f, 0.16f));
            Set(ref wall, "Wall", new Color(0.32f, 0.27f, 0.24f));
            Set(ref building, "Building", new Color(0.13f, 0.17f, 0.23f));
            Set(ref buildingB, "BuildingB", new Color(0.17f, 0.21f, 0.27f));
            Set(ref buildingC, "BuildingC", new Color(0.11f, 0.14f, 0.19f));
            Set(ref buildingD, "BuildingD", new Color(0.21f, 0.19f, 0.20f));
            Set(ref windowGlow, "WindowGlow", new Color(1f, 0.78f, 0.45f), 0.2f, new Color(1f, 0.70f, 0.36f) * 1.5f);
            Set(ref bulbGlow, "BulbGlow", new Color(1f, 0.86f, 0.55f), 0.2f, new Color(1f, 0.80f, 0.45f) * 2.4f);
            Set(ref signGlow, "SignGlow", Orange, 0.3f, Orange * 1.6f);
            Set(ref orange, "Orange", Orange, 0.35f);
            Set(ref white, "White", new Color(0.92f, 0.92f, 0.89f), 0.3f);
            Set(ref slate, "Slate", Slate, 0.2f);
            Set(ref glass, "Glass", new Color(0.08f, 0.12f, 0.2f), 0.85f, new Color(0.05f, 0.08f, 0.14f));
            Set(ref tire, "Tire", new Color(0.05f, 0.05f, 0.06f));
            Set(ref headlight, "Headlight", Color.white, 0.5f, new Color(1f, 0.95f, 0.8f) * 2.5f);
            Set(ref skin, "Skin", new Color(0.55f, 0.36f, 0.24f));
            Set(ref navy, "Navy", new Color(0.13f, 0.20f, 0.42f));
            Set(ref capOrange, "CapOrange", Orange, 0.3f, Orange * 0.18f);
            Set(ref bagGold, "BagGold", Gold, 0.45f, Gold * 0.25f);
            Set(ref coin, "Coin", new Color(1f, 0.8f, 0.3f), 0.8f, new Color(1f, 0.7f, 0.2f) * 0.9f);
            Set(ref shawarma, "Shawarma", Gold, 0.5f, Orange * 1.8f);
            Set(ref paper, "Paper", new Color(0.97f, 0.95f, 0.9f), 0.2f, new Color(0.3f, 0.28f, 0.25f));
            if (!blobShadow) blobShadow = Sprite("BlobShadow", SoftDot(64, 0.55f), new Color(0, 0, 0, 0.55f));
            if (!steam) steam = Sprite("Steam", SoftDot(32, 1f), new Color(1, 1, 1, 0.35f));
        }

        /// <summary>The building colours, picked per chunk.</summary>
        public Material BuildingFor(int variant)
        {
            switch (((variant % 4) + 4) % 4)
            {
                case 1: return buildingB ? buildingB : building;
                case 2: return buildingC ? buildingC : building;
                case 3: return buildingD ? buildingD : building;
                default: return building;
            }
        }

        static void Set(ref Material m, string name, Color c, float smooth = 0.2f, Color? emission = null)
        {
            if (!m) { m = Lit(name, c, smooth, emission); return; }
            m.color = c;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
            if (emission.HasValue) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", emission.Value); }
            else { m.DisableKeyword("_EMISSION"); m.SetColor("_EmissionColor", Color.black); }
        }

        public static Material Lit(string name, Color c, float smooth = 0.2f, Color? emission = null)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            var m = new Material(shader) { name = name, color = c };
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
            if (emission.HasValue)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", emission.Value);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            }
            m.enableInstancing = true;
            return m;
        }

        public static Material Sprite(string name, Texture2D tex, Color tint)
        {
            var m = new Material(Shader.Find("Sprites/Default")) { name = name, mainTexture = tex, color = tint };
            return m;
        }

        /// <summary>Soft round dot (white, alpha falls off to the edge). hardness 0..1.</summary>
        public static Texture2D SoftDot(int size, float hardness)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "SoftDot", wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f) / size * 2 - 1, dy = (y + 0.5f) / size * 2 - 1;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01((1 - d) / Mathf.Max(0.05f, 1 - hardness * 0.9f));
                    a = a * a * (3 - 2 * a);
                    px[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255));
                }
            t.SetPixels32(px);
            t.Apply(false, false);
            return t;
        }
    }
}
