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
        public bool Flying;     // jetpack
        public double Floor;    // height of what is under the runner (road 0, ramp, roof)
        public int Lane;        // lane the runner is heading to (0, 1, 2)

        public static RunnerState Lerp(in RunnerState a, in RunnerState b, double k)
        {
            var s = b; // discrete flags follow the newer state
            s.Time = a.Time + (b.Time - a.Time) * k;
            s.Z = a.Z + (b.Z - a.Z) * k;
            s.X = a.X + (b.X - a.X) * k;
            s.Y = a.Y + (b.Y - a.Y) * k;
            s.Floor = a.Floor + (b.Floor - a.Floor) * k;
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
        public const double JumpBuffer = 0.15;     // s: a jump pressed this long before landing happens on landing
        public const double CoyoteTime = 0.1;      // s: a jump still works this long after running off an edge

        // Spring shoes: a much higher, slightly longer jump (clears bar signs, reaches truck and tram roofs).
        public const double HighJumpHeight = 3.9;  // m, apex
        public const double HighJumpTime = 1.0;    // s
        // Jetpack: cruise height above every obstacle, how fast it climbs there
        public const double FlyHeight = 5.5;       // m
        public const double FlyRise = 5.0;         // 1/s, exponential approach to FlyHeight

        // Analytic jump: y(t) = base + v0 t - g t^2 / 2, apex exactly JumpHeight at JumpTime / 2.
        static readonly double JumpV0 = 4 * JumpHeight / JumpTime;
        static readonly double Gravity = 8 * JumpHeight / (JumpTime * JumpTime);
        static readonly double HighV0 = 4 * HighJumpHeight / HighJumpTime;
        static readonly double HighGravity = 8 * HighJumpHeight / (HighJumpTime * HighJumpTime);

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

        /// <summary>Jetpack flight: cruising at FlyHeight, no jumps or rolls.</summary>
        public bool Flying { get; private set; }
        /// <summary>Spring shoes on: the next jumps are high jumps.</summary>
        public bool HighJump { get; set; }
        /// <summary>The current (or last) jump was a high jump.</summary>
        public bool InHighJump { get; private set; }
        /// <summary>Height of what is under the runner after the last step (road 0, ramp, truck / tram roof).</summary>
        public double Floor { get; private set; }
        /// <summary>Tells the motor the floor height at (z, lane, feet height). Null = flat road (Floor 0).
        /// RunSession supplies ramps and roofs from the level.</summary>
        public Func<double, int, double, double> FloorProbe;

        // When each move last started (run seconds; -1 = never). Used for near-miss detection.
        public int PreviousLane { get; private set; } = 1;
        public double LastLaneChangeAt { get; private set; } = -1;
        public double LastJumpAt { get; private set; } = -1;
        public double LastRollAt { get; private set; } = -1;
        /// <summary>Climbs onto a roof or ledge (run seconds of the last one; -1 = never).</summary>
        public double LastClimbAt { get; private set; } = -1;
        /// <summary>How far the last climb lifted the runner (m): the view eases it in instead of popping.</summary>
        public double LastClimbRise { get; private set; }
        /// <summary>Bounced off the side of something (run seconds; -1 = never).</summary>
        public double LastBounceAt { get; private set; } = -1;

        /// <summary>Lane whose centre is nearest the runner right now (what collisions and pickups use).</summary>
        public int LaneAtX => X < (LaneX[0] + LaneX[1]) / 2 ? 0 : X > (LaneX[1] + LaneX[2]) / 2 ? 2 : 1;

        // lane change
        double laneFromX, laneT = LaneChangeTime;
        // jump / fall: y = jumpBase + v0 t - g t^2 / 2
        double jumpT, jumpBase, jumpV0, jumpG;
        bool slamming, rollOnLand;
        double jumpBufferedUntil = -1, coyoteUntil = -1;
        // roll
        double rollLeft;

        public RunnerMotor(GameConfig config) { cfg = config ?? throw new ArgumentNullException(nameof(config)); Reset(); }

        public void Reset()
        {
            Steps = 0; Running = false;
            Lane = 1; X = LaneX[1]; laneFromX = X; laneT = LaneChangeTime;
            Y = 0; Airborne = false; jumpT = 0; slamming = false; rollOnLand = false;
            jumpBase = 0; jumpV0 = JumpV0; jumpG = Gravity;
            Flying = false; HighJump = false; InHighJump = false; Floor = 0;
            Rolling = false; rollLeft = 0;
            PreviousLane = 1; LastLaneChangeAt = LastJumpAt = LastRollAt = LastClimbAt = LastBounceAt = -1; LastClimbRise = 0;
            jumpBufferedUntil = coyoteUntil = -1;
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
                    if (Flying) return false;
                    if (Airborne)
                    {
                        // just ran off an edge: still counts as a jump from it
                        if (RunTime <= coyoteUntil && jumpV0 == 0 && !slamming) { StartJump(); return true; }
                        jumpBufferedUntil = RunTime + JumpBuffer; // pressed a little early: jump the moment we land
                        return false;
                    }
                    StartJump();
                    return true;
                case RunnerAction.Roll:
                    if (Flying) return false;
                    if (Airborne) { if (slamming) return false; slamming = true; rollOnLand = true; LastRollAt = RunTime; return true; }
                    Rolling = true; rollLeft = RollTime; // rolling again restarts the timer
                    LastRollAt = RunTime;
                    return true;
            }
            return false;
        }

        void StartJump()
        {
            Rolling = false; rollLeft = 0;        // jump cancels a roll
            Airborne = true; jumpT = 0; slamming = false; rollOnLand = false;
            InHighJump = HighJump;
            jumpBase = Y; jumpV0 = HighJump ? HighV0 : JumpV0; jumpG = HighJump ? HighGravity : Gravity;
            LastJumpAt = RunTime;
            jumpBufferedUntil = coyoteUntil = -1;
        }

        /// <summary>Pull up onto a roof or ledge whose top is a little above the feet (a late jump that
        /// only just reaches it, or the step from a truck's cab up to its cargo box). Lands on it.</summary>
        public void ClimbTo(double top)
        {
            if (top <= Y) return;
            LastClimbRise = top - Y;
            Y = top; Floor = top;
            Airborne = false; slamming = false; InHighJump = false; rollOnLand = false;
            LastClimbAt = RunTime;
        }

        /// <summary>Ran into the side of something while changing lane: bounce back to the lane we came from.</summary>
        public void BounceBack(int toLane)
        {
            if (toLane < 0 || toLane > 2) return;
            PreviousLane = Lane;
            Lane = toLane;
            laneFromX = X;
            laneT = 0;
            LastBounceAt = RunTime;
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

        /// <summary>Jetpack on: climb to FlyHeight and cruise (cancels a roll or a jump).</summary>
        public void StartFlight()
        {
            Flying = true; Airborne = true; Rolling = false; rollLeft = 0; slamming = false; rollOnLand = false; InHighJump = false;
        }

        /// <summary>Jetpack empty: glide down (gentler than a fall) and land on whatever is below.</summary>
        public void EndFlight()
        {
            if (!Flying) return;
            Flying = false; Airborne = true; jumpT = 0; jumpBase = Y; jumpV0 = 0; jumpG = Gravity * 0.55;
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

            // what is under the runner here (road, ramp, roof)
            Floor = FloorProbe != null ? FloorProbe(Z, LaneAtX, Y) : 0;

            // vertical
            if (Flying)
            {
                Y += (FlyHeight - Y) * (1 - Math.Exp(-FlyRise * FixedDt));
            }
            else if (Airborne)
            {
                if (slamming) Y -= SlamSpeed * FixedDt;
                else { jumpT += FixedDt; Y = jumpBase + jumpV0 * jumpT - 0.5 * jumpG * jumpT * jumpT; }
                if (Y <= Floor)
                {
                    Y = Floor; Airborne = false; slamming = false; InHighJump = false;
                    if (rollOnLand) { rollOnLand = false; Rolling = true; rollLeft = RollTime; }
                    else if (jumpBufferedUntil >= RunTime) StartJump(); // pressed just before landing
                }
            }
            else
            {
                if (Floor > Y) Y = Floor;          // running up a ramp (or stepping onto a roof)
                else if (Floor < Y - 1e-9)          // ran off a roof or a ramp side: fall
                {
                    Airborne = true; jumpT = 0; jumpBase = Y; jumpV0 = 0; jumpG = Gravity; slamming = false;
                    coyoteUntil = RunTime + CoyoteTime;
                }
                if (Rolling)
                {
                    rollLeft -= FixedDt;
                    if (rollLeft <= 1e-9) { Rolling = false; rollLeft = 0; }
                }
            }
        }

        public RunnerState State => new RunnerState
        {
            Time = RunTime, Z = Z, X = X, Y = Y, Airborne = Airborne, Rolling = Rolling, Flying = Flying, Floor = Floor, Lane = Lane,
        };
    }
}
