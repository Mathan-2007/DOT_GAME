// C# port of packages/sim/src/index.ts.
// MUST produce the same track as the server for the same seed + config.
// Verified by Assets/Tests/EditMode/SimGoldenTests.cs against packages/sim/vectors/golden.json.
// If you change one side, change the other and regenerate the vectors (npm run vectors).
using System;
using System.Collections.Generic;

namespace DotBoard.Sim
{
    public enum Obstacle : byte { None = 0, Low = 1, Bar = 2, Truck = 3 }

    [Serializable] public class SpeedCfg { public double @base = 12, gain = 15, tau = 80, drift = 0.006; }
    [Serializable] public class DensityCfg { public double tau = 80, twoLaneBase = 0.1, twoLaneGain = 0.5, tripleGain = 0.35, rowGapBase = 1.25, rowGapGain = 0.5, truckExtra = 6, truckLen = 9; }
    [Serializable] public class ShawarmaCfg { public double firstAt = 0, gapBase = 4.6, gapPerShawarma = 0.21, leadFraction = 0.45; public int max = 1000; }
    [Serializable] public class ValidationCfg { public double timeTolMs = 350, durationSlackMs = 2000, maxRunMs = 60 * 60 * 1000; }
    [Serializable] public class CoinsCfg { public double chance = 0.55, spacing = 2.4; public int perRow = 5, dailyCap = 400; }

    /// <summary>Same shape as the server's GameConfig JSON (from POST /runs/start).</summary>
    [Serializable]
    public class GameConfig
    {
        public int version = 1;
        public int lanes = 3;
        public double startZ = 40;
        public SpeedCfg speed = new SpeedCfg();
        public DensityCfg density = new DensityCfg();
        public ShawarmaCfg shawarma = new ShawarmaCfg();
        public CoinsCfg coins = new CoinsCfg();
        public ValidationCfg validation = new ValidationCfg();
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

    /// <summary>Generates the track lazily: call Ensure(distance + lookAhead) every frame.</summary>
    public sealed class Level
    {
        public readonly List<Row> Rows = new List<Row>();
        public readonly List<Item> Shawarmas = new List<Item>();
        public readonly List<Item> Coins = new List<Item>();
        readonly GameConfig c;
        readonly Rng r;
        double z, nextShawT;
        readonly Obstacle[] lanes = new Obstacle[3];
        readonly List<int> free = new List<int>(3);

        public Level(int seed, GameConfig cfg)
        {
            c = cfg; r = new Rng(seed); z = cfg.startZ; nextShawT = cfg.shawarma.firstAt;
        }

        public Level Ensure(double zMax) { while (z < zMax) Step(); return this; }

        Obstacle Pick()
        {
            double v = r.Next();
            return v < 0.38 ? Obstacle.Low : v < 0.66 ? Obstacle.Bar : Obstacle.Truck;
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

            if (t >= nextShawT && Shawarmas.Count < c.shawarma.max && free.Count > 0)
            {
                int lane = free[(int)Math.Floor(r.Next() * free.Count)];
                Shawarmas.Add(new Item { i = Shawarmas.Count, z = Z + sp * c.shawarma.leadFraction, lane = lane });
                nextShawT = t + c.shawarma.gapBase + c.shawarma.gapPerShawarma * Shawarmas.Count;
            }
            else if (free.Count > 0 && r.Next() < c.coins.chance)
            {
                int lane = free[(int)Math.Floor(r.Next() * free.Count)];
                for (int j = 0; j < c.coins.perRow; j++)
                    Coins.Add(new Item { i = Coins.Count, z = Z + 3 + j * c.coins.spacing, lane = lane });
            }

            bool truck = lanes[0] == Obstacle.Truck || lanes[1] == Obstacle.Truck || lanes[2] == Obstacle.Truck;
            z += sp * (c.density.rowGapBase - c.density.rowGapGain * d) + (truck ? c.density.truckExtra : 0);
        }
    }

    /// <summary>What the client sends to POST /v1/runs/{id}/end.</summary>
    [Serializable] public class Pickup { public int i; public int tMs; public int lane; }
    [Serializable] public class RunReport { public int durationMs; public List<Pickup> pickups = new List<Pickup>(); public List<Pickup> coins = new List<Pickup>(); }
}
