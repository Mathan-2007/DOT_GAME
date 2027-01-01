// Streams the track around the runner: road chunks, obstacles, trams, coins, shawarmas,
// power-ups and the jetpack's sky coin trail. Coins over a tram ramp or roof float at that
// height; coins the magnet pulls in fly to the runner before they vanish.
// Moving vehicles (config v4) are placed every frame where the rules say they are (RunSession.WorldNear
// at the interpolated run time): trams drive at you with their headlights on (drawn from OncomingView
// ahead, with a horn when one is coming down your lane), trucks drive away showing their tail.
// TrackWindow (pure C#) decides WHAT is live; this class shows it with pooled objects.
// All objects are created in Awake (before any run). Nothing is Instantiate()d during a run.
//
// Prefab slots are optional: empty = procedural art (Art/StreetArt). Real prefabs must use the
// same convention: pivot at ground, lane centre, leading edge, extending to +z.
using DotBoard.Game.Art;
using DotBoard.Runner;
using DotBoard.Sim;
using DotBoard.Game.Feel;
using Motion = DotBoard.Sim.Motion;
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

        Pool lows, bars, trucks, trains, trams, coins, shawarmas, airCoins;
        readonly Pool[] powerPools = new Pool[4];
        PickupFx fx;
        readonly Transform[] chunkSlots = new Transform[TrackBudget.Chunks];
        readonly long[] chunkAt = new long[TrackBudget.Chunks];

        // Ring buffers keyed by index % size. owner[] = which index holds the slot (-1 = empty).
        readonly GameObject[] rowObj = new GameObject[TrackBudget.Rows * 3];
        readonly int[] rowOwner = new int[TrackBudget.Rows];
        readonly bool[] rowMoving = new bool[TrackBudget.Rows];
        readonly double[] rowTm = new double[TrackBudget.Rows];     // run time the runner meets the row
        readonly bool[] hornDone = new bool[TrackBudget.Rows * 3];
        readonly double[] coinU = new double[TrackBudget.Coins];    // moving roof coins: speed, meeting z and time
        readonly double[] coinZ = new double[TrackBudget.Coins];
        readonly double[] coinTm = new double[TrackBudget.Coins];
        readonly GameObject[] coinObj = new GameObject[TrackBudget.Coins];
        readonly PickupParts[] coinParts = new PickupParts[TrackBudget.Coins];
        readonly PickupParts[] shawParts = new PickupParts[TrackBudget.Shawarmas];
        readonly int[] coinOwner = new int[TrackBudget.Coins];
        readonly GameObject[] shawObj = new GameObject[TrackBudget.Shawarmas];
        readonly int[] shawOwner = new int[TrackBudget.Shawarmas];
        readonly GameObject[] powObj = new GameObject[TrackBudget.Powers];
        readonly PickupParts[] powParts = new PickupParts[TrackBudget.Powers];
        readonly int[] powOwner = new int[TrackBudget.Powers];
        readonly PowerKind[] powKind = new PowerKind[TrackBudget.Powers];
        readonly GameObject[] airObj = new GameObject[TrackBudget.AirCoins];
        readonly PickupParts[] airParts = new PickupParts[TrackBudget.AirCoins];
        readonly int[] airOwner = new int[TrackBudget.AirCoins];

        // coins on their way to the runner (magnet)
        const int MaxFlyers = 24;
        const float FlyTime = 0.2f;
        readonly GameObject[] flyGo = new GameObject[MaxFlyers];
        readonly Pool[] flyPool = new Pool[MaxFlyers];
        readonly Vector3[] flyFrom = new Vector3[MaxFlyers];
        readonly float[] flyT = new float[MaxFlyers];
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
            var cfg = GameConfig.Default();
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
            trains = new Pool("Train", TrackBudget.Train, transform, p => StreetArt.Train(p, cfg));
            trams = new Pool("TramMoving", TrackBudget.Tram, transform, p => StreetArt.Train(p, cfg, false));
            airCoins = new Pool("SkyCoin", TrackBudget.AirCoins, transform, p => Make(coinPrefab, p) ?? StreetArt.Coin(p));
            for (int k = 0; k < 4; k++)
            {
                var kind = (PowerKind)k;
                powerPools[k] = new Pool("Power" + kind, TrackBudget.Powers, transform, p => StreetArt.Power(p, kind));
            }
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
            ClearFlyers();
            Window = new TrackWindow(s.Level, s.Config, this);
            Window.Advance(s.Motor.Z);
            PlaceChunks(s.Motor.Z);
        }

        void OnRunEvent(RunEvent e)
        {
            switch (e.Kind)
            {
                case RunEventKind.Coin:
                    if (e.Pulled && FlyCoin(e.Index)) break; // the magnet brings it in
                    { var p = CoinPos(e.Index); HideCoin(e.Index); if (p.HasValue) { fx.Play(p.Value, false); PickedUp?.Invoke(p.Value, false); } }
                    break;
                case RunEventKind.AirCoin:
                    { var p = AirPos(e.Index); HideAirCoin(e.Index); if (p.HasValue) { fx.Play(p.Value, false); PickedUp?.Invoke(p.Value, false); } }
                    break;
                case RunEventKind.Shawarma:
                    {
                        var p = ShawPos(e.Index); HideShawarma(e.Index);
                        if (p.HasValue)
                        {
                            bool sky = e.Index < Window.Level.Shawarmas.Count && Window.Level.Shawarmas[e.Index].sky;
                            var at = sky ? p.Value + Vector3.forward * 2.5f : p.Value; // up in the air: burst a little ahead of the camera
                            fx.Play(at, true, sky ? 0.45f : 1f);
                            PickedUp?.Invoke(at, true);
                        }
                    }
                    break;
                case RunEventKind.PowerUp:
                    { var p = PowPos(e.Index); HidePower(e.Index); fx.PlayPower(p ?? RunnerChest(), StreetArt.PowerColor(e.Power)); }
                    break;
                case RunEventKind.ShieldSave:
                    fx.PlayShieldBreak(RunnerChest());
                    break;
            }
        }

        Vector3 RunnerChest() => runner != null ? runner.transform.position + Vector3.up * 1.1f : Vector3.zero;
        Vector3? AirPos(int i) { int s = i % TrackBudget.AirCoins; return airOwner[s] == i ? airObj[s].transform.position + Vector3.up : (Vector3?)null; }
        Vector3? PowPos(int i) { int s = i % TrackBudget.Powers; return powOwner[s] == i ? powObj[s].transform.position + Vector3.up * 1.2f : (Vector3?)null; }

        /// <summary>Hand a pulled-in coin to the flyers: it leaves the ring and flies to the runner.</summary>
        bool FlyCoin(int i)
        {
            int slot = i % TrackBudget.Coins;
            if (coinOwner[slot] != i) return false;
            for (int f = 0; f < MaxFlyers; f++)
            {
                if (flyGo[f] != null) continue;
                flyGo[f] = coinObj[slot]; flyPool[f] = coins; flyFrom[f] = coinObj[slot].transform.position; flyT[f] = 0;
                coinOwner[slot] = -1; coinObj[slot] = null;
                return true;
            }
            return false; // all flyers busy: just vanish as usual
        }

        void AnimateFlyers()
        {
            float dt = Time.deltaTime;
            Vector3 to = runner != null ? runner.transform.position + Vector3.up * 0.2f : Vector3.zero;
            for (int f = 0; f < MaxFlyers; f++)
            {
                var go = flyGo[f];
                if (go == null) continue;
                flyT[f] += dt / FlyTime;
                float k = Mathf.Clamp01(flyT[f]);
                float e = k * k;
                var p = Vector3.Lerp(flyFrom[f], to, e) + Vector3.up * Mathf.Sin(k * Mathf.PI) * 0.8f;
                go.transform.position = p;
                go.transform.localScale = Vector3.one * Mathf.Lerp(1f, 0.55f, e);
                if (k >= 1)
                {
                    fx.Play(to + Vector3.up, false);
                    PickedUp?.Invoke(to + Vector3.up, false);
                    go.transform.localScale = Vector3.one;
                    flyPool[f].Release(go);
                    flyGo[f] = null;
                }
            }
        }

        void ClearFlyers()
        {
            for (int f = 0; f < MaxFlyers; f++)
            {
                if (flyGo[f] == null) continue;
                flyGo[f].transform.localScale = Vector3.one;
                flyPool[f].Release(flyGo[f]);
                flyGo[f] = null;
            }
        }

        Vector3? CoinPos(int i) { int s = i % TrackBudget.Coins; return coinOwner[s] == i ? coinObj[s].transform.position + Vector3.up : (Vector3?)null; }
        Vector3? ShawPos(int i) { int s = i % TrackBudget.Shawarmas; return shawOwner[s] == i ? shawObj[s].transform.position + Vector3.up * 1.25f : (Vector3?)null; }

        void ResetRings()
        {
            for (int i = 0; i < rowOwner.Length; i++) rowOwner[i] = -1;
            for (int i = 0; i < coinOwner.Length; i++) coinOwner[i] = -1;
            for (int i = 0; i < shawOwner.Length; i++) shawOwner[i] = -1;
            for (int i = 0; i < powOwner.Length; i++) powOwner[i] = -1;
            for (int i = 0; i < airOwner.Length; i++) airOwner[i] = -1;
        }

        void LateUpdate()
        {
            if (Window == null || runner == null || runner.Motor == null) return;
            Window.Advance(runner.Motor.Z);
            PlaceChunks(runner.Visual.Z);
            MoveVehicles();
            AnimatePickups();
            AnimateFlyers();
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
            AnimatePowersAndSky(t, dt);
        }

        void AnimatePowersAndSky(float t, float dt)
        {
            for (int i = 0; i < powObj.Length; i++)
            {
                var parts = powParts[i];
                if (powObj[i] == null || parts == null) continue;
                parts.spin.localPosition = new Vector3(0, parts.baseY + Mathf.Sin(t * 3.2f + i) * 0.15f, 0);
                parts.spin.localRotation = Quaternion.Euler(0, t * 120f, Mathf.Sin(t * 2f + i) * 10f);
                float pulse = 1f + Mathf.Sin(t * 6f + i) * 0.06f;
                parts.spin.localScale = Vector3.one * pulse;
                Twinkle(parts, t * 1.5f + i);
            }
            var coinSpin = Quaternion.Euler(0, coinSpinDegPerSec * 1.3f * dt, 0);
            for (int i = 0; i < airObj.Length; i++)
            {
                var parts = airParts[i];
                if (airObj[i] == null || parts == null) continue;
                parts.spin.localRotation *= coinSpin;
                parts.spin.localPosition = new Vector3(0, parts.baseY + Mathf.Sin(t * 4f + i * 0.5f) * 0.1f, 0);
                Twinkle(parts, t + i * 0.29f);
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

        static Vector3 At(int lane, double z, double y = 0) => new Vector3((float)RunnerMotor.LaneX[lane], (float)y, (float)z);

        /// <summary>Height of a parked tram's ramp / roof or truck roof under (lane, z): coins there float on top.</summary>
        double SurfaceAt(int lane, double z) => runner != null && runner.Session != null ? runner.Session.StaticFloorAt(z, lane) : 0;

        GameConfig Cfg => runner != null && runner.Session != null ? runner.Session.Config : GameConfig.Default();

        /// <summary>Moving vehicles and the coins on their roofs: where they are at the interpolated run time.</summary>
        void MoveVehicles()
        {
            var session = runner.Session;
            if (session == null) return;
            double t = runner.Visual.Time, rz = runner.Visual.Z, sp = runner.Motor.Speed;
            int myLane = runner.Motor.LaneAtX;
            float wobble = Time.time * 11f;
            var rows = Window.Level.Rows;
            for (int slot = 0; slot < TrackBudget.Rows; slot++)
            {
                if (rowOwner[slot] < 0 || !rowMoving[slot]) continue;
                var row = rows[rowOwner[slot]];
                for (int lane = 0; lane < 3; lane++)
                {
                    double u = row.Speed(lane);
                    var go = rowObj[slot * 3 + lane];
                    if (u == 0 || go == null) continue;
                    double near = Motion.WorldZ(row.z, u, rowTm[slot], t);
                    float bob = Mathf.Sin(wobble + lane * 1.7f + slot) * 0.018f; // a little suspension bounce
                    if (row[lane] == Obstacle.Truck)
                    {
                        // driving away: turned round (tail lights toward the runner), pivot at its far end
                        double len = Cfg.VehicleLen(Obstacle.Truck);
                        go.transform.SetPositionAndRotation(At(lane, near + len, bob), Quaternion.Euler(0, 180, 0));
                        continue;
                    }
                    bool visible = near - rz <= Motion.OncomingView;
                    if (go.activeSelf != visible) go.SetActive(visible);
                    go.transform.SetPositionAndRotation(At(lane, near, bob), Quaternion.identity);
                    // horn when it comes down the runner's lane with ~1.6 s to go
                    int h = slot * 3 + lane;
                    if (!hornDone[h] && visible && lane == myLane && near > rz && (near - rz) / (sp + u) < 1.6 && runner.Mode == RunMode.Player)
                    {
                        hornDone[h] = true;
                        AudioManager.Instance?.Play(Sfx.Horn, Random.Range(0.97f, 1.03f), 0.9f);
                    }
                }
            }
            for (int slot = 0; slot < TrackBudget.Coins; slot++)
            {
                if (coinOwner[slot] < 0 || coinU[slot] == 0 || coinObj[slot] == null) continue;
                var p = coinObj[slot].transform.position;
                coinObj[slot].transform.position = new Vector3(p.x, p.y, (float)Motion.WorldZ(coinZ[slot], coinU[slot], coinTm[slot], t));
            }
        }

        // ---- ITrackView ----

        public void SpawnRow(int index, in Row row)
        {
            int slot = index % TrackBudget.Rows;
            if (rowOwner[slot] != -1) { RingFull("Row"); return; }
            rowOwner[slot] = index;
            rowMoving[slot] = row.Moving;
            rowTm[slot] = row.Moving ? Curves.TimeAtDist(row.z, Cfg) : 0;
            for (int lane = 0; lane < 3; lane++)
            {
                hornDone[slot * 3 + lane] = false;
                Pool pool = PoolFor(row[lane], row.Speed(lane));
                var go = pool?.Get();
                rowObj[slot * 3 + lane] = go;
                if (go != null) go.transform.SetPositionAndRotation(At(lane, row.z), Quaternion.identity);
            }
            if (row.Moving) MoveVehicles(); // in place before it is ever drawn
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
                if (!go.activeSelf) go.SetActive(true); // an oncoming tram hidden beyond view: the pool expects it active
                go.transform.rotation = Quaternion.identity;
                PoolFor(row[lane], row.Speed(lane))?.Release(go);
            }
        }

        Pool PoolFor(Obstacle o, double u) => o switch { Obstacle.Low => lows, Obstacle.Bar => bars, Obstacle.Truck => trucks, Obstacle.Train => u != 0 ? trams : trains, _ => null };

        public void SpawnCoin(in Item c)
        {
            int slot = c.i % TrackBudget.Coins;
            if (coinOwner[slot] != -1) { RingFull("Coin"); return; }
            var go = coins.Get();
            if (go == null) return;
            coinOwner[slot] = c.i; coinObj[slot] = go; coinParts[slot] = go.GetComponent<PickupParts>();
            coinU[slot] = c.u; coinZ[slot] = c.z; coinTm[slot] = c.u != 0 ? Curves.TimeAtDist(c.z, Cfg) : 0;
            double y = c.u != 0 ? RunSession.RoofHeight : SurfaceAt(c.lane, c.z); // on a moving tram's roof: rides along with it
            go.transform.SetPositionAndRotation(At(c.lane, c.z, y), Quaternion.identity);
        }

        public void DespawnCoin(int i) => HideCoin(i);

        public void SpawnShawarma(in Item s)
        {
            int slot = s.i % TrackBudget.Shawarmas;
            if (shawOwner[slot] != -1) { RingFull("Shawarma"); return; }
            var go = shawarmas.Get();
            if (go == null) return;
            shawOwner[slot] = s.i; shawObj[slot] = go; shawParts[slot] = go.GetComponent<PickupParts>();
            // the one at the end of a jetpack flight floats up at flying height, at the end of the sky trail
            go.transform.SetPositionAndRotation(At(s.lane, s.z, s.sky ? RunnerMotor.FlyHeight - 0.6 : 0), Quaternion.identity);
        }

        public void DespawnShawarma(int i) => HideShawarma(i);

        public void SpawnPower(in PowerItem p)
        {
            int slot = p.i % TrackBudget.Powers;
            if (powOwner[slot] != -1) { RingFull("Power"); return; }
            var go = powerPools[(int)p.kind].Get();
            if (go == null) return;
            powOwner[slot] = p.i; powObj[slot] = go; powKind[slot] = p.kind; powParts[slot] = go.GetComponent<PickupParts>();
            go.transform.SetPositionAndRotation(At(p.lane, p.z), Quaternion.identity);
        }

        public void DespawnPower(int i) => HidePower(i);

        public void HidePower(int i)
        {
            int slot = i % TrackBudget.Powers;
            if (powOwner[slot] != i) return;
            powOwner[slot] = -1;
            powerPools[(int)powKind[slot]].Release(powObj[slot]); powObj[slot] = null;
        }

        /// <summary>Sky coins float at jetpack height (chest-high for a flying runner).</summary>
        public void SpawnAirCoin(in Item c)
        {
            int slot = c.i % TrackBudget.AirCoins;
            if (airOwner[slot] != -1) { RingFull("SkyCoin"); return; }
            var go = airCoins.Get();
            if (go == null) return;
            airOwner[slot] = c.i; airObj[slot] = go; airParts[slot] = go.GetComponent<PickupParts>();
            go.transform.SetPositionAndRotation(At(c.lane, c.z, RunnerMotor.FlyHeight), Quaternion.identity);
        }

        public void DespawnAirCoin(int i) => HideAirCoin(i);

        public void HideAirCoin(int i)
        {
            int slot = i % TrackBudget.AirCoins;
            if (airOwner[slot] != i) return;
            airOwner[slot] = -1;
            airCoins.Release(airObj[slot]); airObj[slot] = null;
        }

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
            $"low {lows.Active}/{lows.Capacity} bar {bars.Active}/{bars.Capacity} truck {trucks.Active}/{trucks.Capacity} tram {trains.Active}/{trains.Capacity} moving {trams.Active}/{trams.Capacity}   " +
            $"coin {coins.Active}/{coins.Capacity} sky {airCoins.Active}/{airCoins.Capacity} shawarma {shawarmas.Active}/{shawarmas.Capacity}";
    }
}
