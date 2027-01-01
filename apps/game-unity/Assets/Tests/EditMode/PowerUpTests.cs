// Trams, power-ups (config v3) and difficulty levels.
using System;
using System.Collections.Generic;
using System.Linq;
using DotBoard.Runner;
using DotBoard.Sim;
using NUnit.Framework;

public class PowerUpTests
{
    static RunSession Begin(int seed, GameConfig c = null)
    {
        var s = new RunSession(seed, c ?? GameConfig.Default());
        s.Begin();
        return s;
    }

    /// <summary>Same checks as packages/sim validateRun, including power-up windows (magnet lanes, jetpack-only sky coins).</summary>
    public static List<string> ServerReasons(RunSession s, RunReport r)
    {
        var cfg = s.Config;
        var reasons = new List<string>();
        var level = new Level(s.Seed, cfg).Ensure(Curves.DistAt(r.durationMs / 1000.0, cfg) + 60);
        bool Check(List<Pickup> list, Func<int, (bool ok, double z, int lane)> item, string tag, Func<int, bool> anyLane = null, Func<int, bool> allowed = null)
        {
            int last = -1;
            foreach (var p in list)
            {
                if (p.i <= last) { reasons.Add(tag + "_order"); return false; }
                last = p.i;
                var it = item(p.i);
                if (!it.ok) { reasons.Add(tag + "_unknown_index"); return false; }
                if (it.lane != p.lane && !(anyLane != null && anyLane(p.tMs))) { reasons.Add(tag + "_wrong_lane"); return false; }
                if (Math.Abs(p.tMs - Curves.TimeAtDist(it.z, cfg) * 1000) > cfg.validation.timeTolMs) { reasons.Add(tag + "_bad_timing"); return false; }
                if (p.tMs > r.durationMs + cfg.validation.timeTolMs) { reasons.Add(tag + "_after_end"); return false; }
                if (allowed != null && !allowed(p.tMs)) { reasons.Add(tag + "_not_allowed"); return false; }
            }
            return true;
        }
        (bool, double, int) From(List<Item> l, int i) => i < l.Count ? (true, l[i].z, l[i].lane) : (false, 0, 0);
        Check(r.pickups, i => From(level.Shawarmas, i), "shawarma");
        bool powersOk = Check(r.powers, i => i < level.Powers.Count ? (true, level.Powers[i].z, level.Powers[i].lane) : (false, 0, 0), "power");
        var win = new Dictionary<PowerKind, List<(double a, double b)>>();
        foreach (PowerKind k in Enum.GetValues(typeof(PowerKind))) win[k] = new List<(double, double)>();
        if (powersOk)
            foreach (var p in r.powers)
            {
                var kind = level.Powers[p.i].kind;
                var list = win[kind];
                double end = p.tMs + cfg.PowerSeconds(kind) * 1000;
                if (list.Count > 0 && p.tMs <= list[list.Count - 1].b) list[list.Count - 1] = (list[list.Count - 1].a, Math.Max(list[list.Count - 1].b, end));
                else list.Add((p.tMs, end));
            }
        double tol = cfg.validation.timeTolMs;
        Func<int, bool> Active(PowerKind k) => t => win[k].Any(w => t >= w.a - tol && t <= w.b + tol);
        Check(r.coins, i => From(level.Coins, i), "coin", Active(PowerKind.Magnet));
        Check(r.air, i => From(level.Air, i), "air", Active(PowerKind.Magnet), Active(PowerKind.Jetpack));
        return reasons;
    }

    /// <summary>Plays with the bot until a power-up of this kind is picked up. False if the bot crashed first.</summary>
    static bool PlayUntilPower(RunSession s, PowerKind kind, Autopilot bot, int maxSteps = 60 * 240)
    {
        for (int i = 0; i < maxSteps && !s.Ended; i++)
        {
            s.Apply(bot.Decide(s));
            s.Step();
            bool got = s.Events.Any(e => e.Kind == RunEventKind.PowerUp && e.Power == kind);
            s.Events.Clear();
            if (got) return true;
        }
        return false;
    }

    static (RunSession s, Autopilot bot) FirstRunWith(PowerKind kind)
    {
        for (int seed = 1; seed < 400; seed++)
        {
            var s = Begin(seed);
            var bot = new Autopilot();
            if (PlayUntilPower(s, kind, bot)) return (s, bot);
        }
        Assert.Fail("no seed where the bot picks up " + kind);
        return default;
    }

    // ------------------------------------------------------------------ motor

    [Test]
    public void Spring_shoes_jump_much_higher()
    {
        var m = new RunnerMotor(GameConfig.Default());
        m.Begin();
        m.HighJump = true;
        Assert.IsTrue(m.Apply(RunnerAction.Jump));
        double apex = 0; int steps = 0;
        while (m.Airborne && steps < 200) { m.Step(); apex = Math.Max(apex, m.Y); steps++; }
        Assert.AreEqual(RunnerMotor.HighJumpHeight, apex, 0.05);
        Assert.AreEqual(RunnerMotor.HighJumpTime, steps / 60.0, 0.03);
        Assert.Greater(apex, RunSession.BarTop + 1, "clears a bar sign with room to spare");
        Assert.Greater(apex, RunSession.RoofHeight, "reaches truck and tram roofs");
    }

    [Test]
    public void Jetpack_climbs_to_cruise_height_then_glides_down_and_lands()
    {
        var m = new RunnerMotor(GameConfig.Default());
        m.Begin();
        m.StartFlight();
        Assert.IsFalse(m.Apply(RunnerAction.Jump), "no jumping in the air");
        Assert.IsFalse(m.Apply(RunnerAction.Roll), "no rolling in the air");
        Assert.IsTrue(m.Apply(RunnerAction.Left), "steering works while flying");
        for (int i = 0; i < 90; i++) m.Step();
        Assert.AreEqual(RunnerMotor.FlyHeight, m.Y, 0.05);
        Assert.IsTrue(m.Flying);
        m.EndFlight();
        int n = 0;
        while (m.Airborne && n < 300) { m.Step(); n++; }
        Assert.IsFalse(m.Airborne);
        Assert.AreEqual(0.0, m.Y);
        Assert.Less(n / 60.0, 1.2, "lands within the landing grace time");
    }

    [Test]
    public void Running_off_a_raised_floor_falls_and_lands()
    {
        var m = new RunnerMotor(GameConfig.Default());
        double floorUntil = 0;
        m.FloorProbe = (z, lane, y) => z < floorUntil ? RunSession.RoofHeight : 0;
        m.Begin();
        floorUntil = m.Z + 20;
        m.Step();
        Assert.AreEqual(RunSession.RoofHeight, m.Y, 1e-9, "steps onto the roof");
        for (int i = 0; i < 200 && m.Z < floorUntil; i++) m.Step();
        m.Step();
        Assert.IsTrue(m.Airborne, "falls off the end");
        for (int i = 0; i < 120 && m.Airborne; i++) m.Step();
        Assert.AreEqual(0.0, m.Y);
    }

    // ------------------------------------------------------------------ trams

    [Test]
    public void Standing_still_in_front_of_a_tram_runs_up_its_ramp_and_rides_the_roof()
    {
        var c = GameConfig.Default();
        int seed = Enumerable.Range(1, 2000).First(sd =>
        {
            var l = new Level(sd, c).Ensure(600);
            int r = l.Rows.FindIndex(row => row[1] != Obstacle.None);
            return r >= 0 && l.Rows[r][1] == Obstacle.Train;
        });
        var s = Begin(seed, c);
        s.Level.Ensure(600);
        int row = s.Level.Rows.FindIndex(r => r[1] != Obstacle.None);
        double rz = s.Level.Rows[row].z, bodyStart = rz + c.trains.rampLen, end = bodyStart + c.trains.len;
        double maxY = 0; bool rode = false;
        for (int i = 0; i < 60 * 30 && !s.Ended && s.Motor.Z < end + 3; i++)
        {
            s.Step(); s.Events.Clear();
            if (s.Motor.Z > rz + 1 && s.Motor.Z < bodyStart) Assert.Greater(s.Motor.Y, 0, "climbing the ramp");
            if (s.Motor.Z > bodyStart + 1 && s.Motor.Z < end - 1) { rode |= Math.Abs(s.Motor.Y - RunSession.RoofHeight) < 1e-9; maxY = Math.Max(maxY, s.Motor.Y); }
        }
        Assert.AreNotEqual(row, s.CrashRow, "a tram is not a wall when you take its ramp");
        Assert.IsTrue(rode, "rode on the roof");
        Assert.AreEqual(RunSession.RoofHeight, maxY, 1e-9);
    }

    [Test]
    public void Moving_into_the_side_of_a_tram_bounces_back()
    {
        var c = GameConfig.Default();
        // a tram in lane 0 and nothing in lane 1 for that row: step left while alongside its body
        int seed = Enumerable.Range(1, 3000).First(sd =>
        {
            var l = new Level(sd, c).Ensure(600);
            int r = l.Rows.FindIndex(row => row[0] != Obstacle.None || row[1] != Obstacle.None);
            return r >= 0 && l.Rows[r][0] == Obstacle.Train && l.Rows[r][1] == Obstacle.None;
        });
        var s = Begin(seed, c);
        s.Level.Ensure(600);
        int row = s.Level.Rows.FindIndex(r => r[0] != Obstacle.None || r[1] != Obstacle.None);
        double mid = s.Level.Rows[row].z + c.trains.rampLen + c.trains.len / 2;
        bool moved = false;
        for (int i = 0; i < 60 * 30 && !s.Ended; i++)
        {
            if (!moved && s.Motor.Z >= mid) { s.Apply(RunnerAction.Left); moved = true; }
            s.Step(); s.Events.Clear();
        }
        Assert.AreNotEqual(row, s.CrashRow, "its side is a stumble, not a crash");
        Assert.GreaterOrEqual(s.Stumbles, 1);
    }

    [Test]
    public void The_bot_rides_trams_and_its_runs_are_valid([Values(1, 7, 42, 99, 2024, 31337)] int seed)
    {
        var s = Begin(seed);
        var bot = new Autopilot();
        int roofSteps = 0;
        for (int i = 0; i < 60 * 60 * 4 && !s.Ended; i++)
        {
            s.Apply(bot.Decide(s)); s.Step(); s.Events.Clear();
            if (!s.Motor.Airborne && s.Motor.Y >= RunSession.RoofHeight - 1e-9) roofSteps++;
        }
        var r = s.BuildReport();
        CollectionAssert.IsEmpty(ServerReasons(s, r));
        TestContext.WriteLine($"seed {seed}: {r.durationMs / 1000.0:0.0}s shawarmas {r.pickups.Count} coins {r.coins.Count} sky {r.air.Count} power-ups {r.powers.Count} roof {roofSteps / 60.0:0.0}s crash {s.Crash}");
        Assert.Greater(r.durationMs, 20000, "the bot survives at least 20 s");
    }

    // ------------------------------------------------------------------ power-ups

    [Test]
    public void Jetpack_flies_over_everything_and_collects_the_sky_trail()
    {
        var (s, bot) = FirstRunWith(PowerKind.Jetpack);
        Assert.IsTrue(s.Motor.Flying);
        Assert.IsTrue(s.PowerActive(PowerKind.Jetpack));
        double until = s.Motor.RunTime + s.Config.powerups.jetpackS - 0.2;
        int groundCoinsBefore = s.BuildReport().coins.Count;
        double maxY = 0;
        while (s.Motor.RunTime < until && !s.Ended)
        {
            s.Apply(bot.Decide(s)); s.Step(); s.Events.Clear();
            maxY = Math.Max(maxY, s.Motor.Y);
        }
        Assert.IsFalse(s.Ended, "nothing can hit you while flying");
        Assert.AreEqual(RunnerMotor.FlyHeight, maxY, 0.05);
        var r = s.BuildReport();
        Assert.Greater(r.air.Count, 5, "sky coins collected");
        Assert.AreEqual(groundCoinsBefore, r.coins.Count, "ground coins stay on the road while flying");
        // runs out: glides down, with a short grace to land
        for (int i = 0; i < 60 && s.Motor.Flying; i++) { s.Step(); s.Events.Clear(); }
        Assert.IsFalse(s.Motor.Flying);
        Assert.IsFalse(s.PowerActive(PowerKind.Jetpack));
        CollectionAssert.IsEmpty(ServerReasons(s, s.BuildReport()));
    }

    [Test]
    public void Coin_magnet_pulls_coins_from_every_lane_and_the_server_accepts_them()
    {
        var (s, bot) = FirstRunWith(PowerKind.Magnet);
        Assert.IsTrue(s.MagnetOn);
        int pulled = 0;
        double until = s.Motor.RunTime + s.Config.powerups.magnetS;
        while (s.Motor.RunTime < until && !s.Ended)
        {
            s.Apply(bot.Decide(s)); s.Step();
            pulled += s.Events.Count(e => e.Kind == RunEventKind.Coin && e.Pulled);
            s.Events.Clear();
        }
        Assert.Greater(pulled, 0, "coins from other lanes came in");
        var r = s.BuildReport();
        CollectionAssert.IsEmpty(ServerReasons(s, r));
        // the same log without the magnet pickup is rejected: lanes only count while it is on
        var noMagnet = s.BuildReport();
        noMagnet.powers.RemoveAll(p => s.Level.Powers[p.i].kind == PowerKind.Magnet);
        CollectionAssert.Contains(ServerReasons(s, noMagnet), "coin_wrong_lane");
    }

    [Test]
    public void Shield_absorbs_one_crash()
    {
        var (s, _) = FirstRunWith(PowerKind.Shield);
        Assert.IsTrue(s.ShieldUp);
        int saves = 0;
        // stand still: the next obstacle in the lane would end the run
        for (int i = 0; i < 60 * 120 && !s.Ended; i++)
        {
            s.Step();
            saves += s.Events.Count(e => e.Kind == RunEventKind.ShieldSave);
            s.Events.Clear();
        }
        Assert.AreEqual(1, saves, "the shield saved exactly once");
        Assert.IsFalse(s.ShieldUp);
        Assert.IsTrue(s.Ended, "the next hit still counts");
        Assert.AreNotEqual(CrashKind.None, s.Crash);
        CollectionAssert.IsEmpty(ServerReasons(s, s.BuildReport()));
    }

    [Test]
    public void Spring_shoes_clear_bar_signs_and_land_on_truck_roofs()
    {
        int clearedHigh = 0, tries = 0;
        for (int seed = 1; seed < 300 && clearedHigh < 3; seed++)
        {
            var s = Begin(seed);
            var bot = new Autopilot();
            if (!PlayUntilPower(s, PowerKind.Shoes, bot)) continue;
            tries++;
            Assert.IsTrue(s.Motor.HighJump);
            double until = s.Motor.RunTime + s.Config.powerups.shoesS - 1.2;
            // only jump: never roll, never change lane
            var jumped = new HashSet<int>();
            while (s.Motor.RunTime < until && !s.Ended)
            {
                var rows = s.Level.Rows;
                double z = s.Motor.Z, v = s.Motor.Speed;
                int lane = s.Motor.LaneAtX;
                for (int i = 0; i < rows.Count; i++)
                {
                    var o = rows[i][lane];
                    if (o == Obstacle.None || rows[i].z < z) continue;
                    if (rows[i].z - z > v * 0.6) break;
                    if ((o == Obstacle.Bar || o == Obstacle.Truck) && rows[i].z - z <= v * 0.36 && !s.Motor.Airborne && s.Motor.Y < 1) { s.Apply(RunnerAction.Jump); jumped.Add(i); }
                    break;
                }
                s.Step(); s.Events.Clear();
                foreach (int i in jumped.ToArray())
                    if (rows[i].z + s.Config.ObstacleLength(rows[i][lane]) < s.Motor.Z && !s.Ended) { clearedHigh++; jumped.Remove(i); }
            }
            CollectionAssert.IsEmpty(ServerReasons(s, s.BuildReport()));
        }
        Assert.Greater(tries, 0);
        Assert.GreaterOrEqual(clearedHigh, 3, "high jumps cleared bar signs / trucks that a normal jump cannot");
        Assert.Greater(RunnerMotor.HighJumpHeight, RunSession.BarTop);
    }

    [Test]
    public void Power_ups_end_on_time()
    {
        var (s, bot) = FirstRunWith(PowerKind.Shoes);
        double left = s.PowerLeft(PowerKind.Shoes);
        Assert.AreEqual(s.Config.powerups.shoesS, left, 0.02);
        Assert.AreEqual(1.0, s.PowerFraction(PowerKind.Shoes), 0.01);
        bool ended = false;
        for (int i = 0; i < 60 * 12 && !s.Ended && !ended; i++)
        {
            s.Apply(bot.Decide(s)); s.Step();
            ended = s.Events.Any(e => e.Kind == RunEventKind.PowerEnd && e.Power == PowerKind.Shoes);
            s.Events.Clear();
        }
        if (s.Ended) Assert.Inconclusive("bot crashed before the shoes ran out");
        Assert.IsTrue(ended);
        Assert.IsFalse(s.Motor.HighJump);
        Assert.AreEqual(0, s.PowerFraction(PowerKind.Shoes));
    }

    [Test]
    public void A_v2_config_has_no_trams_and_no_power_ups()
    {
        var s = new RunSession(5, new GameConfig());
        s.Begin();
        s.Level.Ensure(20000);
        Assert.IsFalse(s.Level.Rows.Any(r => r[0] == Obstacle.Train || r[1] == Obstacle.Train || r[2] == Obstacle.Train));
        Assert.AreEqual(0, s.Level.Powers.Count);
        Assert.AreEqual(0, s.Level.Air.Count);
    }

    // ------------------------------------------------------------------ difficulty levels

    /// <summary>The admin panel's road levels (apps/admin/src/pages/Settings.tsx LEVEL_VALUES).</summary>
    public static GameConfig Preset(int level)
    {
        var c = GameConfig.Default();
        double[][] v =
        {
            //        base  drift  twoBase twoGain triple rowGap  tramMove tramSpeed truckMove weave
            new[] { 13.0, 0.10,  0.10,   0.50,   0.35,  1.25,  0.3,     5.0,      0.35,     0.14 }, // Very easy (the old Normal)
            new[] { 14.0, 0.125, 0.10,   0.58,   0.43,  1.17,  0.4,     6.0,      0.45,     0.12 }, // Medium (the old Hard)
            new[] { 16.0, 0.17,  0.20,   0.62,   0.55,  1.08,  0.5,     7.5,      0.55,     0.10 }, // Hard
            new[] { 18.0, 0.22,  0.30,   0.60,   0.68,  1.00,  0.6,     9.0,      0.65,     0.08 }, // Very hard
        };
        var p = v[level];
        c.speed.@base = p[0]; c.speed.gain = 0; c.speed.drift = p[1];
        c.density.twoLaneBase = p[2]; c.density.twoLaneGain = p[3]; c.density.tripleGain = p[4]; c.density.rowGapBase = p[5];
        c.motion.tramMove = p[6]; c.motion.tramSpeed = p[7]; c.motion.truckMove = p[8]; c.motion.weave = p[9];
        return c;
    }

    static (double medianS, double medianShaw) Survival(GameConfig c, double reaction, int seeds)
    {
        var times = new List<double>();
        var shaw = new List<double>();
        for (int seed = 1; seed <= seeds; seed++)
        {
            var s = new RunSession(seed * 7919, c);
            s.Begin();
            var bot = new Autopilot { Reaction = reaction };
            for (int i = 0; i < 60 * 60 * 6 && !s.Ended; i++) { s.Apply(bot.Decide(s)); s.Step(); s.Events.Clear(); }
            times.Add(s.Motor.RunTime);
            shaw.Add(s.Shawarmas);
        }
        times.Sort(); shaw.Sort();
        return (times[times.Count / 2], shaw[shaw.Count / 2]);
    }

    static readonly string[] LevelNames = { "Very easy", "Medium", "Hard", "Very hard" };

    [Test]
    public void Every_road_number_of_each_level_is_harder_than_the_level_before()
    {
        for (int l = 1; l < 4; l++)
        {
            GameConfig a = Preset(l - 1), b = Preset(l);
            string n = $"{LevelNames[l]} vs {LevelNames[l - 1]}: ";
            for (double t = 5; t <= 600; t += 5) // (the two old levels start with the same share of two-lane walls)
            {
                Assert.Greater(Curves.SpeedAt(t, b), Curves.SpeedAt(t, a), n + "faster at " + t + " s");
                double da = Curves.Difficulty(t, a), db = Curves.Difficulty(t, b);
                Assert.Greater(b.density.twoLaneBase + b.density.twoLaneGain * db, a.density.twoLaneBase + a.density.twoLaneGain * da, n + "more two-lane walls at " + t + " s");
                Assert.Greater(b.density.tripleGain * db + 1e-9, a.density.tripleGain * da, n + "more fully blocked rows at " + t + " s");
                Assert.Less(b.density.rowGapBase - b.density.rowGapGain * db, a.density.rowGapBase - a.density.rowGapGain * da, n + "rows closer together at " + t + " s");
            }
            Assert.Greater(b.motion.tramMove, a.motion.tramMove, n + "more trams coming at you");
            Assert.Greater(b.motion.tramSpeed, a.motion.tramSpeed, n + "faster trams");
            Assert.Greater(b.motion.truckMove, a.motion.truckMove, n + "more trucks driving away");
            Assert.Less(b.motion.weave, a.motion.weave, n + "fewer breathers (weave rows)");
        }
    }

    [Test]
    public void The_new_Hard_and_Very_hard_levels_end_runs_much_sooner()
    {
        // a bot with a short reaction time that never misreads a lane: far better than a person, so
        // what matters is the trend (it barely notices the speed difference between the two easy levels)
        const double reaction = 0.06;
        var results = Enumerable.Range(0, 4).Select(l => Survival(Preset(l), reaction, 24)).ToArray();
        for (int l = 0; l < 4; l++) TestContext.WriteLine($"{LevelNames[l]}: bot median {results[l].medianS:0} s, {results[l].medianShaw} shawarmas");
        var noPowers = Preset(0); noPowers.trains = null; noPowers.powerups = null;
        var plain = Survival(noPowers, reaction, 24);
        TestContext.WriteLine($"Very easy without trams and power-ups (the old game): bot median {plain.medianS:0} s, {plain.medianShaw} shawarmas");
        Assert.Less(results[2].medianS, Math.Min(results[0].medianS, results[1].medianS) * 0.85, "Hard ends runs sooner than both easier levels");
        Assert.Less(results[3].medianS, results[2].medianS * 0.9, "Very hard ends runs sooner than Hard");
        Assert.LessOrEqual(results[3].medianShaw, results[2].medianShaw);
        Assert.LessOrEqual(results[2].medianShaw, Math.Min(results[0].medianShaw, results[1].medianShaw));
        Assert.Greater(results[3].medianS, 15, "Very hard is hard, not impossible");
    }
}
