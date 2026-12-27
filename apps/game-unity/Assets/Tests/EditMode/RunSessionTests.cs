// Collision + pickup rules (README step 4) and the run report the server validates.
using System;
using System.Linq;
using DotBoard.Runner;
using DotBoard.Sim;
using NUnit.Framework;

public class RunSessionTests
{
    static RunSession Begin(int seed)
    {
        var s = new RunSession(seed, new GameConfig());
        s.Begin();
        return s;
    }

    static void RunUntilEnd(RunSession s, Func<RunSession, RunnerAction> brain = null, int maxSteps = 60 * 60 * 15)
    {
        for (int i = 0; i < maxSteps && !s.Ended; i++)
        {
            if (brain != null) s.Apply(brain(s));
            s.Step();
            s.Events.Clear();
        }
    }

    /// <summary>Same checks as packages/sim validateRun (wall clock aside).</summary>
    static void AssertServerWouldAccept(RunSession s, RunReport r)
    {
        var cfg = s.Config;
        Assert.Greater(r.durationMs, 0);
        Assert.LessOrEqual(r.pickups.Count, cfg.shawarma.max);
        var level = new Level(s.Seed, cfg).Ensure(Curves.DistAt(r.durationMs / 1000.0, cfg) + 60);
        void Check(System.Collections.Generic.List<Pickup> list, System.Collections.Generic.List<Item> items, string tag)
        {
            int last = -1;
            foreach (var p in list)
            {
                Assert.Greater(p.i, last, tag + " order");
                last = p.i;
                Assert.Less(p.i, items.Count, tag + " unknown index");
                var it = items[p.i];
                Assert.AreEqual(it.lane, p.lane, tag + " lane");
                double expected = Curves.TimeAtDist(it.z, cfg) * 1000;
                Assert.LessOrEqual(Math.Abs(p.tMs - expected), 350, tag + " timing");
                Assert.LessOrEqual(p.tMs, r.durationMs + 350, tag + " after end");
            }
        }
        Check(r.pickups, level.Shawarmas, "shawarma");
        Check(r.coins, level.Coins, "coin");
    }

    static int FirstObstacleRow(Level level, int lane)
    {
        for (int i = 0; i < level.Rows.Count; i++) if (level.Rows[i][lane] != Obstacle.None) return i;
        return -1;
    }

    [Test]
    public void Standing_still_crashes_into_the_first_obstacle_in_your_lane([Values(1, 2, 3, 4, 5, 6, 7, 8)] int seed)
    {
        var s = Begin(seed);
        RunUntilEnd(s);
        int expect = FirstObstacleRow(s.Level, 1);
        Assert.AreEqual(expect, s.CrashRow);
        var o = s.Level.Rows[expect][1];
        Assert.AreEqual(o == Obstacle.Low ? CrashKind.Low : o == Obstacle.Bar ? CrashKind.Bar : CrashKind.Truck, s.Crash);
        Assert.AreEqual(s.Level.Rows[expect].z, s.Motor.Z, 1.0, "crash happens at the obstacle");
        Assert.IsFalse(s.Motor.Running);
    }

    [Test]
    public void Jumping_clears_a_low_barrier_and_rolling_clears_a_bar_sign()
    {
        foreach (var kind in new[] { Obstacle.Low, Obstacle.Bar })
        {
            // find a seed whose first lane-1 obstacle is this kind
            int seed = Enumerable.Range(1, 500).First(sd =>
            {
                var l = new Level(sd, new GameConfig()).Ensure(400);
                int r = FirstObstacleRow(l, 1);
                return r >= 0 && l.Rows[r][1] == kind;
            });
            var s = Begin(seed);
            s.Level.Ensure(400);
            int row = FirstObstacleRow(s.Level, 1);
            double z0 = s.Level.Rows[row].z;
            bool acted = false;
            RunUntilEnd(s, x =>
            {
                if (acted || z0 - x.Motor.Z > x.Motor.Speed * 0.2) return RunnerAction.None;
                acted = true;
                return kind == Obstacle.Low ? RunnerAction.Jump : RunnerAction.Roll;
            });
            Assert.AreNotEqual(row, s.CrashRow, kind + " should have been cleared");
        }
    }

    [Test]
    public void Jumping_into_a_bar_sign_still_crashes()
    {
        int seed = Enumerable.Range(1, 500).First(sd =>
        {
            var l = new Level(sd, new GameConfig()).Ensure(400);
            int r = FirstObstacleRow(l, 1);
            return r >= 0 && l.Rows[r][1] == Obstacle.Bar;
        });
        var s = Begin(seed);
        s.Level.Ensure(400);
        int row = FirstObstacleRow(s.Level, 1);
        double z0 = s.Level.Rows[row].z;
        bool acted = false;
        RunUntilEnd(s, x => { if (acted || z0 - x.Motor.Z > x.Motor.Speed * 0.15) return RunnerAction.None; acted = true; return RunnerAction.Jump; });
        Assert.AreEqual(row, s.CrashRow);
        Assert.AreEqual(CrashKind.Bar, s.Crash);
    }

    [Test]
    public void Picks_up_exactly_the_coins_in_your_lane()
    {
        var s = Begin(11);
        RunUntilEnd(s);
        double reach = s.Motor.Z + RunSession.RunnerHalfDepth;
        int expected = s.Level.Coins.Count(c => c.lane == 1 && c.z <= reach);
        Assert.AreEqual(expected, s.Coins);
        Assert.IsTrue(s.BuildReport().coins.All(c => c.lane == 1));
    }

    [Test]
    public void Autopilot_runs_are_accepted_by_the_server_rules([Values(1, 7, 42, 99, 123, 2024, 31337, 777777)] int seed)
    {
        var s = Begin(seed);
        var bot = new Autopilot();
        RunUntilEnd(s, bot.Decide, 60 * 60 * 5);
        var r = s.BuildReport();
        AssertServerWouldAccept(s, r);
        TestContext.WriteLine($"seed {seed}: {r.durationMs / 1000.0:0.0}s shawarmas {r.pickups.Count} coins {r.coins.Count} crash {s.Crash} near-misses {s.NearMisses}");
        Assert.Greater(r.durationMs, 20000, "the bot survives at least 20 s");
    }

    [Test]
    public void Report_lists_are_sorted_by_index_even_when_crossed_out_of_order()
    {
        var s = Begin(5);
        var bot = new Autopilot();
        RunUntilEnd(s, bot.Decide, 60 * 120);
        var r = s.BuildReport();
        CollectionAssert.IsOrdered(r.coins.Select(c => c.i));
        CollectionAssert.IsOrdered(r.pickups.Select(c => c.i));
        CollectionAssert.AllItemsAreUnique(r.coins.Select(c => c.i));
    }

    [Test]
    public void Events_report_pickups_crash_and_moves()
    {
        var s = Begin(3);
        s.Apply(RunnerAction.Left);
        Assert.AreEqual(RunEventKind.LaneChange, s.Events[0].Kind);
        s.Events.Clear();
        s.Apply(RunnerAction.Left);
        s.Apply(RunnerAction.Left); // edge
        Assert.AreEqual(RunEventKind.EdgeBump, s.Events.Last().Kind);
        s.Events.Clear();
        int coins = 0, crashes = 0;
        for (int i = 0; i < 60 * 600 && !s.Ended; i++)
        {
            s.Step();
            coins += s.Events.Count(e => e.Kind == RunEventKind.Coin);
            crashes += s.Events.Count(e => e.Kind == RunEventKind.Crash);
            s.Events.Clear();
        }
        Assert.AreEqual(s.Coins, coins);
        Assert.AreEqual(1, crashes);
    }

    [Test]
    public void Nothing_happens_after_the_crash()
    {
        var s = Begin(9);
        RunUntilEnd(s);
        var before = s.BuildReport();
        s.Apply(RunnerAction.Jump);
        for (int i = 0; i < 100; i++) s.Step();
        var after = s.BuildReport();
        Assert.AreEqual(before.durationMs, after.durationMs);
        Assert.AreEqual(before.coins.Count, after.coins.Count);
    }

    [Test]
    public void Revive_carries_on_from_the_crash_spot_and_the_report_stays_valid([Values(1, 2, 3, 4)] int seed)
    {
        var s = Begin(seed);
        RunUntilEnd(s);                                   // stands still: crashes into the first obstacle
        int row = s.CrashRow;
        double z = s.Motor.Z;
        int t = s.Motor.RunTimeMs;
        Assert.IsTrue(s.Revive());
        Assert.IsFalse(s.Ended);
        Assert.AreEqual(CrashKind.None, s.Crash);
        Assert.AreEqual(t, s.Motor.RunTimeMs, "waiting for the choice does not move run time");
        Assert.AreEqual(z, s.Motor.Z, 1e-9, "same spot");
        for (int i = 0; i < 60 && !s.Ended; i++) { s.Step(); s.Events.Clear(); } // 1 s: passes the obstacle that was hit
        Assert.IsFalse(s.Ended, "grace: the same obstacle cannot hit again");
        Assert.Greater(s.Motor.Z, z + 5);
        RunUntilEnd(s);                                   // later obstacles still count
        Assert.IsTrue(s.Ended);
        Assert.Greater(s.CrashRow, row);
        AssertServerWouldAccept(s, s.BuildReport());
    }

    [Test]
    public void Revive_does_nothing_unless_the_run_crashed()
    {
        var s = Begin(3);
        Assert.IsFalse(s.Revive(), "still running");
        s.Abort();
        Assert.IsFalse(s.Revive(), "quit, not a crash");
    }
}
