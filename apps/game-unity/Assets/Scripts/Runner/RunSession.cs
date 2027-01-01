// One run: motor + level + collision and pickup rules + the pickup log sent to the server.
// Pure C# (no UnityEngine), stepped at exactly 1/60 s, so it is deterministic and testable.
//
// Rules (apps/game-unity/README.md step 4):
//   Low barrier hit while on the ground            -> crash
//   Bar sign hit while not rolling (below its top)  -> crash
//   Truck / tram face met below its top             -> crash; feet up at the top = land on it; feet just
//                                                      under the top (a late jump, the cab's step up to the
//                                                      cargo box) = climb onto it
//   Changing lane into the side of something        -> bounce back to the lane you came from (a stumble)
//   Tram ramp                                       -> run up it onto the roof
//   Coin / shawarma / power-up crossed within reach -> picked up, logged as {i, tMs, lane}
// Vehicles have their real shape: a parked truck faces you with its low cab (CabTop) in front of the tall
// cargo box (RoofHeight); a truck driving away shows you its cargo box first. Trams are flat at RoofHeight.
// Moving vehicles (config v4): world position at time t = row.z + u (TimeAtDist(row.z) - t), so every check
// uses where the vehicle is NOW; the runner's own forward position never changes (it is the server's curve).
// Power-ups (config v3+, durations from config.powerups):
//   Jetpack      fly above everything; ground coins are passed over, the sky trail is collected
//   Spring shoes high jumps: over bar signs, onto truck and tram roofs
//   Coin magnet  coins of every lane come to you (the server allows the lane while it is on)
//   Shield       the next crash is absorbed (then a short pass-through)
// "Your lane" = the lane whose centre is nearest the runner (LaneAtX) for obstacles; pickups reach
// PickReach sideways, so a coin is never missed in the middle of a lane change.
// Checks are swept from the previous step's Z to this step's Z, so nothing is skipped at speed.
using System;
using System.Collections.Generic;
using DotBoard.Sim;

namespace DotBoard.Runner
{
    public enum CrashKind : byte { None = 0, Low, Bar, Truck, TimeUp, Train }

    public enum RunEventKind : byte { Coin, Shawarma, Crash, NearMiss, Jump, Roll, LaneChange, EdgeBump, PowerUp, PowerEnd, ShieldSave, AirCoin, Land, Climb, Stumble }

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
        public const double CabTop = 2.3;            // m, a truck cab's roof
        public const double CabLen = 2.4;            // m, a truck cab's length
        public const double LedgeAssist = 0.75;      // m: a jump whose feet reach this close below a top pulls up onto it
        public const double AutoStep = 0.85;         // m: running on a roof, a step up this high is climbed (cab -> cargo box)
        public const double PickReach = 1.25;        // m: pickups reach this far sideways from the runner's centre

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
        public int Stumbles { get; private set; }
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
        double prevZ, prevY;
        int prevLane = 1;
        int bounceRow = -1, bounceLane = -1; // bounced off this one: it cannot hit us while we move away
        double graceUntil = -1; // run seconds: obstacles cannot hit before this (revive, shield, landing a flight)

        public RunSession(int seed, GameConfig config) : this(seed, config, null) { }

        /// <summary>level: a fixed track (tests); null = generated from seed + config.</summary>
        public RunSession(int seed, GameConfig config, Level level)
        {
            Seed = seed;
            Config = config ?? new GameConfig();
            Level = level ?? new Level(seed, Config);
            Motor = new RunnerMotor(Config) { FloorProbe = FloorAt };
        }

        public void Begin()
        {
            Motor.Begin();
            prevZ = Motor.Z; prevY = Motor.Y; prevLane = Motor.LaneAtX;
            Level.Ensure(prevZ + TrackWindow.Ahead + TrackWindow.RowLead);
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
            prevZ = Motor.Z; prevY = Motor.Y; prevLane = Motor.LaneAtX;
            bool wasAir = Motor.Airborne;
            double jumpedAt = Motor.LastJumpAt, climbedAt = Motor.LastClimbAt;
            Motor.Step();
            double z = Motor.Z;
            Level.Ensure(z + TrackWindow.Ahead + TrackWindow.RowLead);
            ExpirePowers();
            if (Motor.LastJumpAt != jumpedAt) Events.Add(new RunEvent { Kind = RunEventKind.Jump, Lane = Motor.Lane, Z = z }); // a buffered jump on landing

            int lane = Motor.LaneAtX;
            CheckRows(z, lane);
            if (!Ended && wasAir && !Motor.Airborne && Motor.Y > 0.5 && Motor.LastClimbAt == climbedAt && Motor.LastJumpAt == jumpedAt)
                Events.Add(new RunEvent { Kind = RunEventKind.Land, Lane = Motor.LaneAtX, Z = z });
            if (Ended) return;
            CheckPickups(z, lane);

            if (Motor.RunTimeMs >= Config.validation.maxRunMs - 1000) End(CrashKind.TimeUp, -1); // stay under the server's limit
        }

        // ------------------------------------------------------------------ vehicle shapes

        /// <summary>Where this lane's obstacle's near end is on the road at run time t (moving vehicles drive).</summary>
        public double WorldNear(in Row row, int lane, double t)
        {
            double u = row.Speed(lane);
            return u == 0 ? row.z : Motion.WorldZ(row.z, u, Curves.TimeAtDist(row.z, Config), t);
        }

        bool RampTram(in Row row, int lane) => row[lane] == Obstacle.Train && row.Speed(lane) == 0 && Config.trains != null;

        /// <summary>Top of the face the runner meets first: a parked truck's cab, else the full roof.</summary>
        static double FaceTop(Obstacle o, double u) => o == Obstacle.Truck && u >= 0 ? CabTop : RoofHeight;

        /// <summary>Highest part of a vehicle body [bodyNear, bodyNear + len) over the road span [a, b] whose top the
        /// feet (at y) are within StepUp of. y = +inf: the highest part at all. 0 = nothing there.</summary>
        double TopOver(Obstacle o, double u, double bodyNear, double len, double a, double b, double y)
        {
            double best = 0;
            if (o == Obstacle.Truck)
            {
                double cab0, cab1, box0, box1;
                if (u < 0) { box0 = bodyNear; box1 = bodyNear + len - CabLen; cab0 = box1; cab1 = bodyNear + len; } // driving away: cargo box first
                else { cab0 = bodyNear; cab1 = bodyNear + CabLen; box0 = cab1; box1 = bodyNear + len; }            // parked, facing us: cab first
                if (b > cab0 && a < cab1 && y >= CabTop - StepUp) best = Math.Max(best, CabTop);
                if (b > box0 && a < box1 && y >= RoofHeight - StepUp) best = Math.Max(best, RoofHeight);
            }
            else if (b > bodyNear && a < bodyNear + len && y >= RoofHeight - StepUp) best = RoofHeight;
            return best;
        }

        /// <summary>Height of what the runner stands on at (z, lane) with feet at y, right now: road 0, a ramp, or a roof
        /// the feet are already at (within StepUp). Below a roof = not on it (CheckRows decides: climb, bounce or crash).
        /// The whole body counts (front to back), so stepping onto a roof and off its end are both exact.</summary>
        public double FloorAt(double z, int lane, double y) => Floor(z, lane, y, Motor.RunTime, false);

        /// <summary>Surface under (z, lane) from parked vehicles only (where a coin lying on the track floats).</summary>
        public double StaticFloorAt(double z, int lane) => Floor(z, lane, 100, 0, true);

        double Floor(double z, int lane, double y, double t, bool parkedOnly)
        {
            var rows = Level.Rows;
            double f = 0, a = z - RunnerHalfDepth, b = z + RunnerHalfDepth;
            int from = parkedOnly ? FirstRowNear(z) : rowCursor;
            for (int i = from; i < rows.Count && rows[i].z <= b + 1.0; i++)
            {
                var row = rows[i];
                var o = row[lane];
                if (o != Obstacle.Truck && o != Obstacle.Train) continue;
                double u = row.Speed(lane);
                if (parkedOnly && u != 0) continue;
                double near = WorldNear(row, lane, t);
                if (RampTram(row, lane))
                {
                    double rampEnd = near + Config.trains.rampLen;
                    if (z >= near && z <= rampEnd)
                    {
                        double h = RampHeight(near, z);
                        if (y >= h - RampSlack) f = Math.Max(f, h);
                    }
                    near = rampEnd;
                }
                f = Math.Max(f, TopOver(o, u, near, Config.VehicleLen(o), a, b, y));
            }
            return f;
        }

        int FirstRowNear(double z)
        {
            var rows = Level.Rows;
            int lo = 0, hi = rows.Count;
            double key = z - Config.LongestObstacle - 1;
            while (lo < hi) { int mid = (lo + hi) / 2; if (rows[mid].z < key) lo = mid + 1; else hi = mid; }
            return lo;
        }

        double RampHeight(double rampStart, double z) => RoofHeight * Math.Max(0, Math.Min(1, (z - rampStart) / Config.trains.rampLen));

        // ------------------------------------------------------------------ collisions

        void CheckRows(double z, int lane)
        {
            var rows = Level.Rows;
            double longest = Config.LongestObstacle;
            double front = z + RunnerHalfDepth, back = z - RunnerHalfDepth, pFront = prevZ + RunnerHalfDepth, pBack = prevZ - RunnerHalfDepth;

            // rows fully behind us can never be hit again
            while (rowCursor < rows.Count && rows[rowCursor].z + longest < pBack) rowCursor++;
            if (bounceLane >= 0 && lane != bounceLane) bounceRow = bounceLane = -1; // out of its lane: it counts again

            for (int i = rowCursor; i < rows.Count && rows[i].z <= front + 1.0; i++)
            {
                var row = rows[i];
                for (int l = 0; l < 3; l++)
                {
                    var o = row[l];
                    if (o == Obstacle.None) continue;
                    if (o == Obstacle.Low || o == Obstacle.Bar) CheckThin(i, row, l, lane, front, pFront, pBack);
                    else CheckVehicle(i, row, l, lane, z, front, back, pFront);
                    if (Ended) return;
                }
            }
        }

        void CheckThin(int i, in Row row, int l, int lane, double front, double pFront, double pBack)
        {
            var o = row[l];
            double zn = row.z, zf = row.z + ThinDepth;
            if (zf < pBack || zn > front) return; // passed, or not reached (swept from last step's back to this front)
            if (l != lane) { if (l == Motor.PreviousLane && RecentlyLeft()) NearMiss(i, l, zn); return; }
            double y = Motor.Y;
            bool hit = o == Obstacle.Low ? !Motor.Airborne && y < LowTop : !Motor.Rolling && y < BarTop;
            if (!hit) { if (IsLateClear(o)) NearMiss(i, l, zn); return; }
            Collide(i, l, zn, o, prevLane != l && zn < pFront); // already beside us before we moved over = its side
        }

        void CheckVehicle(int i, in Row row, int l, int lane, double z, double front, double back, double pFront)
        {
            var o = row[l];
            double u = row.Speed(l), t = Motor.RunTime;
            double tm = u != 0 ? Curves.TimeAtDist(row.z, Config) : 0;
            double nearNow = u == 0 ? row.z : Motion.WorldZ(row.z, u, tm, t);
            double nearPrev = u == 0 ? row.z : Motion.WorldZ(row.z, u, tm, t - RunnerMotor.FixedDt);
            bool ramp = RampTram(row, l);
            double off = ramp ? Config.trains.rampLen : 0, len = Config.VehicleLen(o);
            double bn = nearNow + off, bf = bn + len, bnPrev = nearPrev + off;
            if (bf < back) return; // behind us
            double y = Motor.Y;

            if (ramp && l == lane && z >= nearNow && z < bn && y < RampHeight(nearNow, z) - RampSlack)
            {
                Collide(i, l, row.z, o, prevLane != l); // came onto a ramp from the side, too low to climb it
                return;
            }
            if (front < bn) return; // body not reached yet
            if (l != lane) { if (l == Motor.PreviousLane && RecentlyLeft()) NearMiss(i, l, row.z); return; }
            if (Motor.Flying) return;

            if (pFront < bnPrev) // the runner's front met its face during this step
            {
                double relPrev = pFront - bnPrev, relNow = front - bn;
                double k = relNow - relPrev > 1e-9 ? -relPrev / (relNow - relPrev) : 1;
                double yMeet = prevY + k * (y - prevY), top = FaceTop(o, u), feet = Math.Max(y, yMeet);
                if (feet >= top - StepUp) return; // up at its top: the floor probe lands us on it
                if (prevLane == l && CanClimb(feet, top)) { Climb(top); return; }
                Collide(i, l, row.z, o, prevLane != l);
                return;
            }

            // alongside it or on top of it
            double localTop = TopOver(o, u, bn, len, back, front, double.PositiveInfinity);
            if (y >= localTop - StepUp) return; // riding on it
            // over it already (we came in over its face): a higher part further on (the cargo box behind a truck's
            // cab) is a step up, never a wall - even coming down fast onto the cab right at the box's edge
            double lowest = o == Obstacle.Truck ? CabTop : RoofHeight;
            if (prevLane == l && (y >= lowest - StepUp || CanClimb(y, localTop))) { Climb(localTop); return; }
            Collide(i, l, row.z, o, prevLane != l);
        }

        /// <summary>A top this far above the feet can be climbed: in the air (a late jump), or running on something (a step up).</summary>
        bool CanClimb(double feet, double top) =>
            Motor.Airborne ? feet >= top - LedgeAssist : Motor.Floor > 0.01 && feet >= top - AutoStep;

        void Climb(double top)
        {
            Motor.ClimbTo(top);
            Events.Add(new RunEvent { Kind = RunEventKind.Climb, Lane = Motor.LaneAtX, Z = Motor.Z });
        }

        /// <summary>Something hit the runner: its side (bounce back), or head-on (shield, grace or crash).</summary>
        void Collide(int row, int lane, double z, Obstacle o, bool side)
        {
            if (row == bounceRow && lane == bounceLane) return; // bounced off it already: moving away
            if (Invulnerable)
            {
                // passing through in a grace time: it lasts until we are out of this obstacle
                if (!Motor.Flying) graceUntil = Math.Max(graceUntil, Motor.RunTime + 2 * RunnerMotor.FixedDt);
                return;
            }
            if (side && prevLane != lane)
            {
                Motor.BounceBack(prevLane);
                bounceRow = row; bounceLane = lane;
                Stumbles++;
                CoinStreak = 0;
                Events.Add(new RunEvent { Kind = RunEventKind.Stumble, Index = row, Lane = lane, Z = z });
                return;
            }
            if (ShieldUp)
            {
                ShieldUp = false;
                powerUntil[(int)PowerKind.Shield] = 0;
                graceUntil = Motor.RunTime + GraceAfterShield;
                Events.Add(new RunEvent { Kind = RunEventKind.ShieldSave, Index = row, Lane = lane, Z = z, Power = PowerKind.Shield });
                return;
            }
            var kind = o == Obstacle.Low ? CrashKind.Low : o == Obstacle.Bar ? CrashKind.Bar : o == Obstacle.Train ? CrashKind.Train : CrashKind.Truck;
            End(kind, row);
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

        /// <summary>The runner is close enough sideways to take an item in this lane.</summary>
        bool InReach(int itemLane) => Math.Abs(Motor.X - RunnerMotor.LaneX[itemLane]) < PickReach;

        void CheckPickups(double z, int lane)
        {
            double reach = z + RunnerHalfDepth;
            int tMs = Motor.RunTimeMs;
            bool flying = Motor.Flying;

            // Shawarmas are sorted by z. Caught within reach at any height (a flight pulls them up to you).
            var shaw = Level.Shawarmas;
            while (shawCursor < shaw.Count && shaw[shawCursor].z <= reach)
            {
                var it = shaw[shawCursor++];
                if (!InReach(it.lane)) continue;
                shawLog.Add(new Pickup { i = it.i, tMs = tMs, lane = it.lane });
                Events.Add(new RunEvent { Kind = RunEventKind.Shawarma, Index = it.i, Lane = it.lane, Z = it.z });
            }

            // Power-ups: sorted by z, in your lane.
            var pw = Level.Powers;
            while (powerCursor < pw.Count && pw[powerCursor].z <= reach)
            {
                var it = pw[powerCursor++];
                if (!InReach(it.lane)) continue;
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
                bool near = InReach(it.lane);
                if (near || magnet)
                {
                    // logged in its own lane when the runner was there; a pulled one in the runner's lane (only counts while the magnet is on)
                    coinLog.Add(new Pickup { i = it.i, tMs = tMs, lane = near ? it.lane : lane });
                    CoinStreak++;
                    Events.Add(new RunEvent { Kind = RunEventKind.Coin, Index = it.i, Lane = it.lane, Z = it.z, Pulled = !near });
                }
                else CoinStreak = 0; // missed a coin: streak (and its rising pitch) starts again
            }
            while (coinCursor < coinDone.Count && coinDone[coinCursor]) coinCursor++;

            // Sky trail: sorted by z, only while flying.
            var air = Level.Air;
            while (airCursor < air.Count && air[airCursor].z <= reach)
            {
                var it = air[airCursor++];
                bool near = InReach(it.lane);
                if (!flying || (!near && !magnet)) continue;
                airLog.Add(new Pickup { i = it.i, tMs = tMs, lane = near ? it.lane : lane });
                CoinStreak++;
                Events.Add(new RunEvent { Kind = RunEventKind.AirCoin, Index = it.i, Lane = it.lane, Z = it.z, Pulled = !near });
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
