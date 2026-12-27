// Runner core rules from apps/game-unity/README.md step 2.
using System;
using DotBoard.Runner;
using DotBoard.Sim;
using NUnit.Framework;

public class RunnerMotorTests
{
    static RunnerMotor Started(GameConfig c = null)
    {
        var m = new RunnerMotor(c ?? new GameConfig());
        m.Begin();
        return m;
    }

    static void Steps(RunnerMotor m, int n) { for (int i = 0; i < n; i++) m.Step(); }

    [Test]
    public void Z_is_DistAt_of_run_time_not_a_speed_sum()
    {
        var c = new GameConfig();
        var m = Started(c);
        for (int i = 1; i <= 60 * 180; i++)
        {
            m.Step();
            Assert.AreEqual(Curves.DistAt(i / 60.0, c), m.Z, 0.0, "step " + i);
        }
        Assert.AreEqual(180.0, m.RunTime, 1e-12);
        Assert.AreEqual(180000, m.RunTimeMs);
    }

    [Test]
    public void Starts_in_the_middle_lane_at_x_0()
    {
        var m = Started();
        Assert.AreEqual(1, m.Lane);
        Assert.AreEqual(0.0, m.X);
        CollectionAssert.AreEqual(new[] { -2.2, 0.0, 2.2 }, RunnerMotor.LaneX);
    }

    [Test]
    public void Lane_change_takes_0_12_s_with_ease_out()
    {
        var m = Started();
        m.Apply(RunnerAction.Right);
        m.Step();
        double first = m.X;                 // 1/60 s in, more than linear share (ease-out)
        Assert.Greater(first, 2.2 * (1.0 / 60 / 0.12));
        Steps(m, 5);                        // 0.1 s: not there yet
        Assert.Less(m.X, 2.2);
        Steps(m, 2);                        // 8 steps = 0.133 s >= 0.12 s
        Assert.AreEqual(2.2, m.X, 1e-12);
        Assert.AreEqual(2, m.Lane);
    }

    [Test]
    public void Lane_x_never_overshoots_and_rises_monotonically()
    {
        var m = Started();
        m.Apply(RunnerAction.Left);
        double last = 0;
        for (int i = 0; i < 10; i++)
        {
            m.Step();
            Assert.LessOrEqual(m.X, last);
            Assert.GreaterOrEqual(m.X, -2.2 - 1e-12);
            last = m.X;
        }
    }

    [Test]
    public void Cannot_leave_the_track()
    {
        var m = Started();
        m.Apply(RunnerAction.Left); m.Apply(RunnerAction.Left); m.Apply(RunnerAction.Left);
        Steps(m, 20);
        Assert.AreEqual(0, m.Lane);
        Assert.AreEqual(-2.2, m.X, 1e-12);
    }

    [Test]
    public void Double_swipe_chains_to_the_far_lane()
    {
        var m = Started();
        m.Apply(RunnerAction.Left);
        Steps(m, 3);
        m.Apply(RunnerAction.Right); m.Apply(RunnerAction.Right);
        Steps(m, 8);
        Assert.AreEqual(2, m.Lane);
        Assert.AreEqual(2.2, m.X, 1e-12);
    }

    [Test]
    public void Jump_peaks_at_1_5_m_and_lands()
    {
        var m = Started();
        m.Apply(RunnerAction.Jump);
        double peak = 0; int air = 0;
        do { m.Step(); air++; peak = Math.Max(peak, m.Y); } while (m.Airborne && air < 200);
        Assert.AreEqual(1.5, peak, 0.005);
        Assert.LessOrEqual(peak, 1.5 + 1e-12);
        Assert.AreEqual(RunnerMotor.JumpTime, air / 60.0, 1.0 / 60 + 1e-9);
        Assert.AreEqual(0.0, m.Y);
    }

    [Test]
    public void No_double_jump()
    {
        var m = Started();
        m.Apply(RunnerAction.Jump);
        Steps(m, 10);
        double y = m.Y;
        m.Apply(RunnerAction.Jump);
        m.Step();
        Assert.Greater(m.Y, y);            // still rising on the first jump's arc, not reset
        Steps(m, 60);
        Assert.IsFalse(m.Airborne);
    }

    [Test]
    public void Roll_lasts_0_7_s()
    {
        var m = Started();
        m.Apply(RunnerAction.Roll);
        Steps(m, 41);
        Assert.IsTrue(m.Rolling, "still rolling at 41/60 s");
        m.Step();
        Assert.IsFalse(m.Rolling, "done at 42/60 s = 0.7 s");
    }

    [Test]
    public void Jump_cancels_roll()
    {
        var m = Started();
        m.Apply(RunnerAction.Roll);
        Steps(m, 10);
        m.Apply(RunnerAction.Jump);
        m.Step();
        Assert.IsFalse(m.Rolling);
        Assert.IsTrue(m.Airborne);
    }

    [Test]
    public void Roll_in_the_air_slams_down_then_rolls()
    {
        var m = Started();
        m.Apply(RunnerAction.Jump);
        Steps(m, 15);
        m.Apply(RunnerAction.Roll);
        int n = 0;
        while (m.Airborne && n < 60) { m.Step(); n++; }
        Assert.Less(n, 10, "fast drop, well before the normal landing");
        Assert.IsTrue(m.Rolling);
    }

    [Test]
    public void Nothing_moves_before_Begin_or_after_Stop()
    {
        var m = new RunnerMotor(new GameConfig());
        m.Apply(RunnerAction.Right); m.Step();
        Assert.AreEqual(0, m.Steps);
        Assert.AreEqual(1, m.Lane);

        m.Begin(); Steps(m, 30); m.Stop();
        double z = m.Z; m.Step();
        Assert.AreEqual(z, m.Z);
    }

    [Test]
    public void Same_inputs_give_the_same_path()
    {
        RunnerState Run()
        {
            var m = Started();
            for (int i = 0; i < 600; i++)
            {
                if (i % 37 == 0) m.Apply(RunnerAction.Left);
                if (i % 53 == 0) m.Apply(RunnerAction.Right);
                if (i % 71 == 0) m.Apply(RunnerAction.Jump);
                if (i % 89 == 0) m.Apply(RunnerAction.Roll);
                m.Step();
            }
            return m.State;
        }
        var a = Run(); var b = Run();
        Assert.AreEqual(a.X, b.X); Assert.AreEqual(a.Y, b.Y); Assert.AreEqual(a.Z, b.Z);
        Assert.AreEqual(a.Lane, b.Lane); Assert.AreEqual(a.Rolling, b.Rolling);
    }
}
