// Runner core: lanes, jump, roll and forward motion, stepped at a fixed 1/60 s.
// Pure C# (no UnityEngine) so it is deterministic and unit-testable outside the editor.
//
// Forward position is ALWAYS Curves.DistAt(runTime), never a per-frame sum of speed,
// so the client's track matches the server's for the same seed + config.
// runTime = Steps / 60 exactly (integer step counter, no float drift).
using System;
using DotBoard.Sim;

namespace DotBoard.Runner
{
    public enum RunnerAction : byte { None = 0, Left, Right, Jump, Roll }

    /// <summary>Snapshot of the runner after a fixed step (used for render interpolation).</summary>
    public struct RunnerState
    {
        public double Time;     // seconds since run start
        public double Z;        // metres along the track = Curves.DistAt(Time)
        public double X;        // lateral position, metres
        public double Y;        // feet height above the track, metres
        public bool Airborne;
        public bool Rolling;
        public int Lane;        // lane the runner is heading to (0, 1, 2)

        public static RunnerState Lerp(in RunnerState a, in RunnerState b, double k)
        {
            var s = b; // discrete flags follow the newer state
            s.Time = a.Time + (b.Time - a.Time) * k;
            s.Z = a.Z + (b.Z - a.Z) * k;
            s.X = a.X + (b.X - a.X) * k;
            s.Y = a.Y + (b.Y - a.Y) * k;
            return s;
        }
    }

    public sealed class RunnerMotor
    {
        public const int StepsPerSecond = 60;
        public const double FixedDt = 1.0 / StepsPerSecond;

        public static readonly double[] LaneX = { -2.2, 0.0, 2.2 };
        public const double LaneChangeTime = 0.12; // s, ease-out
        public const double JumpHeight = 1.5;      // m, apex
        public const double JumpTime = 0.65;       // s, take-off to landing
        public const double RollTime = 0.7;        // s
        public const double SlamSpeed = 18.0;      // m/s, roll pressed mid-air drops you fast

        // Analytic jump: y(t) = v0 t - g t^2 / 2, apex exactly JumpHeight at JumpTime / 2.
        static readonly double JumpV0 = 4 * JumpHeight / JumpTime;
        static readonly double Gravity = 8 * JumpHeight / (JumpTime * JumpTime);

        readonly GameConfig cfg;

        public long Steps { get; private set; }
        public bool Running { get; private set; }
        public double RunTime => Steps / (double)StepsPerSecond;
        public int RunTimeMs => (int)Math.Round(Steps * 1000.0 / StepsPerSecond);

        public double Z { get; private set; }
        public double X { get; private set; }
        public double Y { get; private set; }
        public int Lane { get; private set; } = 1;
        public bool Airborne { get; private set; }
        public bool Rolling { get; private set; }
        public double Speed => Curves.SpeedAt(RunTime, cfg);

        // When each move last started (run seconds; -1 = never). Used for near-miss detection.
        public int PreviousLane { get; private set; } = 1;
        public double LastLaneChangeAt { get; private set; } = -1;
        public double LastJumpAt { get; private set; } = -1;
        public double LastRollAt { get; private set; } = -1;

        /// <summary>Lane whose centre is nearest the runner right now (what collisions and pickups use).</summary>
        public int LaneAtX => X < (LaneX[0] + LaneX[1]) / 2 ? 0 : X > (LaneX[1] + LaneX[2]) / 2 ? 2 : 1;

        // lane change
        double laneFromX, laneT = LaneChangeTime;
        // jump
        double jumpT;
        bool slamming, rollOnLand;
        // roll
        double rollLeft;

        public RunnerMotor(GameConfig config) { cfg = config ?? throw new ArgumentNullException(nameof(config)); Reset(); }

        public void Reset()
        {
            Steps = 0; Running = false;
            Lane = 1; X = LaneX[1]; laneFromX = X; laneT = LaneChangeTime;
            Y = 0; Airborne = false; jumpT = 0; slamming = false; rollOnLand = false;
            Rolling = false; rollLeft = 0;
            PreviousLane = 1; LastLaneChangeAt = LastJumpAt = LastRollAt = -1;
            Z = Curves.DistAt(0, cfg);
        }

        public void Begin() { Reset(); Running = true; }

        /// <summary>Freeze in place (crash, pause). Step() does nothing until Begin().</summary>
        public void Stop() { Running = false; }
        /// <summary>Carry on after a crash (admin revive): same place, same speed, same run time.</summary>
        public void Resume() { Running = true; }

        /// <summary>Apply one player action. Call before Step() for the step it belongs to.
        /// Returns false when the action did nothing (edge of the track, double jump, not running).</summary>
        public bool Apply(RunnerAction a)
        {
            if (!Running) return false;
            switch (a)
            {
                case RunnerAction.Left: return ChangeLane(-1);
                case RunnerAction.Right: return ChangeLane(+1);
                case RunnerAction.Jump:
                    if (Airborne) return false;    // no double jump
                    Rolling = false; rollLeft = 0; // jump cancels a roll
                    Airborne = true; jumpT = 0; slamming = false; rollOnLand = false;
                    LastJumpAt = RunTime;
                    return true;
                case RunnerAction.Roll:
                    if (Airborne) { if (slamming) return false; slamming = true; rollOnLand = true; LastRollAt = RunTime; return true; }
                    Rolling = true; rollLeft = RollTime; // rolling again restarts the timer
                    LastRollAt = RunTime;
                    return true;
            }
            return false;
        }

        bool ChangeLane(int dir)
        {
            int target = Lane + dir;
            if (target < 0 || target > 2) return false; // edge of the track
            PreviousLane = LaneAtX;
            Lane = target;
            laneFromX = X;   // retarget from where we are, so quick double swipes chain smoothly
            laneT = 0;
            LastLaneChangeAt = RunTime;
            return true;
        }

        /// <summary>Advance exactly one fixed step (1/60 s).</summary>
        public void Step()
        {
            if (!Running) return;
            Steps++;
            Z = Curves.DistAt(RunTime, cfg);

            // lateral: cubic ease-out over LaneChangeTime
            if (laneT < LaneChangeTime)
            {
                laneT = Math.Min(LaneChangeTime, laneT + FixedDt);
                double p = laneT / LaneChangeTime, e = 1 - (1 - p) * (1 - p) * (1 - p);
                X = laneFromX + (LaneX[Lane] - laneFromX) * e;
            }
            else X = LaneX[Lane];

            // vertical
            if (Airborne)
            {
                if (slamming) Y -= SlamSpeed * FixedDt;
                else { jumpT += FixedDt; Y = JumpV0 * jumpT - 0.5 * Gravity * jumpT * jumpT; }
                if (Y <= 0)
                {
                    Y = 0; Airborne = false; slamming = false;
                    if (rollOnLand) { rollOnLand = false; Rolling = true; rollLeft = RollTime; }
                }
            }
            else if (Rolling)
            {
                rollLeft -= FixedDt;
                if (rollLeft <= 1e-9) { Rolling = false; rollLeft = 0; }
            }
        }

        public RunnerState State => new RunnerState
        {
            Time = RunTime, Z = Z, X = X, Y = Y, Airborne = Airborne, Rolling = Rolling, Lane = Lane,
        };
    }
}
