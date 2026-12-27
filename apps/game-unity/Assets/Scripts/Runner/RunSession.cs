// One run: motor + level + collision and pickup rules + the pickup log sent to the server.
// Pure C# (no UnityEngine), stepped at exactly 1/60 s, so it is deterministic and testable.
//
// Rules (apps/game-unity/README.md step 4):
//   Low barrier hit while not airborne  -> crash
//   Bar sign hit while not rolling      -> crash
//   Any truck hit                       -> crash
//   Coin / shawarma crossed in your lane -> picked up, logged as {i, tMs, lane}
// "Your lane" = the lane whose centre is nearest the runner (LaneAtX).
// Checks are swept from the previous step's Z to this step's Z, so nothing is skipped at speed.
using System;
using System.Collections.Generic;
using DotBoard.Sim;

namespace DotBoard.Runner
{
    public enum CrashKind : byte { None = 0, Low, Bar, Truck, TimeUp }

    public enum RunEventKind : byte { Coin, Shawarma, Crash, NearMiss, Jump, Roll, LaneChange, EdgeBump }

    public struct RunEvent
    {
        public RunEventKind Kind;
        public int Index;       // coin / shawarma index, or row index for crash / near miss
        public int Lane;
        public double Z;
        public CrashKind Crash;
    }

    public sealed class RunSession
    {
        public const double RunnerHalfDepth = 0.3;   // m, runner's body front/back
        public const double ThinDepth = 0.4;         // m, low barrier and bar sign thickness
        public const double NearMissWindow = 0.22;   // s: dodge started this late = near miss

        public int Seed { get; }
        public GameConfig Config { get; }
        public Level Level { get; }
        public RunnerMotor Motor { get; }

        public bool Started => Motor.Running || Ended;
        public bool Ended { get; private set; }
        public CrashKind Crash { get; private set; }
        public int CrashRow { get; private set; } = -1;

        public int Shawarmas => shawLog.Count;
        public int Coins => coinLog.Count;
        public int CoinStreak { get; private set; }
        public int NearMisses { get; private set; }

        /// <summary>Events from Apply/Step since the caller last cleared it (call Events.Clear() after reading).</summary>
        public readonly List<RunEvent> Events = new List<RunEvent>(8);

        readonly List<Pickup> shawLog = new List<Pickup>(64);
        readonly List<Pickup> coinLog = new List<Pickup>(512);
        readonly List<bool> coinDone = new List<bool>(1024);
        readonly HashSet<int> nearMissRows = new HashSet<int>();
        int rowCursor, coinCursor, shawCursor;
        double prevZ;
        double graceUntil = -1; // run seconds: obstacles cannot hit before this (after a revive)

        public RunSession(int seed, GameConfig config)
        {
            Seed = seed;
            Config = config ?? new GameConfig();
            Level = new Level(seed, Config);
            Motor = new RunnerMotor(Config);
        }

        public void Begin()
        {
            Motor.Begin();
            prevZ = Motor.Z;
            Level.Ensure(prevZ + TrackWindow.Ahead);
        }

        /// <summary>Player input. Events (Jump, Roll, LaneChange, EdgeBump) go into Events.</summary>
        public void Apply(RunnerAction a)
        {
            if (Ended || !Motor.Running || a == RunnerAction.None) return;
            bool ok = Motor.Apply(a);
            var kind = a switch
            {
                RunnerAction.Jump => RunEventKind.Jump,
                RunnerAction.Roll => RunEventKind.Roll,
                _ => ok ? RunEventKind.LaneChange : RunEventKind.EdgeBump,
            };
            if (ok || kind == RunEventKind.EdgeBump) Events.Add(new RunEvent { Kind = kind, Lane = Motor.Lane, Z = Motor.Z });
        }

        /// <summary>Advance one fixed step and resolve collisions and pickups.</summary>
        public void Step()
        {
            if (Ended || !Motor.Running) return;
            prevZ = Motor.Z;
            Motor.Step();
            double z = Motor.Z;
            Level.Ensure(z + TrackWindow.Ahead);

            int lane = Motor.LaneAtX;
            CheckRows(z, lane);
            if (Ended) return;
            CheckPickups(z, lane);

            if (Motor.RunTimeMs >= Config.validation.maxRunMs - 1000) End(CrashKind.TimeUp, -1); // stay under the server's limit
        }

        void CheckRows(double z, int lane)
        {
            var rows = Level.Rows;
            double truckLen = Config.density.truckLen;
            double from = prevZ - RunnerHalfDepth, to = z + RunnerHalfDepth;

            // rows fully behind us can never be hit again
            while (rowCursor < rows.Count && rows[rowCursor].z + truckLen < from) rowCursor++;

            for (int i = rowCursor; i < rows.Count && rows[i].z <= to; i++)
            {
                var row = rows[i];
                for (int l = 0; l < 3; l++)
                {
                    var o = row[l];
                    if (o == Obstacle.None) continue;
                    double end = row.z + (o == Obstacle.Truck ? truckLen : ThinDepth);
                    if (end < from) continue; // already passed this one

                    if (l == lane)
                    {
                        bool hit = o == Obstacle.Truck || (o == Obstacle.Low && !Motor.Airborne) || (o == Obstacle.Bar && !Motor.Rolling);
                        if (hit && Motor.RunTime < graceUntil) continue; // revived: pass through
                        if (hit) { End(o == Obstacle.Low ? CrashKind.Low : o == Obstacle.Bar ? CrashKind.Bar : CrashKind.Truck, i); return; }
                        if (IsLateClear(o)) NearMiss(i, l, row.z);
                    }
                    else if (l == Motor.PreviousLane && RecentlyLeft()) NearMiss(i, l, row.z);
                }
            }
        }

        bool RecentlyLeft() => Motor.LastLaneChangeAt >= 0 && Motor.RunTime - Motor.LastLaneChangeAt <= NearMissWindow;

        bool IsLateClear(Obstacle o)
        {
            double t = Motor.RunTime;
            if (o == Obstacle.Low) return Motor.LastJumpAt >= 0 && t - Motor.LastJumpAt <= NearMissWindow;
            if (o == Obstacle.Bar) return Motor.LastRollAt >= 0 && t - Motor.LastRollAt <= NearMissWindow;
            return false;
        }

        void NearMiss(int row, int lane, double z)
        {
            if (!nearMissRows.Add(row)) return; // once per row
            NearMisses++;
            Events.Add(new RunEvent { Kind = RunEventKind.NearMiss, Index = row, Lane = lane, Z = z });
        }

        void CheckPickups(double z, int lane)
        {
            double reach = z + RunnerHalfDepth;
            int tMs = Motor.RunTimeMs;

            // Shawarmas are sorted by z.
            var shaw = Level.Shawarmas;
            while (shawCursor < shaw.Count && shaw[shawCursor].z <= reach)
            {
                var it = shaw[shawCursor++];
                if (it.lane != lane) continue;
                shawLog.Add(new Pickup { i = it.i, tMs = tMs, lane = it.lane });
                Events.Add(new RunEvent { Kind = RunEventKind.Shawarma, Index = it.i, Lane = it.lane, Z = it.z });
            }

            // Coins of neighbouring rows can be up to ~1 m out of index order, so look a little
            // past the first unresolved coin and resolve each one exactly once.
            var coins = Level.Coins;
            while (coinDone.Count < coins.Count) coinDone.Add(false);
            for (int i = coinCursor; i < coins.Count && coins[i].z <= reach + 2.0; i++)
            {
                if (coinDone[i] || coins[i].z > reach) continue;
                coinDone[i] = true;
                var it = coins[i];
                if (it.lane == lane)
                {
                    coinLog.Add(new Pickup { i = it.i, tMs = tMs, lane = it.lane });
                    CoinStreak++;
                    Events.Add(new RunEvent { Kind = RunEventKind.Coin, Index = it.i, Lane = it.lane, Z = it.z });
                }
                else CoinStreak = 0; // missed a coin: streak (and its rising pitch) starts again
            }
            while (coinCursor < coinDone.Count && coinDone[coinCursor]) coinCursor++;
        }

        void End(CrashKind kind, int row)
        {
            Ended = true;
            Crash = kind;
            CrashRow = row;
            Motor.Stop();
            Events.Add(new RunEvent { Kind = RunEventKind.Crash, Index = row, Lane = Motor.LaneAtX, Z = Motor.Z, Crash = kind });
        }

        /// <summary>Admin revive: undo the crash and carry on from the same spot, with a short
        /// grace time so the obstacle that was hit cannot hit again. Run time did not move while
        /// waiting, so pickups stay in step with the level (the server still validates the run).</summary>
        public bool Revive(double graceSeconds = 1.5)
        {
            if (!Ended || Crash == CrashKind.None || Crash == CrashKind.TimeUp) return false;
            Ended = false;
            Crash = CrashKind.None;
            CrashRow = -1;
            graceUntil = Motor.RunTime + graceSeconds;
            Motor.Resume();
            return true;
        }

        /// <summary>Stop the run without a crash (app paused too long, player quit). Still reportable.</summary>
        public void Abort() { if (!Ended) End(CrashKind.None, -1); }

        /// <summary>What POST /v1/runs/{id}/end gets. Lists are sorted by index (the server requires it).</summary>
        public RunReport BuildReport()
        {
            var r = new RunReport { durationMs = Math.Max(1, Motor.RunTimeMs) };
            r.pickups.AddRange(shawLog);
            r.coins.AddRange(coinLog);
            r.pickups.Sort((a, b) => a.i.CompareTo(b.i));
            r.coins.Sort((a, b) => a.i.CompareTo(b.i));
            return r;
        }
    }
}
