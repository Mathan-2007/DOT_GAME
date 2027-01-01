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

        public static GameConfig Default() => new GameConfig { version = 3, trains = new TrainsCfg(), powerups = new PowerupsCfg() };

        /// <summary>How far past its row's z an obstacle reaches (m).</summary>
        public double ObstacleLength(Obstacle o) =>
            o == Obstacle.Truck ? density.truckLen
            : o == Obstacle.Train ? (trains != null ? trains.rampLen + trains.len : density.truckLen)
            : 0.4;

        /// <summary>Longest obstacle (for despawn and collision look-behind).</summary>
        public double LongestObstacle => trains != null ? Math.Max(density.truckLen, trains.rampLen + trains.len) : density.truckLen;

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

    public struct Row { public double z; public Obstacle l0, l1, l2; public Obstacle this[int i] => i == 0 ? l0 : i == 1 ? l1 : l2; }
    public struct Item { public int i; public double z; public int lane; }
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
        readonly Obstacle[] lanes = new Obstacle[3];
        readonly List<int> free = new List<int>(3);
        readonly List<int> cand = new List<int>(3);

        public Level(int seed, GameConfig cfg)
        {
            c = cfg; r = new Rng(seed); r2 = new Rng(seed ^ FeatureSeedSalt); z = cfg.startZ; nextShawT = cfg.shawarma.firstAt;
            nextPowT = cfg.powerups != null ? cfg.powerups.firstAt : double.PositiveInfinity;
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
            Rows.Add(new Row { z = Z, l0 = lanes[0], l1 = lanes[1], l2 = lanes[2] });

            free.Clear();
            for (int i = 0; i < 3; i++) if (lanes[i] == Obstacle.None) free.Add(i);

            int taken = -1; // lane used by this row's shawarma or coin line
            if (t >= nextShawT && Shawarmas.Count < c.shawarma.max && free.Count > 0)
            {
                int lane = free[(int)Math.Floor(r.Next() * free.Count)];
                Shawarmas.Add(new Item { i = Shawarmas.Count, z = Z + sp * c.shawarma.leadFraction, lane = lane });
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
                    for (int j = 0; j < c.coins.perRow; j++)
                        Coins.Add(new Item { i = Coins.Count, z = Z + tr.rampLen + 1.5 + j * c.coins.spacing, lane = lane });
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
                    }
                }
            }

            bool truck = lanes[0] == Obstacle.Truck || lanes[1] == Obstacle.Truck || lanes[2] == Obstacle.Truck;
            bool train = lanes[0] == Obstacle.Train || lanes[1] == Obstacle.Train || lanes[2] == Obstacle.Train;
            double adv = sp * (c.density.rowGapBase - c.density.rowGapGain * d) + (truck ? c.density.truckExtra : 0);
            if (tr != null && train) adv = Math.Max(adv + c.density.truckExtra, tr.rampLen + tr.len + 4);
            z += adv;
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
