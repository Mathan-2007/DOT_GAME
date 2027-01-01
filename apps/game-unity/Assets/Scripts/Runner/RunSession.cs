// One run: motor + level + collision and pickup rules + the pickup log sent to the server.
// Pure C# (no UnityEngine), stepped at exactly 1/60 s, so it is deterministic and testable.
//
// Rules (apps/game-unity/README.md step 4):
//   Low barrier hit while on the ground            -> crash
//   Bar sign hit while not rolling (below its top)  -> crash
//   Truck / tram body hit below its roof            -> crash (on the roof = riding it)
//   Tram ramp                                       -> run up it onto the roof
//   Coin / shawarma / power-up crossed in your lane -> picked up, logged as {i, tMs, lane}
// Power-ups (config v3+, durations from config.powerups):
//   Jetpack      fly above everything; ground coins are passed over, the sky trail is collected
//   Spring shoes high jumps: over bar signs, onto truck and tram roofs
//   Coin magnet  coins of every lane come to you (the server allows the lane while it is on)
//   Shield       the next crash is absorbed (then a short pass-through)
// "Your lane" = the lane whose centre is nearest the runner (LaneAtX).
// Checks are swept from the previous step's Z to this step's Z, so nothing is skipped at speed.
using System;
using System.Collections.Generic;
using DotBoard.Sim;

namespace DotBoard.Runner
{
    public enum CrashKind : byte { None = 0, Low, Bar, Truck, TimeUp, Train }

    public enum RunEventKind : byte { Coin, Shawarma, Crash, NearMiss, Jump, Roll, LaneChange, EdgeBump, PowerUp, PowerEnd, ShieldSave, AirCoin, Land }

    public struct RunEvent
    {
        public RunEventKind Kind;
        public int Index;       // coin / shawarma / power-up index, or row index for crash / near miss
        public int Lane;
        public double Z;
        public CrashKind Crash;
        public PowerKind Power; // PowerUp / PowerEnd
        public bool Pulled;     // Coin: brought in from another lane by the magnet
    }

    public sealed class RunSession
    {
        public const double RunnerHalfDepth = 0.3;   // m, runner's body front/back
        public const double ThinDepth = 0.4;         // m, low barrier and bar sign thickness
        public const double NearMissWindow = 0.22;   // s: dodge started this late = near miss

        public const double RoofHeight = 3.1;        // m, truck cargo box and tram roof
        public const double StepUp = 0.5;            // m: feet this close below a roof still land on it
        public const double RampSlack = 1.5;         // m: entering a ramp from the side this far below it still climbs it
        public const double LowTop = 0.9;            // m, a low barrier only trips you on the ground
        public const double BarTop = 2.6;            // m, top of a bar sign: a spring-shoe jump clears it
        public const double GraceAfterFlight = 1.2;  // s, pass-through after the jetpack runs out
        public const double GraceAfterShield = 1.0;  // s, pass-through after the shield saved you

        public int Seed { get; }
        public GameConfig Config { get; }
        public Level Level { get; }
        public RunnerMotor Motor { get; }

        public bool Started => Motor.Running || Ended;
        public bool Ended { get; private set; }
        public CrashKind Crash { get; private set; }
        public int CrashRow { get; private set; } = -1;

        public int Shawarmas => shawLog.Count;
        public int Coins => coinLog.Count + airLog.Count;
        public int PowerUps => powerLog.Count;
        public int CoinStreak { get; private set; }
        public int NearMisses { get; private set; }
        public bool ShieldUp { get; private set; }

        /// <summary>Events from Apply/Step since the caller last cleared it (call Events.Clear() after reading).</summary>
        public readonly List<RunEvent> Events = new List<RunEvent>(8);

        readonly List<Pickup> shawLog = new List<Pickup>(64);
        readonly List<Pickup> coinLog = new List<Pickup>(512);
        readonly List<Pickup> powerLog = new List<Pickup>(32);
        readonly List<Pickup> airLog = new List<Pickup>(256);
        readonly List<bool> coinDone = new List<bool>(1024);
        readonly HashSet<int> nearMissRows = new HashSet<int>();
        readonly double[] powerUntil = new double[4]; // run seconds each power-up lasts until (0 = off)
        readonly double[] powerFor = new double[4];   // its full length (for the HUD bar)
        int rowCursor, coinCursor, shawCursor, powerCursor, airCursor;
        double prevZ;
        double graceUntil = -1; // run seconds: obstacles cannot hit before this (revive, shield, landing a flight)

        public RunSession(int seed, GameConfig config)
        {
            Seed = seed;
            Config = config ?? new GameConfig();
            Level = new Level(seed, Config);
            Motor = new RunnerMotor(Config) { FloorProbe = FloorAt };
        }

        public void Begin()
        {
            Motor.Begin();
            prevZ = Motor.Z;
            Level.Ensure(prevZ + TrackWindow.Ahead);
        }

        // ------------------------------------------------------------------ power-ups

        public bool PowerActive(PowerKind k) => powerUntil[(int)k] > Motor.RunTime;
        public bool MagnetOn => PowerActive(PowerKind.Magnet);
        /// <summary>Seconds left on a power-up (0 = off).</summary>
        public double PowerLeft(PowerKind k) => Math.Max(0, powerUntil[(int)k] - Motor.RunTime);
        /// <summary>1 = just picked up, 0 = run out.</summary>
        public double PowerFraction(PowerKind k) => powerFor[(int)k] > 0 ? Math.Min(1, PowerLeft(k) / powerFor[(int)k]) : 0;
        public bool Invulnerable => Motor.RunTime < graceUntil || Motor.Flying;

        void Activate(PowerKind k, int index, int lane, double z)
        {
            double dur = Config.PowerSeconds(k);
            powerUntil[(int)k] = Motor.RunTime + dur;
            powerFor[(int)k] = dur;
            switch (k)
            {
                case PowerKind.Jetpack: Motor.StartFlight(); break;
                case PowerKind.Shoes: Motor.HighJump = true; break;
                case PowerKind.Shield: ShieldUp = true; break;
            }
            Events.Add(new RunEvent { Kind = RunEventKind.PowerUp, Index = index, Lane = lane, Z = z, Power = k });
        }

        void ExpirePowers()
        {
            double t = Motor.RunTime;
            for (int k = 0; k < 4; k++)
            {
                if (powerUntil[k] <= 0 || powerUntil[k] > t) continue;
                powerUntil[k] = 0;
                var kind = (PowerKind)k;
                switch (kind)
                {
                    case PowerKind.Jetpack: Motor.EndFlight(); graceUntil = Math.Max(graceUntil, t + GraceAfterFlight); break;
                    case PowerKind.Shoes: Motor.HighJump = false; break;
                    case PowerKind.Shield: ShieldUp = false; break;
                }
                Events.Add(new RunEvent { Kind = RunEventKind.PowerEnd, Lane = Motor.LaneAtX, Z = Motor.Z, Power = kind });
            }
        }

        // ------------------------------------------------------------------ input + step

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
            bool wasAir = Motor.Airborne;
            Motor.Step();
            double z = Motor.Z;
            Level.Ensure(z + TrackWindow.Ahead);
            ExpirePowers();
            if (wasAir && !Motor.Airborne && Motor.Y > 0.5) Events.Add(new RunEvent { Kind = RunEventKind.Land, Lane = Motor.LaneAtX, Z = z });

            int lane = Motor.LaneAtX;
            CheckRows(z, lane);
            if (Ended) return;
            CheckPickups(z, lane);

            if (Motor.RunTimeMs >= Config.validation.maxRunMs - 1000) End(CrashKind.TimeUp, -1); // stay under the server's limit
        }

        // ------------------------------------------------------------------ ramps and roofs

        /// <summary>Height of what the runner stands on at (z, lane) with feet at y: road 0, a ramp, or a roof
        /// the feet are already at (within StepUp). Below a roof = not on it (CheckRows makes that a crash).</summary>
        public double FloorAt(double z, int lane, double y)
        {
            var rows = Level.Rows;
            double f = 0;
            for (int i = rowCursor; i < rows.Count && rows[i].z <= z; i++)
            {
                var row = rows[i];
                var o = row[lane];
                if (o == Obstacle.Truck)
                {
                    if (z <= row.z + Config.density.truckLen && y >= RoofHeight - StepUp) f = Math.Max(f, RoofHeight);
                }
                else if (o == Obstacle.Train && Config.trains != null)
                {
                    double rampEnd = row.z + Config.trains.rampLen, end = rampEnd + Config.trains.len;
                    if (z <= rampEnd)
                    {
                        double h = RampHeight(row.z, z);
                        if (y >= h - RampSlack) f = Math.Max(f, h);
                    }
                    else if (z <= end && y >= RoofHeight - StepUp) f = Math.Max(f, RoofHeight);
                }
            }
            return f;
        }

        double RampHeight(double rowZ, double z) => RoofHeight * Math.Max(0, Math.Min(1, (z - rowZ) / Config.trains.rampLen));

        // ------------------------------------------------------------------ collisions

        void CheckRows(double z, int lane)
        {
            var rows = Level.Rows;
            double longest = Config.LongestObstacle;
            double from = prevZ - RunnerHalfDepth, to = z + RunnerHalfDepth;
            double y = Motor.Y;

            // rows fully behind us can never be hit again
            while (rowCursor < rows.Count && rows[rowCursor].z + longest < from) rowCursor++;

            for (int i = rowCursor; i < rows.Count && rows[i].z <= to; i++)
            {
                var row = rows[i];
                for (int l = 0; l < 3; l++)
                {
                    var o = row[l];
                    if (o == Obstacle.None) continue;
                    double end = row.z + Config.ObstacleLength(o);
                    if (end < from) continue; // already passed this one

                    if (l == lane)
                    {
                        bool hit = o switch
                        {
                            Obstacle.Truck => y < RoofHeight - StepUp,
                            Obstacle.Train => TrainHit(row.z, z, y),
                            Obstacle.Low => !Motor.Airborne && y < LowTop,
                            _ => !Motor.Rolling && y < BarTop,
                        };
                        if (hit && Invulnerable)
                        {
                            // passing through in a grace time: it lasts until we are out of this obstacle
                            if (!Motor.Flying) graceUntil = Math.Max(graceUntil, Motor.RunTime + 2 * RunnerMotor.FixedDt);
                            continue;
                        }
                        if (hit && ShieldUp)
                        {
                            ShieldUp = false;
                            powerUntil[(int)PowerKind.Shield] = 0;
                            graceUntil = Motor.RunTime + GraceAfterShield;
                            Events.Add(new RunEvent { Kind = RunEventKind.ShieldSave, Index = i, Lane = l, Z = row.z, Power = PowerKind.Shield });
                            continue;
                        }
                        if (hit)
                        {
                            var kind = o == Obstacle.Low ? CrashKind.Low : o == Obstacle.Bar ? CrashKind.Bar : o == Obstacle.Train ? CrashKind.Train : CrashKind.Truck;
                            End(kind, i);
                            return;
                        }
                        if (IsLateClear(o)) NearMiss(i, l, row.z);
                    }
                    else if (l == Motor.PreviousLane && RecentlyLeft()) NearMiss(i, l, row.z);
                }
            }
        }

        bool TrainHit(double rowZ, double z, double y)
        {
            var tr = Config.trains;
            if (tr == null) return y < RoofHeight - StepUp;
            double front = z + RunnerHalfDepth; // the body's face meets the runner's front
            if (front <= rowZ + tr.rampLen) return y < RampHeight(rowZ, z) - RampSlack; // ramp: only its side can hit
            return y < RoofHeight - StepUp;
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

        // ------------------------------------------------------------------ pickups

        void CheckPickups(double z, int lane)
        {
            double reach = z + RunnerHalfDepth;
            int tMs = Motor.RunTimeMs;
            bool flying = Motor.Flying;

            // Shawarmas are sorted by z. Caught in your lane at any height (a flight pulls them up to you).
            var shaw = Level.Shawarmas;
            while (shawCursor < shaw.Count && shaw[shawCursor].z <= reach)
            {
                var it = shaw[shawCursor++];
                if (it.lane != lane) continue;
                shawLog.Add(new Pickup { i = it.i, tMs = tMs, lane = it.lane });
                Events.Add(new RunEvent { Kind = RunEventKind.Shawarma, Index = it.i, Lane = it.lane, Z = it.z });
            }

            // Power-ups: sorted by z, in your lane.
            var pw = Level.Powers;
            while (powerCursor < pw.Count && pw[powerCursor].z <= reach)
            {
                var it = pw[powerCursor++];
                if (it.lane != lane) continue;
                powerLog.Add(new Pickup { i = it.i, tMs = tMs, lane = it.lane });
                Activate(it.kind, it.i, it.lane, it.z);
            }

            bool magnet = MagnetOn;

            // Coins of neighbouring rows can be up to ~1 m out of index order, so look a little
            // past the first unresolved coin and resolve each one exactly once.
            var coins = Level.Coins;
            while (coinDone.Count < coins.Count) coinDone.Add(false);
            for (int i = coinCursor; i < coins.Count && coins[i].z <= reach + 2.0; i++)
            {
                if (coinDone[i] || coins[i].z > reach) continue;
                coinDone[i] = true;
                var it = coins[i];
                if (flying) continue; // flying over the road: ground coins stay below (the sky trail is yours)
                if (it.lane == lane || magnet)
                {
                    coinLog.Add(new Pickup { i = it.i, tMs = tMs, lane = lane }); // the runner's lane: another lane only counts while the magnet is on
                    CoinStreak++;
                    Events.Add(new RunEvent { Kind = RunEventKind.Coin, Index = it.i, Lane = it.lane, Z = it.z, Pulled = it.lane != lane });
                }
                else CoinStreak = 0; // missed a coin: streak (and its rising pitch) starts again
            }
            while (coinCursor < coinDone.Count && coinDone[coinCursor]) coinCursor++;

            // Sky trail: sorted by z, only while flying.
            var air = Level.Air;
            while (airCursor < air.Count && air[airCursor].z <= reach)
            {
                var it = air[airCursor++];
                if (!flying || (it.lane != lane && !magnet)) continue;
                airLog.Add(new Pickup { i = it.i, tMs = tMs, lane = lane });
                CoinStreak++;
                Events.Add(new RunEvent { Kind = RunEventKind.AirCoin, Index = it.i, Lane = it.lane, Z = it.z, Pulled = it.lane != lane });
            }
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
            r.powers.AddRange(powerLog);
            r.air.AddRange(airLog);
            r.pickups.Sort((a, b) => a.i.CompareTo(b.i));
            r.coins.Sort((a, b) => a.i.CompareTo(b.i));
            r.powers.Sort((a, b) => a.i.CompareTo(b.i));
            r.air.Sort((a, b) => a.i.CompareTo(b.i));
            return r;
        }
    }
}
