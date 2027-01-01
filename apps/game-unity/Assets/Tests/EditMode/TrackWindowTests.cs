// Track streaming rules from apps/game-unity/README.md step 3.
using System;
using System.Collections.Generic;
using DotBoard.Runner;
using DotBoard.Sim;
using NUnit.Framework;

public class TrackWindowTests
{
    /// <summary>Records every call and the peak number of live things of each kind.</summary>
    sealed class CountingView : ITrackView
    {
        public double RunnerZ;
        public readonly HashSet<int> Rows = new HashSet<int>(), Coins = new HashSet<int>(), Shaw = new HashSet<int>();
        public readonly Dictionary<int, Row> RowData = new Dictionary<int, Row>();
        public int SpawnedRows, SpawnedCoins, SpawnedShaw;
        public int PeakRows, PeakCoins, PeakShaw, PeakLow, PeakBar, PeakTruck;
        public int MaxRowSpan, MaxCoinSpan, MaxShawSpan;
        public double MinLeadAtSpawn = double.MaxValue;
        public bool Started;
        int low, bar, truck, rowMin = int.MaxValue, coinMin = int.MaxValue, shawMin = int.MaxValue;

        void Lead(double z) { if (Started) MinLeadAtSpawn = Math.Min(MinLeadAtSpawn, z - RunnerZ); }
        static void Count(in Row r, ref int lo, ref int ba, ref int tr, int d)
        {
            for (int i = 0; i < 3; i++)
            {
                if (r[i] == Obstacle.Low) lo += d;
                else if (r[i] == Obstacle.Bar) ba += d;
                else if (r[i] == Obstacle.Truck) tr += d;
            }
        }

        public void SpawnRow(int index, in Row row)
        {
            Assert.IsTrue(Rows.Add(index), "row spawned twice");
            Assert.AreEqual(SpawnedRows, index, "rows spawn in order");
            SpawnedRows++; RowData[index] = row; Lead(row.z);
            Count(row, ref low, ref bar, ref truck, +1);
            PeakRows = Math.Max(PeakRows, Rows.Count);
            PeakLow = Math.Max(PeakLow, low); PeakBar = Math.Max(PeakBar, bar); PeakTruck = Math.Max(PeakTruck, truck);
            for (int l = 0; l < 3; l++) if (row[l] == Obstacle.Train) train++;
            PeakTrain = Math.Max(PeakTrain, train);
            rowMin = Math.Min(rowMin, index); MaxRowSpan = Math.Max(MaxRowSpan, index - Min(Rows, ref rowMin) + 1);
        }
        public void DespawnRow(int index)
        {
            Assert.IsTrue(Rows.Remove(index), "row despawned but not live");
            var r = RowData[index]; RowData.Remove(index);
            Count(r, ref low, ref bar, ref truck, -1);
            for (int l = 0; l < 3; l++) if (r[l] == Obstacle.Train) train--;
        }
        int train;
        public int PeakTrain;
        public void SpawnCoin(in Item c)
        {
            Assert.IsTrue(Coins.Add(c.i)); Assert.AreEqual(SpawnedCoins++, c.i); Lead(c.z);
            PeakCoins = Math.Max(PeakCoins, Coins.Count);
            MaxCoinSpan = Math.Max(MaxCoinSpan, c.i - Min(Coins, ref coinMin) + 1);
        }
        public void DespawnCoin(int i) => Assert.IsTrue(Coins.Remove(i));
        public void SpawnShawarma(in Item s)
        {
            Assert.IsTrue(Shaw.Add(s.i)); Assert.AreEqual(SpawnedShaw++, s.i); Lead(s.z);
            PeakShaw = Math.Max(PeakShaw, Shaw.Count);
            MaxShawSpan = Math.Max(MaxShawSpan, s.i - Min(Shaw, ref shawMin) + 1);
        }
        public void DespawnShawarma(int i) => Assert.IsTrue(Shaw.Remove(i));
        public readonly HashSet<int> Powers = new HashSet<int>(), Air = new HashSet<int>();
        public int PeakPowers, PeakAir;
        public void SpawnPower(in PowerItem p) { Assert.IsTrue(Powers.Add(p.i)); Lead(p.z); PeakPowers = Math.Max(PeakPowers, Powers.Count); }
        public void DespawnPower(int i) => Assert.IsTrue(Powers.Remove(i));
        public void SpawnAirCoin(in Item c) { Assert.IsTrue(Air.Add(c.i)); Lead(c.z); PeakAir = Math.Max(PeakAir, Air.Count); }
        public void DespawnAirCoin(int i) => Assert.IsTrue(Air.Remove(i));

        static int Min(HashSet<int> set, ref int cached)
        {
            if (set.Contains(cached)) return cached;
            int m = int.MaxValue; foreach (var v in set) if (v < m) m = v;
            cached = m; return m;
        }
    }

    /// <summary>Plays a whole run at 60 steps/s, like the game does.</summary>
    static CountingView Play(int seed, double seconds, out TrackWindow w, GameConfig c = null)
    {
        c ??= new GameConfig();
        var v = new CountingView();
        w = new TrackWindow(seed, c, v);
        w.Advance(Curves.DistAt(0, c));
        v.Started = true;
        int steps = (int)(seconds * 60);
        for (int i = 1; i <= steps; i++) { v.RunnerZ = Curves.DistAt(i / 60.0, c); w.Advance(v.RunnerZ); }
        return v;
    }

    [Test]
    public void Generates_120_m_ahead_and_spawns_everything_in_range()
    {
        var c = new GameConfig();
        var v = new CountingView();
        var w = new TrackWindow(7, c, v);
        w.Advance(500);
        foreach (var r in w.Level.Rows) if (r.z <= 620) Assert.IsTrue(v.Rows.Contains(w.Level.Rows.IndexOf(r)) || r.z + c.density.truckLen < 485);
        Assert.Greater(w.Level.Rows[w.Level.Rows.Count - 1].z + 1e-9, 620 - 30, "generated up to ~z+120");
    }

    [Test]
    public void Things_appear_far_ahead_never_next_to_the_runner()
    {
        var v = Play(12345, 120, out _);
        Assert.Greater(v.MinLeadAtSpawn, 100, "spawned at least 100 m ahead (fog hides the pop-in)");
    }

    [Test]
    public void Whole_runs_fit_the_pools([Values(1, 42, 777, 2024, 99991, -5, 123456789)] int seed)
    {
        // 15 min = the server's maxRunMs: the longest possible run.
        var v = Play(seed, 15 * 60, out var w);
        Assert.LessOrEqual(v.PeakLow, TrackBudget.Low, "low barriers");
        Assert.LessOrEqual(v.PeakBar, TrackBudget.Bar, "bar signs");
        Assert.LessOrEqual(v.PeakTruck, TrackBudget.Truck, "trucks");
        Assert.LessOrEqual(v.MaxRowSpan, TrackBudget.Rows, "row ring");
        Assert.LessOrEqual(v.MaxCoinSpan, TrackBudget.Coins, "coin ring");
        Assert.LessOrEqual(v.MaxShawSpan, TrackBudget.Shawarmas, "shawarma ring");
        int inRange = 0;                                         // the level may already hold the next one past the window
        foreach (var s in w.Level.Shawarmas) if (s.z <= v.RunnerZ + TrackWindow.Ahead) inRange++;
        Assert.AreEqual(inRange, v.SpawnedShaw, "every generated shawarma in range was shown");
        TestContext.WriteLine($"seed {seed}: low {v.PeakLow} bar {v.PeakBar} truck {v.PeakTruck} rows {v.MaxRowSpan} coins {v.MaxCoinSpan} shaw {v.MaxShawSpan}");
    }

    [Test]
    public void Road_chunks_cover_the_window()
    {
        Assert.GreaterOrEqual(TrackBudget.Chunks * TrackBudget.ChunkLength, TrackWindow.Ahead + TrackWindow.Behind + TrackBudget.ChunkLength);
    }

    [Test]
    public void Clear_despawns_everything()
    {
        var v = Play(3, 30, out var w);
        w.Clear();
        Assert.AreEqual(0, v.Rows.Count); Assert.AreEqual(0, v.Coins.Count); Assert.AreEqual(0, v.Shaw.Count);
        Assert.AreEqual(0, w.LiveRows); Assert.AreEqual(0, w.LiveCoins); Assert.AreEqual(0, w.LiveShawarmas);
    }

    [Test]
    public void Same_seed_same_track()
    {
        var a = Play(555, 60, out var wa);
        var b = Play(555, 60, out var wb);
        Assert.AreEqual(wa.Level.Rows.Count, wb.Level.Rows.Count);
        for (int i = 0; i < wa.Level.Rows.Count; i++)
        {
            Assert.AreEqual(wa.Level.Rows[i].z, wb.Level.Rows[i].z);
            for (int l = 0; l < 3; l++) Assert.AreEqual(wa.Level.Rows[i][l], wb.Level.Rows[i][l]);
        }
    }

    [Test]
    public void Whole_v3_runs_fit_the_pools([Values(1, 42, 2024, -5)] int seed)
    {
        var c = GameConfig.Default();
        var v = Play(seed, 15 * 60, out var w, c);
        Assert.LessOrEqual(v.PeakLow, TrackBudget.Low, "low barriers");
        Assert.LessOrEqual(v.PeakBar, TrackBudget.Bar, "bar signs");
        Assert.LessOrEqual(v.PeakTruck, TrackBudget.Truck, "trucks");
        Assert.LessOrEqual(v.PeakTrain, TrackBudget.Train, "trams");
        Assert.LessOrEqual(v.MaxRowSpan, TrackBudget.Rows, "row ring");
        Assert.LessOrEqual(v.MaxCoinSpan, TrackBudget.Coins, "coin ring");
        Assert.LessOrEqual(v.PeakPowers, TrackBudget.Powers, "power-up ring");
        Assert.LessOrEqual(v.PeakAir, TrackBudget.AirCoins, "sky coin ring");
        Assert.Greater(w.Level.Powers.Count, 20);
        TestContext.WriteLine($"v3 seed {seed}: low {v.PeakLow} bar {v.PeakBar} truck {v.PeakTruck} tram {v.PeakTrain} rows {v.MaxRowSpan} coins {v.MaxCoinSpan} powers {v.PeakPowers} air {v.PeakAir}");
        w.Clear();
        Assert.AreEqual(0, v.Powers.Count); Assert.AreEqual(0, v.Air.Count);
    }
}
