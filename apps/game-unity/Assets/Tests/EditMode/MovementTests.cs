// Movement and collision feel (config v4): landing on vehicles at every jump timing and speed, climbing,
// bouncing off a vehicle's side, jump buffering, coyote time, fast zigzags for coins, moving vehicles,
// and the jetpack's landing strip + end-of-trail shawarma.
using System;
using System.Collections.Generic;
using System.Linq;
using DotBoard.Runner;
using DotBoard.Sim;
using NUnit.Framework;

public class MovementTests
{
    const double H = RunSession.RunnerHalfDepth;

    /// <summary>v4 config at one steady speed (no speed-up), so a test runs at exactly that speed.</summary>
    static GameConfig Flat(double speed)
    {
        var c = GameConfig.Default();
        c.speed = new SpeedCfg { @base = speed, gain = 0, tau = 80, drift = 0 };
        return c;
    }

    static Row R(double z, int lane, Obstacle o, double u = 0)
    {
        var r = new Row { z = z };
        if (lane == 0) { r.l0 = o; r.u0 = u; } else if (lane == 1) { r.l1 = o; r.u1 = u; } else { r.l2 = o; r.u2 = u; }
        return r;
    }

    static RunSession Track(GameConfig c, Row[] rows, Item[] coins = null)
    {
        var s = new RunSession(1, c, new Level(c, rows, coins));
        s.Begin();
        return s;
    }

    static (Obstacle o, double u, double top, double len) Kind(string kind, GameConfig c) => kind switch
    {
        "truck" => (Obstacle.Truck, 0.0, RunSession.CabTop, c.density.truckLen),           // parked, its cab faces you
        "truckAway" => (Obstacle.Truck, -5.0, RunSession.RoofHeight, c.density.truckLen),  // driving away: cargo box first
        _ => (Obstacle.Train, 8.0, RunSession.RoofHeight, c.trains.len),                   // oncoming tram (no ramp)
    };

    /// <summary>Jump (spring shoes or not) at every distance before a vehicle and check how it ends.
    /// Returns (landed on its roof, crashed) counts.</summary>
    static (int landed, int crashed) Sweep(double speed, string kind, bool shoes)
    {
        var c = Flat(speed);
        var (o, u, top, len) = Kind(kind, c);
        const double face = 80;
        int landed = 0, crashed = 0;
        for (double d = 0.1; d <= 26; d += 0.25)
        {
            var s = Track(c, new[] { R(face, 1, o, u) });
            var row = s.Level.Rows[0];
            s.Motor.HighJump = shoes;
            bool jumped = false, wasUp = false, onRoof = false;
            double yMeet = double.NaN;
            for (int i = 0; i < 60 * 30 && !s.Ended; i++)
            {
                double t0 = s.Motor.RunTime;
                double bnPrev = s.WorldNear(row, 1, t0), pFront = s.Motor.Z + H, pY = s.Motor.Y;
                if (!jumped && bnPrev - (s.Motor.Z + H) <= d) { s.Apply(RunnerAction.Jump); jumped = true; }
                s.Step(); s.Events.Clear();
                double bn = s.WorldNear(row, 1, s.Motor.RunTime), front = s.Motor.Z + H;
                if (pFront < bnPrev && front >= bn)
                {
                    double k = -(pFront - bnPrev) / ((front - bn) - (pFront - bnPrev));
                    yMeet = Math.Max(s.Motor.Y, pY + k * (s.Motor.Y - pY));
                }
                bool over = front > bn && s.Motor.Z - H < bn + len;
                if (over && s.Motor.Y >= top - 1e-9) wasUp = true;
                if (over && Math.Abs(s.Motor.Y - RunSession.RoofHeight) < 1e-9 && !s.Motor.Airborne) onRoof = true;
                if (s.Motor.Z - H > s.WorldNear(row, 1, s.Motor.RunTime) + len + 6) break;
            }
            if (s.Ended)
            {
                crashed++;
                Assert.AreEqual(0, s.CrashRow, $"{kind} @{speed} d={d}");
                // a crash only when the feet were clearly below its top where they met it; never after being up on it
                Assert.Less(yMeet, top - RunSession.LedgeAssist + 1e-6, $"{kind} @{speed} d={d}: died with feet at {yMeet:0.00} (top {top})");
                Assert.IsFalse(wasUp, $"{kind} @{speed} d={d}: died after reaching the top");
            }
            else if (onRoof) landed++;
        }
        return (landed, crashed);
    }

    [Test]
    public void A_spring_shoe_jump_onto_a_vehicle_never_dies_at_the_top(
        [Values(13.0, 22.0, 32.0)] double speed, [Values("truck", "truckAway", "tram")] string kind)
    {
        var (landed, crashed) = Sweep(speed, kind, true);
        Assert.Greater(landed, 8, $"many jump timings land on the roof ({landed} landed, {crashed} crashed)");
    }

    [Test]
    public void A_normal_jump_cannot_reach_a_truck_and_every_crash_is_a_clear_one(
        [Values(13.0, 32.0)] double speed, [Values("truck", "truckAway", "tram")] string kind)
    {
        var (landed, crashed) = Sweep(speed, kind, false);
        Assert.AreEqual(0, landed, "a normal jump (1.5 m) is far below a roof");
        Assert.Greater(crashed, 0);
    }

    [Test]
    public void From_a_truck_cab_the_runner_steps_up_onto_the_cargo_box()
    {
        var c = Flat(16);
        var s = Track(c, new[] { R(60, 1, Obstacle.Truck) });
        s.Motor.HighJump = true;
        int climbs = 0; bool onCab = false, onBox = false;
        // jumped from far: the feet are already coming down (2.5 m) when they pass the cab's front, so they land
        // on the cab (2.3 m), and the cargo box behind it is a step up
        for (int i = 0; i < 60 * 10 && !s.Ended && s.Motor.Z < 75; i++)
        {
            if (!s.Motor.Airborne && s.Motor.Y < 0.1 && 60 - (s.Motor.Z + H) <= 16 * 0.80 && s.Motor.LastJumpAt < 0) s.Apply(RunnerAction.Jump);
            s.Step();
            climbs += s.Events.Count(e => e.Kind == RunEventKind.Climb);
            s.Events.Clear();
            if (!s.Motor.Airborne && Math.Abs(s.Motor.Y - RunSession.CabTop) < 1e-9) onCab = true;
            if (!s.Motor.Airborne && Math.Abs(s.Motor.Y - RunSession.RoofHeight) < 1e-9) onBox = true;
        }
        Assert.IsFalse(s.Ended, "no crash");
        Assert.IsTrue(onBox, "ended up on the cargo box");
        Assert.IsTrue(onCab, "came down on the cab");
        Assert.Greater(climbs, 0, "stepped up onto the cargo box");
    }

    [Test]
    public void Changing_lane_into_the_side_of_a_vehicle_bounces_back(
        [Values("truck", "truckAway", "tram", "tramRamp")] string kind)
    {
        var c = Flat(15);
        var (o, u, _, len) = kind == "tramRamp" ? (Obstacle.Train, 0.0, RunSession.RoofHeight, c.trains.len) : Kind(kind, c);
        double off = kind == "tramRamp" ? c.trains.rampLen : 0;
        var s = Track(c, new[] { R(70, 0, o, u) });
        var row = s.Level.Rows[0];
        bool pressed = false;
        int stumbles = 0;
        for (int i = 0; i < 60 * 20 && !s.Ended; i++)
        {
            double bn = s.WorldNear(row, 0, s.Motor.RunTime) + off;
            if (!pressed && s.Motor.Z > bn + 2 && s.Motor.Z < bn + len - 3) { s.Apply(RunnerAction.Left); pressed = true; }
            s.Step();
            stumbles += s.Events.Count(e => e.Kind == RunEventKind.Stumble);
            s.Events.Clear();
            if (pressed && s.Motor.Z > s.WorldNear(row, 0, s.Motor.RunTime) + off + len + 5) break;
        }
        Assert.IsTrue(pressed);
        Assert.IsFalse(s.Ended, "its side is not a crash");
        Assert.AreEqual(1, stumbles);
        Assert.AreEqual(1, s.Motor.LaneAtX, "back in the lane we came from");
        Assert.AreEqual(1, s.Stumbles);
    }

    [Test]
    public void Running_into_a_vehicle_head_on_still_crashes()
    {
        foreach (var kind in new[] { "truck", "truckAway", "tram" })
        {
            var c = Flat(18);
            var (o, u, _, _) = Kind(kind, c);
            var s = Track(c, new[] { R(70, 1, o, u) });
            for (int i = 0; i < 60 * 20 && !s.Ended; i++) { s.Step(); s.Events.Clear(); }
            Assert.IsTrue(s.Ended, kind);
            Assert.AreEqual(o == Obstacle.Train ? CrashKind.Train : CrashKind.Truck, s.Crash, kind);
        }
    }

    [Test]
    public void A_jump_pressed_just_before_landing_happens_on_landing()
    {
        var m = new RunnerMotor(Flat(15));
        m.Begin();
        Assert.IsTrue(m.Apply(RunnerAction.Jump));
        double first = m.LastJumpAt;
        while (m.RunTime < first + RunnerMotor.JumpTime - 0.1) m.Step();
        Assert.IsTrue(m.Airborne);
        Assert.IsFalse(m.Apply(RunnerAction.Jump), "no double jump in the air");
        bool again = false;
        for (int i = 0; i < 20; i++) { m.Step(); if (m.LastJumpAt > first) { again = true; break; } }
        Assert.IsTrue(again, "the early press became a jump the moment the feet touched down");
        Assert.AreEqual(first + RunnerMotor.JumpTime, m.LastJumpAt, 1.5 * RunnerMotor.FixedDt);
    }

    [Test]
    public void A_jump_just_after_running_off_a_roof_still_works()
    {
        foreach (double late in new[] { 0.03, 0.08, 0.2 })
        {
            var m = new RunnerMotor(Flat(15)) { FloorProbe = (z, lane, y) => z < 30 ? RunSession.RoofHeight : 0 };
            m.Begin();
            while (m.Z < 30 || !m.Airborne) m.Step();
            double fellAt = m.RunTime;
            while (m.RunTime < fellAt + late) m.Step();
            bool ok = m.Apply(RunnerAction.Jump);
            Assert.AreEqual(late <= RunnerMotor.CoyoteTime, ok, $"jump {late:0.00} s after the edge");
        }
    }

    [Test]
    public void Lane_changes_chain_instantly_and_always_end_exactly_on_a_lane()
    {
        var c = Flat(20);
        var s = Track(c, new Row[0]);
        var rnd = new Random(5);
        for (int i = 0; i < 60 * 60; i++)
        {
            if (rnd.NextDouble() < 0.12) s.Apply(rnd.NextDouble() < 0.5 ? RunnerAction.Left : RunnerAction.Right);
            s.Step(); s.Events.Clear();
            Assert.GreaterOrEqual(s.Motor.X, RunnerMotor.LaneX[0] - 1e-9);
            Assert.LessOrEqual(s.Motor.X, RunnerMotor.LaneX[2] + 1e-9);
        }
        for (int i = 0; i < 12; i++) { s.Step(); s.Events.Clear(); }
        Assert.AreEqual(RunnerMotor.LaneX[s.Motor.Lane], s.Motor.X, 1e-9, "settled on the lane it was heading to");
        // two quick swipes in one frame move two lanes
        s.Apply(RunnerAction.Left); s.Apply(RunnerAction.Left);
        Assert.AreEqual(0, s.Motor.Lane);
        s.Apply(RunnerAction.Right); s.Apply(RunnerAction.Right);
        Assert.AreEqual(2, s.Motor.Lane);
    }

    [Test]
    public void A_quick_zigzag_collects_every_coin_even_at_top_speed(
        [Values(13.0, 25.0, 38.0)] double speed, [Values(0.25, 0.08)] double lead)
    {
        var c = Flat(speed);
        double dz = Math.Max(c.coins.spacing, speed * c.motion.weaveGap);
        var lanes = new[] { 1, 0, 1, 2, 1, 0, 1, 2, 1 }; // middle, left, middle, right, middle, ...
        var coins = lanes.Select((l, j) => new Item { i = j, z = 60 + j * dz, lane = l }).ToArray();
        var s = Track(c, new Row[0], coins);
        int next = 0;
        for (int i = 0; i < 60 * 30 && s.Motor.Z < coins[coins.Length - 1].z + 5; i++)
        {
            // the player swipes toward each coin `lead` seconds before reaching it
            while (next < coins.Length && s.Motor.Z + speed * lead >= coins[next].z)
            {
                int want = coins[next].lane;
                while (s.Motor.Lane != want) s.Apply(want < s.Motor.Lane ? RunnerAction.Left : RunnerAction.Right);
                next++;
            }
            s.Step(); s.Events.Clear();
        }
        var rep = s.BuildReport();
        Assert.AreEqual(coins.Length, rep.coins.Count, "every coin of the zigzag");
        foreach (var p in rep.coins)
        {
            Assert.AreEqual(coins[p.i].lane, p.lane, "logged in the coin's own lane (what the server checks)");
            Assert.AreEqual(Curves.TimeAtDist(coins[p.i].z, c) * 1000, p.tMs, c.validation.timeTolMs);
        }
    }

    [Test]
    public void The_generated_weaves_can_be_collected_by_a_quick_player()
    {
        int weaves = 0;
        for (int seed = 1; seed < 60 && weaves < 6; seed++)
        {
            var c = GameConfig.Default();
            var lv = new Level(seed, c).Ensure(Curves.DistAt(120, c));
            for (int i = 0; i + 4 < lv.Coins.Count; i++)
            {
                var five = lv.Coins.Skip(i).Take(5).ToArray();
                if (!Motion.Weaves.Any(p => p.Select((l, k) => five[k].lane == l).All(x => x))) continue;
                double gap = Curves.TimeAtDist(five[1].z, c) - Curves.TimeAtDist(five[0].z, c);
                if (gap < c.motion.weaveGap - 0.01) continue;
                Assert.GreaterOrEqual(gap, 0.3, "each weave coin leaves time to swipe");
                weaves++;
                i += 4;
            }
        }
        Assert.Greater(weaves, 3);
    }

    [Test]
    public void Moving_vehicles_are_exactly_at_their_meeting_point_when_the_runner_gets_there()
    {
        var c = GameConfig.Default();
        var s = new RunSession(5, c);
        s.Level.Ensure(Curves.DistAt(300, c));
        int moving = 0;
        foreach (var row in s.Level.Rows.Where(r => r.Moving))
            for (int l = 0; l < 3; l++)
            {
                double u = row.Speed(l);
                if (u == 0) continue;
                moving++;
                double tm = Curves.TimeAtDist(row.z, c);
                Assert.AreEqual(row.z, s.WorldNear(row, l, tm), 1e-9);
                Assert.AreEqual(row.z + u * 2, s.WorldNear(row, l, tm - 2), 1e-9, u > 0 ? "a tram comes toward you" : "a truck drives away");
                Assert.AreEqual(u > 0 ? Obstacle.Train : Obstacle.Truck, row[l]);
            }
        Assert.Greater(moving, 10);
    }

    [Test]
    public void The_jetpack_lands_on_clear_road_and_catches_the_shawarma_at_the_end_of_the_trail()
    {
        int flights = 0;
        for (int seed = 1; seed < 400 && flights < 4; seed++)
        {
            var c = GameConfig.Default();
            var s = new RunSession(seed, c);
            s.Begin();
            var bot = new Autopilot();
            double landedAt = -1, flightEnd = -1, landFloor = -1;
            bool caught = false;
            for (int i = 0; i < 60 * 240 && !s.Ended; i++)
            {
                s.Apply(bot.Decide(s));
                s.Step();
                foreach (var e in s.Events)
                {
                    if (e.Kind == RunEventKind.PowerUp && e.Power == PowerKind.Jetpack && flightEnd < 0) flightEnd = s.Motor.RunTime + c.powerups.jetpackS;
                    if (e.Kind == RunEventKind.Shawarma && flightEnd > 0 && s.Level.Shawarmas[e.Index].sky)
                    {
                        caught = true;
                        Assert.AreEqual(flightEnd - 0.4, s.Motor.RunTime, 0.1, "it waits right at the end of the flight");
                    }
                }
                s.Events.Clear();
                if (flightEnd > 0 && landedAt < 0 && s.Motor.RunTime > flightEnd && !s.Motor.Airborne) { landedAt = s.Motor.RunTime; landFloor = s.Motor.Floor; }
                if (landedAt > 0 && s.Motor.RunTime > landedAt + 2.0) break;
            }
            if (flightEnd < 0 || s.Motor.RunTime < flightEnd) continue; // no jetpack on this seed (or crashed before it)
            flights++;
            Assert.IsTrue(caught, $"seed {seed}: the shawarma at the end of the sky trail");
            Assert.Greater(landedAt, 0, $"seed {seed}: landed");
            Assert.IsFalse(s.Ended, $"seed {seed}: no crash in the 2 s after landing (clear road)");
            Assert.AreEqual(0, landFloor, 1e-9, $"seed {seed}: landed on the road, not on a vehicle");
            CollectionAssert.IsEmpty(PowerUpTests.ServerReasons(s, s.BuildReport()), $"seed {seed}");
        }
        Assert.GreaterOrEqual(flights, 3);
    }

    [Test]
    public void The_bot_plays_v4_runs_the_server_accepts([Values(3, 17, 256, 4096)] int seed)
    {
        var c = GameConfig.Default();
        var s = new RunSession(seed, c);
        s.Begin();
        var bot = new Autopilot();
        for (int i = 0; i < 60 * 150 && !s.Ended; i++) { s.Apply(bot.Decide(s)); s.Step(); s.Events.Clear(); }
        Assert.Greater(s.Motor.RunTime, 20, "the bot gets past the first moving vehicles");
        CollectionAssert.IsEmpty(PowerUpTests.ServerReasons(s, s.BuildReport()));
    }
}
