// Placeholder ground for testing the runner core: a few tiles with gold lane dashes that
// leapfrog ahead of the runner. All objects are built once in Start, none during the run.
// Step 3 replaces this with real track streaming (pooled chunks, obstacles, pickups).
using DotBoard.Runner;
using UnityEngine;

namespace DotBoard.Game
{
    public sealed class SandboxTrack : MonoBehaviour
    {
        public Transform runner;
        public int tiles = 16;
        public float tileLength = 10f;
        public float behind = 20f;

        Transform[] pool;

        void Start()
        {
            var road = MakeMaterial(new Color(0.11f, 0.15f, 0.19f)); // slate #1C2530
            var gold = MakeMaterial(new Color(0.79f, 0.63f, 0.35f)); // gold #C9A15A
            pool = new Transform[tiles];
            for (int i = 0; i < tiles; i++)
            {
                var tile = new GameObject("Tile " + i).transform;
                tile.SetParent(transform, false);
                Box(tile, "Road", new Vector3(0, -0.05f, tileLength / 2), new Vector3(7.2f, 0.1f, tileLength), road);
                // dashes on the two lane borders (between -2.2|0 and 0|2.2)
                foreach (float x in new[] { -1.1f, 1.1f })
                    Box(tile, "Dash", new Vector3(x, 0.005f, tileLength * 0.25f), new Vector3(0.08f, 0.01f, tileLength * 0.5f), gold);
                // kerbs, for a sense of speed at the edges
                foreach (float x in new[] { -3.7f, 3.7f })
                    Box(tile, "Kerb", new Vector3(x, 0.1f, tileLength / 2), new Vector3(0.3f, 0.3f, tileLength * 0.9f), i % 2 == 0 ? gold : road);
                tile.localPosition = new Vector3(0, 0, i * tileLength - behind);
                pool[i] = tile;
            }
        }

        void LateUpdate()
        {
            if (runner == null) return;
            float back = runner.position.z - behind, span = tiles * tileLength;
            foreach (var t in pool)
                if (t.position.z + tileLength < back) t.position += new Vector3(0, 0, span);
        }

        static void Box(Transform parent, string name, Vector3 pos, Vector3 size, Material m)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = size;
            go.GetComponent<Renderer>().sharedMaterial = m;
        }

        public static Material MakeMaterial(Color c)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var m = new Material(shader) { color = c };
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            return m;
        }

        void OnDrawGizmos()
        {
            Gizmos.color = Color.yellow;
            foreach (var x in RunnerMotor.LaneX)
                Gizmos.DrawLine(new Vector3((float)x, 0.02f, transform.position.z - 5), new Vector3((float)x, 0.02f, transform.position.z + 60));
        }
    }
}
