// C# port of packages/sim/src/index.ts.
// MUST produce the same track as the server for the same seed + config.
// Verified by Assets/Tests/EditMode/SimGoldenTests.cs against packages/sim/vectors/golden.json.
// If you change one side, change the other and regenerate the vectors (npm run vectors).
using System;
using System.Collections.Generic;

namespace DotBoard.Sim
{
    public enum Obstacle : byte { None = 0, Low = 1, Bar = 2, Truck = 3, Train = 4 }

    /// <summary>Power-ups (config v3+). Same order as POWER_KINDS in the TypeScript.</summary>
    public enum PowerKind : byte { Jetpack = 0, Shoes = 1, Magnet = 2, Shield = 3 }

    [Serializable] public class SpeedCfg { public double @base = 13, gain = 0, tau = 80, drift = 0.1; }
    [Serializable] public class DensityCfg { public double tau = 70, twoLaneBase = 0.1, twoLaneGain = 0.5, tripleGain = 0.35, rowGapBase = 1.25, rowGapGain = 0.5, truckExtra = 6, truckLen = 9; }
    [Serializable] public class ShawarmaCfg { public double firstAt = 0, gapBase = 3.6, gapPerShawarma = 0.1, leadFraction = 0.45; public int max = 1000; }
    [Serializable] public class ValidationCfg { public double timeTolMs = 350, durationSlackMs = 2000, maxRunMs = 60 * 60 * 1000; }
    [Serializable] public class CoinsCfg { public double chance = 0.55, spacing = 2.4; public int perRow = 5, dailyCap = 400; }
    /// <summary>Ramped street trams you can ride on (v3+).</summary>
    [Serializable] public class TrainsCfg { public double chance = 0.45, rampLen = 5, len = 14, coinChance = 0.7; }
    /// <summary>Power-ups (v3+). Durations in seconds; w* = relative chance of each kind.</summary>
    [Serializable]
    public class PowerupsCfg
    {
        public double firstAt = 8, gapBase = 14, gapJitter = 6, lead = 0.45;
        public double jetpackS = 7, shoesS = 10, magnetS = 10, shieldS = 20;
        public double wJetpack = 1, wShoes = 1, wMagnet = 1.2, wShield = 1;
        public double trailSpacing = 3.2;
    }

    /// <summary>Moving vehicles, safe jetpack landings and weaving coin rows (v4+). Speeds in m/s along the road:
    /// trams drive TOWARD the runner, trucks drive AWAY (slower than the runner). See MotionConfig in the TypeScript.</summary>
    [Serializable]
    public class MotionCfg
    {
        public double tramMove = 0.3, tramSpeed = 5, tramJitter = 4;
        public double truckMove = 0.35, truckSpeed = 3, truckJitter = 3;
        public double landClear = 2.4, jetShawarma = 1;
        public double weave = 0.14, weaveGap = 0.34;
    }

    /// <summary>Same shape as the server's GameConfig JSON (from POST /runs/start).
    /// <c>new GameConfig()</c> = config v2 (no trams, no power-ups): trains / powerups stay null when the
    /// server's JSON has no such section, so the track matches the server exactly.
    /// <see cref="Default"/> = the built-in v3 (DEFAULT_CONFIG in the TypeScript).</summary>
    [Serializable]
    public class GameConfig
    {
        public int version = 2;
        public int lanes = 3;
        public double startZ = 40;
        public SpeedCfg speed = new SpeedCfg();
        public DensityCfg density = new DensityCfg();
        public ShawarmaCfg shawarma = new ShawarmaCfg();
        public CoinsCfg coins = new CoinsCfg();
        public ValidationCfg validation = new ValidationCfg();
        public TrainsCfg trains;      // null = no trams
        public PowerupsCfg powerups;  // null = no power-ups
        public MotionCfg motion;      // null = every vehicle parked, no landing strips, no weaves (v3 tracks)

        public static GameConfig Default() => new GameConfig { version = 4, trains = new TrainsCfg(), powerups = new PowerupsCfg(), motion = new MotionCfg() };
        /// <summary>Config v3: trams + power-ups, nothing moves (app 1.0.15 runs).</summary>
        public static GameConfig V3() => new GameConfig { version = 3, trains = new TrainsCfg(), powerups = new PowerupsCfg() };

        /// <summary>Body length of a vehicle (a moving tram has no ramp).</summary>
        public double VehicleLen(Obstacle o) => o == Obstacle.Train && trains != null ? trains.len : density.truckLen;

        /// <summary>How far past its row's z an obstacle reaches (m).</summary>
        public double ObstacleLength(Obstacle o) =>
            o == Obstacle.Truck ? density.truckLen
            : o == Obstacle.Train ? (trains != null ? trains.rampLen + trains.len : density.truckLen)
            : 0.4;

        /// <summary>Longest obstacle (for despawn and collision look-behind).</summary>
        public double LongestObstacle
        {
            get
            {
                double b = trains != null ? Math.Max(density.truckLen, trains.rampLen + trains.len) : density.truckLen;
                return motion != null ? Math.Max(b, 2 * density.truckLen) : b; // a truck driving away is passed more slowly
            }
        }

        public double PowerSeconds(PowerKind k)
        {
            var p = powerups;
            if (p == null) return 0;
            return k == PowerKind.Jetpack ? p.jetpackS : k == PowerKind.Shoes ? p.shoesS : k == PowerKind.Magnet ? p.magnetS : p.shieldS;
        }
    }

    /// <summary>mulberry32 - bit-for-bit the same as the TypeScript version.</summary>
    public sealed class Rng
    {
        uint a;
        public Rng(int seed) { a = unchecked((uint)seed); }
        public double Next()
        {
            unchecked
            {
                a += 0x6D2B79F5u;
                uint t = (a ^ (a >> 15)) * (a | 1u);
                t = (t + ((t ^ (t >> 7)) * (t | 61u))) ^ t;
                return (t ^ (t >> 14)) / 4294967296.0;
            }
        }
    }

    public static class Curves
    {
        /// <summary>Smooth 0..1 difficulty. No levels.</summary>
        public static double Difficulty(double t, GameConfig c) => 1 - Math.Exp(-t / c.density.tau);

        /// <summary>Metres per second at t seconds into the run.</summary>
        public static double SpeedAt(double t, GameConfig c)
        {
            var s = c.speed;
            return s.@base + s.gain * (1 - Math.Exp(-t / s.tau)) + s.drift * t;
        }

        /// <summary>Metres travelled at t seconds (exact integral of SpeedAt). Drive the runner with THIS, not with per-frame speed sums.</summary>
        public static double DistAt(double t, GameConfig c)
        {
            var s = c.speed;
            return s.@base * t + s.gain * (t - s.tau * (1 - Math.Exp(-t / s.tau))) + s.drift * t * t / 2;
        }

        public static double TimeAtDist(double z, GameConfig c)
        {
            if (z <= 0) return 0;
            double t = z / c.speed.@base, lo = 0, hi = t;
            for (int i = 0; i < 40; i++)
            {
                double f = DistAt(t, c) - z;
                if (Math.Abs(f) < 1e-7) break;
                if (f > 0) hi = t; else lo = t;
                double nt = t - f / SpeedAt(t, c);
                t = (nt > lo && nt < hi) ? nt : (lo + hi) / 2;
            }
            return t;
        }
    }

    public static class Motion
    {
        /// <summary>How far the app first shows a row ahead of the runner (TrackWindow.Ahead + RowLead).</summary>
        public const double VehicleView = 180;
        /// <summary>How far ahead of the runner the app first shows an oncoming tram (beyond = not drawn).</summary>
        public const double OncomingView = 160;

        /// <summary>Seconds (at most) an oncoming tram is on screen before the runner meets it (TypeScript oncomingLead).</summary>
        public static double OncomingLead(double t, double sp, double u, GameConfig c)
        {
            double s0 = Curves.SpeedAt(Math.Max(0, t - OncomingView / (sp + u)), c);
            return OncomingView / (s0 + u);
        }

        /// <summary>When the runner's centre meets a point at road position zAtTm at time tm moving toward the runner at u m/s
        /// (negative = away). Fixed-step bisection, bit-for-bit the TypeScript meetTime.</summary>
        public static double MeetTime(double zAtTm, double u, double tm, GameConfig c)
        {
            double target = zAtTm + u * tm, lo = 0, hi = tm + 1;
            while (Curves.DistAt(hi, c) + u * hi < target) hi *= 2;
            for (int i = 0; i < 64; i++)
            {
                double mid = (lo + hi) / 2;
                if (Curves.DistAt(mid, c) + u * mid < target) lo = mid; else hi = mid;
            }
            return (lo + hi) / 2;
        }

        /// <summary>How far past its row's z the runner is still alongside this lane's obstacle.</summary>
        public static double Reach(in Row row, int lane, GameConfig c)
        {
            var o = row[lane];
            if (o == Obstacle.None) return 0;
            double u = row.Speed(lane);
            if (u == 0) return c.ObstacleLength(o);
            return Curves.DistAt(MeetTime(row.z + c.VehicleLen(o), u, Curves.TimeAtDist(row.z, c), c), c) - row.z;
        }

        /// <summary>World z of a moving point (row near face or item) at run time t.</summary>
        public static double WorldZ(double meetZ, double u, double meetT, double t) => meetZ + u * (meetT - t);

        public static readonly int[][] Weaves = { new[] { 1, 0, 1, 2, 1 }, new[] { 1, 2, 1, 0, 1 }, new[] { 0, 1, 2, 1, 0 }, new[] { 2, 1, 0, 1, 2 } };
    }

    public struct Row
    {
        public double z; public Obstacle l0, l1, l2;
        /// <summary>v4: speed per lane (m/s, + = toward the runner, - = away, 0 = parked).</summary>
        public double u0, u1, u2;
        public Obstacle this[int i] => i == 0 ? l0 : i == 1 ? l1 : l2;
        public double Speed(int i) => i == 0 ? u0 : i == 1 ? u1 : u2;
        public bool Moving => u0 != 0 || u1 != 0 || u2 != 0;
    }
    /// <summary>z = where the runner meets it. u = moves with a vehicle (world z at time t = z + u (TimeAtDist(z) - t)).
    /// sky = floats at jetpack height (the shawarma at the end of a flight).</summary>
    public struct Item { public int i; public double z; public int lane; public double u; public bool sky; }
    public struct PowerItem { public int i; public double z; public int lane; public PowerKind kind; }

    /// <summary>Generates the track lazily: call Ensure(distance + lookAhead) every frame.</summary>
    public sealed class Level
    {
        public const int FeatureSeedSalt = 0x5bd1e995;

        public readonly List<Row> Rows = new List<Row>();
        public readonly List<Item> Shawarmas = new List<Item>();
        public readonly List<Item> Coins = new List<Item>();
        /// <summary>Power-ups on the road (v3+).</summary>
        public readonly List<PowerItem> Powers = new List<PowerItem>();
        /// <summary>The jetpack's sky coin trail (v3+): only reachable while flying.</summary>
        public readonly List<Item> Air = new List<Item>();
        readonly GameConfig c;
        readonly Rng r, r2;
        double z, nextShawT, nextPowT;
        // v4: lanes kept clear for oncoming trams; the jetpack's landing strip; the flight-end shawarma waiting to be added
        readonly double[] laneBlock = { double.NegativeInfinity, double.NegativeInfinity, double.NegativeInfinity };
        double zoneA = double.PositiveInfinity, zoneB = double.NegativeInfinity;
        bool jetPending; double jetZ; int jetLane;
        readonly double[] speeds = new double[3];
        readonly Obstacle[] lanes = new Obstacle[3];
        readonly List<int> free = new List<int>(3);
        readonly List<int> cand = new List<int>(3);

        public Level(int seed, GameConfig cfg)
        {
            c = cfg; r = new Rng(seed); r2 = new Rng(seed ^ FeatureSeedSalt); z = cfg.startZ; nextShawT = cfg.shawarma.firstAt;
            nextPowT = cfg.powerups != null ? cfg.powerups.firstAt : double.PositiveInfinity;
        }

        /// <summary>A fixed track for tests: exactly these rows and items, nothing is ever generated.</summary>
        public Level(GameConfig cfg, IEnumerable<Row> rows, IEnumerable<Item> coins = null, IEnumerable<Item> shawarmas = null, IEnumerable<PowerItem> powers = null)
            : this(1, cfg)
        {
            Rows.AddRange(rows);
            if (coins != null) Coins.AddRange(coins);
            if (shawarmas != null) Shawarmas.AddRange(shawarmas);
            if (powers != null) Powers.AddRange(powers);
            z = double.PositiveInfinity;
        }

        public Level Ensure(double zMax) { while (z < zMax) Step(); return this; }

        Obstacle Pick()
        {
            double v = r.Next();
            var k = v < 0.38 ? Obstacle.Low : v < 0.66 ? Obstacle.Bar : Obstacle.Truck;
            if (k == Obstacle.Truck && c.trains != null && r2.Next() < c.trains.chance) return Obstacle.Train;
            return k;
        }

        void Step()
        {
            double Z = z, t = Curves.TimeAtDist(Z, c), d = Curves.Difficulty(t, c), sp = Curves.SpeedAt(t, c);
            var m = c.motion;
            if (m != null)
            {
                FlushJet(Z);
                if (Z >= zoneA && Z < zoneB) { z = zoneB; return; } // the jetpack's landing strip: empty road in every lane
                if (t >= 6 && laneBlock[0] <= Z && laneBlock[1] <= Z && laneBlock[2] <= Z && r2.Next() < m.weave) { Weave(Z, sp, m); return; }
            }
            lanes[0] = lanes[1] = lanes[2] = Obstacle.None;

            if (r.Next() < c.density.twoLaneBase + c.density.twoLaneGain * d)
            {
                int f = (int)Math.Floor(r.Next() * 3);
                for (int i = 0; i < 3; i++) if (i != f) lanes[i] = Pick();
                if (r.Next() < c.density.tripleGain * d) lanes[f] = r.Next() < 0.5 ? Obstacle.Low : Obstacle.Bar;
            }
            else
            {
                lanes[(int)Math.Floor(r.Next() * 3)] = Pick();
            }
            bool moving = m != null && Move(Z, t, sp, m);
            Rows.Add(moving
                ? new Row { z = Z, l0 = lanes[0], l1 = lanes[1], l2 = lanes[2], u0 = speeds[0], u1 = speeds[1], u2 = speeds[2] }
                : new Row { z = Z, l0 = lanes[0], l1 = lanes[1], l2 = lanes[2] });

            free.Clear();
            for (int i = 0; i < 3; i++) if (lanes[i] == Obstacle.None && laneBlock[i] <= Z) free.Add(i);

            int taken = -1; // lane used by this row's shawarma or coin line
            if (t >= nextShawT && Shawarmas.Count < c.shawarma.max && free.Count > 0)
            {
                int lane = free[(int)Math.Floor(r.Next() * free.Count)];
                double sz = Z + sp * c.shawarma.leadFraction;
                FlushJet(sz);
                Shawarmas.Add(new Item { i = Shawarmas.Count, z = sz, lane = lane });
                nextShawT = t + c.shawarma.gapBase + c.shawarma.gapPerShawarma * Shawarmas.Count;
                taken = lane;
            }
            else if (free.Count > 0 && r.Next() < c.coins.chance)
            {
                int lane = free[(int)Math.Floor(r.Next() * free.Count)];
                for (int j = 0; j < c.coins.perRow; j++)
                    Coins.Add(new Item { i = Coins.Count, z = Z + 3 + j * c.coins.spacing, lane = lane });
                taken = lane;
            }

            var tr = c.trains;
            if (tr != null && taken == -1)
            {
                // a coin line along a tram roof: only reachable by riding it
                cand.Clear();
                for (int i = 0; i < 3; i++) if (lanes[i] == Obstacle.Train) cand.Add(i);
                if (cand.Count > 0 && r2.Next() < tr.coinChance)
                {
                    int lane = cand[(int)Math.Floor(r2.Next() * cand.Count)];
                    double u = moving ? speeds[lane] : 0;
                    for (int j = 0; j < c.coins.perRow; j++)
                    {
                        if (u == 0) Coins.Add(new Item { i = Coins.Count, z = Z + tr.rampLen + 1.5 + j * c.coins.spacing, lane = lane });
                        else Coins.Add(new Item { i = Coins.Count, z = Curves.DistAt(Motion.MeetTime(Z + 1.5 + j * c.coins.spacing, u, t, c), c), lane = lane, u = u });
                    }
                }
            }

            var pw = c.powerups;
            if (pw != null && t >= nextPowT)
            {
                cand.Clear();
                foreach (int l in free) if (l != taken) cand.Add(l);
                if (cand.Count > 0)
                {
                    int lane = cand[(int)Math.Floor(r2.Next() * cand.Count)];
                    double total = pw.wJetpack + pw.wShoes + pw.wMagnet + pw.wShield;
                    double x = r2.Next() * total;
                    var kind = x < pw.wJetpack ? PowerKind.Jetpack
                        : x < pw.wJetpack + pw.wShoes ? PowerKind.Shoes
                        : x < pw.wJetpack + pw.wShoes + pw.wMagnet ? PowerKind.Magnet
                        : PowerKind.Shield;
                    double pz = Z + sp * pw.lead;
                    Powers.Add(new PowerItem { i = Powers.Count, z = pz, lane = lane, kind = kind });
                    nextPowT = t + pw.gapBase + r2.Next() * pw.gapJitter;
                    if (kind == PowerKind.Jetpack)
                    {
                        // sky coin trail over the flight: from 1 s after pickup to 1 s before the jetpack runs out
                        double tp = Curves.TimeAtDist(pz, c);
                        double zs = Curves.DistAt(tp + 1, c), ze = Curves.DistAt(tp + pw.jetpackS - 1, c);
                        int al = lane;
                        double nextSwitch = zs + 30;
                        for (double az = zs; az <= ze; az += pw.trailSpacing)
                        {
                            if (az >= nextSwitch)
                            {
                                al = al != 1 ? 1 : r2.Next() < 0.5 ? 0 : 2;
                                nextSwitch = az + 20 + r2.Next() * 20;
                            }
                            Air.Add(new Item { i = Air.Count, z = az, lane = al });
                        }
                        // never a second power-up before this flight (and its trail) is over
                        nextPowT = Math.Max(nextPowT, tp + pw.jetpackS + 2);
                        if (m != null)
                        {
                            // land on empty road, with time to see what comes next; a shawarma waits at the end of the trail
                            double tEnd = tp + pw.jetpackS;
                            zoneA = Curves.DistAt(tEnd - 0.5, c);
                            zoneB = Curves.DistAt(tEnd + m.landClear, c);
                            if (m.jetShawarma > 0) { jetPending = true; jetZ = Curves.DistAt(tEnd - 0.4, c); jetLane = al; }
                        }
                    }
                }
            }

            bool truck = lanes[0] == Obstacle.Truck || lanes[1] == Obstacle.Truck || lanes[2] == Obstacle.Truck;
            bool train = lanes[0] == Obstacle.Train || lanes[1] == Obstacle.Train || lanes[2] == Obstacle.Train;
            double adv = sp * (c.density.rowGapBase - c.density.rowGapGain * d) + (truck ? c.density.truckExtra : 0);
            if (tr != null && train) adv = Math.Max(adv + c.density.truckExtra, tr.rampLen + tr.len + 4);
            if (moving) for (int l = 0; l < 3; l++) if (speeds[l] != 0) adv = Math.Max(adv, Reach(lanes[l], speeds[l], Z, t) + 4);
            z += adv;
        }

        /// <summary>v4: which vehicles of this row move (into speeds; false = none). Also keeps lanes clear for
        /// oncoming trams and the landing strip. Same order of random draws as the TypeScript move().</summary>
        bool Move(double Z, double t, double sp, MotionCfg m)
        {
            for (int l = 0; l < 3; l++) if (laneBlock[l] > Z) lanes[l] = Obstacle.None; // an oncoming tram drives through here
            speeds[0] = speeds[1] = speeds[2] = 0;
            bool any = false;
            double tv = Curves.TimeAtDist(Math.Max(0, Z - Motion.VehicleView), c); // when the app first shows this row
            if (t >= 10)
            {
                for (int l = 0; l < 3; l++)
                {
                    var k = lanes[l];
                    double u = 0;
                    if (k == Obstacle.Train && r2.Next() < m.tramMove) u = m.tramSpeed + r2.Next() * m.tramJitter;
                    else if (k == Obstacle.Truck && r2.Next() < m.truckMove)
                    {
                        u = -Math.Min(m.truckSpeed + r2.Next() * m.truckJitter, 0.3 * sp);
                        if (!ClearBehind(l, Z + u * (t - tv))) u = 0; // it would drive through something already on the road
                    }
                    if (u != 0) { any = true; speeds[l] = u; }
                }
            }
            if (Z < zoneA)
            {
                for (int l = 0; l < 3; l++)
                {
                    var k = lanes[l];
                    if (k == Obstacle.None) continue;
                    if (Z > zoneA - 2.4) lanes[l] = Obstacle.None; // right at the landing strip: nothing at all
                    else if ((k == Obstacle.Truck || k == Obstacle.Train) && Z + Reach(k, any ? speeds[l] : 0, Z, t) > zoneA - 2) lanes[l] = Obstacle.Bar;
                    else continue;
                    if (any) speeds[l] = 0;
                }
            }
            if (any && speeds[0] == 0 && speeds[1] == 0 && speeds[2] == 0) any = false;
            if (any)
                for (int l = 0; l < 3; l++)
                    if (speeds[l] > 0) laneBlock[l] = Z + speeds[l] * Motion.OncomingLead(t, sp, speeds[l], c) + c.VehicleLen(Obstacle.Train) + 2;
            return any;
        }

        double Reach(Obstacle k, double u, double Z, double t)
        {
            if (u == 0) return c.ObstacleLength(k);
            return Curves.DistAt(Motion.MeetTime(Z + c.VehicleLen(k), u, t, c), c) - Z;
        }

        /// <summary>Nothing in lane l from road position zFrom up to the end of the track so far.</summary>
        bool ClearBehind(int l, double zFrom)
        {
            double lo = zFrom - 1, longest = c.LongestObstacle;
            for (int k = Rows.Count - 1; k >= 0 && Rows[k].z + longest >= lo; k--) if (Rows[k][l] != Obstacle.None) return false;
            for (int k = Coins.Count - 1; k >= 0 && Coins[k].z >= lo - 15; k--) if (Coins[k].lane == l && Coins[k].z >= lo) return false;
            for (int k = Shawarmas.Count - 1; k >= 0 && Shawarmas[k].z >= lo - 15; k--) if (Shawarmas[k].lane == l && Shawarmas[k].z >= lo) return false;
            for (int k = Powers.Count - 1; k >= 0 && Powers[k].z >= lo - 15; k--) if (Powers[k].lane == l && Powers[k].z >= lo) return false;
            return true;
        }

        /// <summary>A row of coins that weaves across the lanes (no obstacles).</summary>
        void Weave(double Z, double sp, MotionCfg m)
        {
            var p = Motion.Weaves[(int)Math.Floor(r2.Next() * Motion.Weaves.Length)];
            double dz = Math.Max(c.coins.spacing, sp * m.weaveGap);
            for (int j = 0; j < p.Length; j++) Coins.Add(new Item { i = Coins.Count, z = Z + 3 + j * dz, lane = p[j] });
            z = Z + 3 + (p.Length - 1) * dz + sp * 0.8;
        }

        /// <summary>Add the flight's end shawarma once the track reaches it (the list stays sorted by z).</summary>
        void FlushJet(double limit)
        {
            if (jetPending && jetZ <= limit)
            {
                Shawarmas.Add(new Item { i = Shawarmas.Count, z = jetZ, lane = jetLane, sky = true });
                jetPending = false;
            }
        }
    }

    /// <summary>What the client sends to POST /v1/runs/{id}/end.</summary>
    [Serializable] public class Pickup { public int i; public int tMs; public int lane; }
    [Serializable]
    public class RunReport
    {
        public int durationMs;
        public List<Pickup> pickups = new List<Pickup>();
        public List<Pickup> coins = new List<Pickup>();
        public List<Pickup> powers = new List<Pickup>();   // power-ups collected (v3+)
        public List<Pickup> air = new List<Pickup>();      // sky coins collected while flying (v3+)
    }
}
