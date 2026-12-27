// Streams the track around the runner: road chunks, obstacles, coins and shawarmas.
// TrackWindow (pure C#) decides WHAT is live; this class shows it with pooled objects.
// All objects are created in Awake (before any run). Nothing is Instantiate()d during a run.
//
// Prefab slots are optional: empty = procedural art (Art/StreetArt). Real prefabs must use the
// same convention: pivot at ground, lane centre, leading edge, extending to +z.
using DotBoard.Game.Art;
using DotBoard.Runner;
using DotBoard.Sim;
using UnityEngine;

namespace DotBoard.Game
{
    [DefaultExecutionOrder(50)] // after RunnerController, before the camera
    public sealed class TrackStreamer : MonoBehaviour, ITrackView
    {
        public RunnerController runner;

        [Header("Optional prefabs (empty = procedural art)")]
        public GameObject lowPrefab;
        public GameObject barPrefab, truckPrefab, coinPrefab, shawarmaPrefab;

        [Header("Pickup motion")]
        public float coinSpinDegPerSec = 200f;
        public float shawarmaSpinDegPerSec = 90f;
        public float shawarmaBob = 0.12f;

        [Tooltip("String lights across the street on every Nth chunk (Quality tier lowers this).")]
        public int lightsEvery = 3;

        public TrackWindow Window { get; private set; }
        public System.Action<Vector3, bool> PickedUp; // world position, isShawarma

        Pool lows, bars, trucks, coins, shawarmas;
        PickupFx fx;
        readonly Transform[] chunkSlots = new Transform[TrackBudget.Chunks];
        readonly long[] chunkAt = new long[TrackBudget.Chunks];

        // Ring buffers keyed by index % size. owner[] = which index holds the slot (-1 = empty).
        readonly GameObject[] rowObj = new GameObject[TrackBudget.Rows * 3];
        readonly int[] rowOwner = new int[TrackBudget.Rows];
        readonly GameObject[] coinObj = new GameObject[TrackBudget.Coins];
        readonly PickupParts[] coinParts = new PickupParts[TrackBudget.Coins];
        readonly PickupParts[] shawParts = new PickupParts[TrackBudget.Shawarmas];
        readonly int[] coinOwner = new int[TrackBudget.Coins];
        readonly GameObject[] shawObj = new GameObject[TrackBudget.Shawarmas];
        readonly int[] shawOwner = new int[TrackBudget.Shawarmas];
        bool ringWarned, built;

        void Awake()
        {
            if (runner == null) runner = FindAnyObjectByType<RunnerController>();
            Build();
        }

        void Build()
        {
            if (built) return;
            built = true;
            var cfg = new GameConfig();
            float chunkLen = (float)TrackBudget.ChunkLength;

            var chunkRoot = new GameObject("Chunks").transform;
            chunkRoot.SetParent(transform, false);
            for (int i = 0; i < TrackBudget.Chunks; i++)
            {
                bool lights = lightsEvery > 0 && i % lightsEvery == 0;
                chunkSlots[i] = StreetArt.Chunk(chunkRoot, chunkLen, i, lights).transform;
                chunkAt[i] = long.MinValue;
            }
            lows = new Pool("Low", TrackBudget.Low, transform, p => Make(lowPrefab, p) ?? StreetArt.Low(p));
            bars = new Pool("Bar", TrackBudget.Bar, transform, p => Make(barPrefab, p) ?? StreetArt.Bar(p));
            trucks = new Pool("Truck", TrackBudget.Truck, transform, p => Make(truckPrefab, p) ?? StreetArt.Truck(p, cfg));
            coins = new Pool("Coin", TrackBudget.Coins, transform, p => Make(coinPrefab, p) ?? StreetArt.Coin(p));
            shawarmas = new Pool("Shawarma", TrackBudget.Shawarmas, transform, p => Make(shawarmaPrefab, p) ?? StreetArt.Shawarma(p));
            fx = PickupFx.Create(transform);
            ResetRings();
        }

        static GameObject Make(GameObject prefab, Transform parent) => prefab != null ? Instantiate(prefab, parent) : null;

        void OnEnable()
        {
            if (runner == null) return;
            runner.RunStarted += OnRunStarted;
            runner.RunEvent += OnRunEvent;
        }

        void OnDisable()
        {
            if (runner == null) return;
            runner.RunStarted -= OnRunStarted;
            runner.RunEvent -= OnRunEvent;
        }

        void OnRunStarted(RunSession s)
        {
            if (!built) return;
            Window?.Clear();
            ResetRings();
            Window = new TrackWindow(s.Level, s.Config, this);
            Window.Advance(s.Motor.Z);
            PlaceChunks(s.Motor.Z);
        }

        void OnRunEvent(RunEvent e)
        {
            if (e.Kind == RunEventKind.Coin) { var p = CoinPos(e.Index); HideCoin(e.Index); if (p.HasValue) { fx.Play(p.Value, false); PickedUp?.Invoke(p.Value, false); } }
            else if (e.Kind == RunEventKind.Shawarma) { var p = ShawPos(e.Index); HideShawarma(e.Index); if (p.HasValue) { fx.Play(p.Value, true); PickedUp?.Invoke(p.Value, true); } }
        }

        Vector3? CoinPos(int i) { int s = i % TrackBudget.Coins; return coinOwner[s] == i ? coinObj[s].transform.position + Vector3.up : (Vector3?)null; }
        Vector3? ShawPos(int i) { int s = i % TrackBudget.Shawarmas; return shawOwner[s] == i ? shawObj[s].transform.position + Vector3.up * 1.25f : (Vector3?)null; }

        void ResetRings()
        {
            for (int i = 0; i < rowOwner.Length; i++) rowOwner[i] = -1;
            for (int i = 0; i < coinOwner.Length; i++) coinOwner[i] = -1;
            for (int i = 0; i < shawOwner.Length; i++) shawOwner[i] = -1;
        }

        void LateUpdate()
        {
            if (Window == null || runner == null || runner.Motor == null) return;
            Window.Advance(runner.Motor.Z);
            PlaceChunks(runner.Visual.Z);
            AnimatePickups();
        }

        /// <summary>Chunk k covers [k*L, (k+1)*L) and lives in slot k % 20, so placement is a pure function of z.</summary>
        void PlaceChunks(double z)
        {
            double L = TrackBudget.ChunkLength;
            // menu view looks back down the street: keep more of it behind the runner
            double behind = runner != null && runner.Mode == RunMode.Idle ? 85 : TrackWindow.Behind;
            long first = (long)System.Math.Floor((z - behind) / L);
            for (long k = first; k < first + TrackBudget.Chunks; k++)
            {
                int slot = (int)(((k % TrackBudget.Chunks) + TrackBudget.Chunks) % TrackBudget.Chunks);
                if (chunkAt[slot] == k) continue;
                chunkAt[slot] = k;
                chunkSlots[slot].position = new Vector3(0, 0, (float)(k * L));
            }
        }

        void AnimatePickups()
        {
            float dt = Time.deltaTime, t = Time.time;
            var coinSpin = Quaternion.Euler(0, coinSpinDegPerSec * dt, 0);
            for (int i = 0; i < coinObj.Length; i++)
            {
                var c = coinObj[i];
                if (c == null) continue;
                var parts = coinParts[i];
                if (parts == null) { c.transform.localRotation *= coinSpin; continue; }
                parts.spin.localRotation *= coinSpin;
                parts.spin.localPosition = new Vector3(0, parts.baseY + Mathf.Sin(t * 4f + i * 0.7f) * 0.06f, 0);
                Twinkle(parts, t + i * 0.37f);
            }
            for (int i = 0; i < shawObj.Length; i++)
            {
                var s = shawObj[i];
                if (s == null) continue;
                var parts = shawParts[i];
                if (parts == null)
                {
                    var p = s.transform.position;
                    s.transform.SetPositionAndRotation(new Vector3(p.x, Mathf.Sin(t * 3f + i) * shawarmaBob, p.z), Quaternion.Euler(0, t * shawarmaSpinDegPerSec, 0));
                    continue;
                }
                parts.spin.localPosition = new Vector3(0, parts.baseY + Mathf.Sin(t * 3f + i) * shawarmaBob, 0);
                parts.spin.localRotation = Quaternion.Euler(0, t * shawarmaSpinDegPerSec, 0);
                Twinkle(parts, t * 1.3f + i);
            }
        }

        static void Twinkle(PickupParts parts, float t)
        {
            if (parts.sparkles == null) return;
            for (int k = 0; k < parts.sparkles.Length; k++)
            {
                float w = Mathf.Sin(t * 5f + k * 2.1f);
                float s = w > 0 ? w * w : 0; // on/off twinkle
                parts.sparkles[k].localScale = Vector3.one * (0.05f + s * 0.55f);
            }
        }

        void RingFull(string what)
        {
            if (ringWarned) return;
            ringWarned = true;
            Debug.LogWarning($"[Dot Board] {what} ring full; skipping. Raise TrackBudget if this config needs more.");
        }

        static Vector3 At(int lane, double z) => new Vector3((float)RunnerMotor.LaneX[lane], 0, (float)z);

        // ---- ITrackView ----

        public void SpawnRow(int index, in Row row)
        {
            int slot = index % TrackBudget.Rows;
            if (rowOwner[slot] != -1) { RingFull("Row"); return; }
            rowOwner[slot] = index;
            for (int lane = 0; lane < 3; lane++)
            {
                Pool pool = row[lane] switch { Obstacle.Low => lows, Obstacle.Bar => bars, Obstacle.Truck => trucks, _ => null };
                var go = pool?.Get();
                rowObj[slot * 3 + lane] = go;
                if (go != null) go.transform.SetPositionAndRotation(At(lane, row.z), Quaternion.identity);
            }
        }

        public void DespawnRow(int index)
        {
            int slot = index % TrackBudget.Rows;
            if (rowOwner[slot] != index) return;
            rowOwner[slot] = -1;
            var row = Window.Level.Rows[index];
            for (int lane = 0; lane < 3; lane++)
            {
                var go = rowObj[slot * 3 + lane];
                rowObj[slot * 3 + lane] = null;
                if (go == null) continue;
                (row[lane] == Obstacle.Low ? lows : row[lane] == Obstacle.Bar ? bars : trucks).Release(go);
            }
        }

        public void SpawnCoin(in Item c)
        {
            int slot = c.i % TrackBudget.Coins;
            if (coinOwner[slot] != -1) { RingFull("Coin"); return; }
            var go = coins.Get();
            if (go == null) return;
            coinOwner[slot] = c.i; coinObj[slot] = go; coinParts[slot] = go.GetComponent<PickupParts>();
            go.transform.SetPositionAndRotation(At(c.lane, c.z), Quaternion.identity);
        }

        public void DespawnCoin(int i) => HideCoin(i);

        public void SpawnShawarma(in Item s)
        {
            int slot = s.i % TrackBudget.Shawarmas;
            if (shawOwner[slot] != -1) { RingFull("Shawarma"); return; }
            var go = shawarmas.Get();
            if (go == null) return;
            shawOwner[slot] = s.i; shawObj[slot] = go; shawParts[slot] = go.GetComponent<PickupParts>();
            go.transform.SetPositionAndRotation(At(s.lane, s.z), Quaternion.identity);
        }

        public void DespawnShawarma(int i) => HideShawarma(i);

        /// <summary>Hide a collected (or passed) coin. Safe to call twice.</summary>
        public void HideCoin(int i)
        {
            int slot = i % TrackBudget.Coins;
            if (coinOwner[slot] != i) return;
            coinOwner[slot] = -1;
            coins.Release(coinObj[slot]); coinObj[slot] = null;
        }

        public void HideShawarma(int i)
        {
            int slot = i % TrackBudget.Shawarmas;
            if (shawOwner[slot] != i) return;
            shawOwner[slot] = -1;
            shawarmas.Release(shawObj[slot]); shawObj[slot] = null;
        }

        public string Stats => Window == null ? "" :
            $"rows {Window.Level.Rows.Count} gen / {Window.LiveRows} live   " +
            $"low {lows.Active}/{lows.Capacity} bar {bars.Active}/{bars.Capacity} truck {trucks.Active}/{trucks.Capacity}   " +
            $"coin {coins.Active}/{coins.Capacity} shawarma {shawarmas.Active}/{shawarmas.Capacity}";
    }
}
