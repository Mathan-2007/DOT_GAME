// A simple bot player: dodges trucks, runs up tram ramps, jumps low barriers, rolls under bar
// signs and steers toward the next shawarma or power-up (and the sky coins while flying).
// Used for the home screen's attract-mode demo run and by tests that check the server accepts
// real gameplay logs and that each difficulty level is harder than the one before.
// Not perfect on purpose.
using System.Collections.Generic;
using DotBoard.Sim;

namespace DotBoard.Runner
{
    public sealed class Autopilot
    {
        /// <summary>Reaction time in seconds; bigger = later, sloppier reactions.</summary>
        public double Reaction = 0.0;

        RunSession session;
        int cursor; // first row that can still matter (rows behind us are skipped for good)

        public RunnerAction Decide(RunSession s)
        {
            var m = s.Motor;
            if (!m.Running) return RunnerAction.None;
            double z = m.Z, v = m.Speed;
            int lane = m.Lane;
            var rows = s.Level.Rows;
            var cfg = s.Config;
            double longest = cfg.LongestObstacle;
            if (!ReferenceEquals(session, s)) { session = s; cursor = 0; }
            while (cursor < rows.Count && rows[cursor].z + longest < z - 2) cursor++;
            double horizon = v * (0.42 + Reaction) + 2.0;
            bool high = m.Y >= RunSession.RoofHeight - RunSession.StepUp; // on a roof (or flying): truck bodies are floor

            // 0. Flying: follow the sky trail.
            if (m.Flying)
            {
                var air = s.Level.Air;
                for (int k = 0; k < air.Count; k++)
                {
                    var it = air[k];
                    if (it.z < z) continue;
                    if (it.z - z > v * 1.2 || it.lane == lane) break;
                    return it.lane < lane ? RunnerAction.Left : RunnerAction.Right;
                }
                return RunnerAction.None;
            }

            // 1. Walls (trucks, tram bodies): leave the lane early if one is coming (or alongside).
            if (!high && Blocked(rows, cursor, lane, z - 1, z + horizon, cfg, true))
            {
                int best = -1;
                for (int l = lane - 1; l <= lane + 1; l += 2) // no allocation per step
                    if (l >= 0 && l <= 2 && !Blocked(rows, cursor, l, z - 1.5, z + horizon, cfg, false)) { best = l; break; }
                if (best >= 0) return best < lane ? RunnerAction.Left : RunnerAction.Right;
            }

            // 2. Low barrier / bar sign right ahead in our lane: jump or roll at the right distance.
            int ahead = NextObstacleRow(rows, cursor, lane, z, out var kind);
            if (ahead >= 0)
            {
                double d = rows[ahead].z - z;
                if (kind == Obstacle.Low && !m.Airborne && m.Y < RunSession.LowTop && d <= v * (0.22 + Reaction) + 0.6) return RunnerAction.Jump;
                if (kind == Obstacle.Bar && !m.Rolling && d <= v * (0.30 + Reaction) + 0.6) return RunnerAction.Roll;
            }

            // 3. Steer toward the next shawarma or power-up when the way there is clear.
            int want = Target(s.Level.Shawarmas, System.Math.Max(0, s.Shawarmas - 1), z, v, lane);
            if (want < 0) want = TargetPower(s.Level.Powers, z, v, lane);
            if (want >= 0)
            {
                int step = want < lane ? -1 : 1;
                if (high || !Blocked(rows, cursor, lane + step, z - 1.5, z + horizon, cfg, false))
                    return step < 0 ? RunnerAction.Left : RunnerAction.Right;
            }
            return RunnerAction.None;
        }

        static int Target(List<Item> items, int from, double z, double v, int lane)
        {
            for (int k = from; k < items.Count; k++) // skip long-gone ones
            {
                var it = items[k];
                if (it.z < z) continue;
                if (it.z - z > v * 2.5 || it.lane == lane) return -1;
                return it.lane;
            }
            return -1;
        }

        static int TargetPower(List<PowerItem> items, double z, double v, int lane)
        {
            for (int k = 0; k < items.Count; k++)
            {
                var it = items[k];
                if (it.z < z) continue;
                if (it.z - z > v * 2.0 || it.lane == lane) return -1;
                return it.lane;
            }
            return -1;
        }

        /// <summary>A truck, or a tram you cannot take from its ramp, is in this lane within [from, to] (distances where
        /// the runner meets it, so moving vehicles count exactly). own = our current lane: a parked tram whose ramp is
        /// still ahead of us is a way up, not a wall. A moving tram has no ramp.</summary>
        static bool Blocked(List<Row> rows, int start, int lane, double from, double to, GameConfig cfg, bool own)
        {
            for (int i = start; i < rows.Count && rows[i].z <= to; i++)
            {
                var r = rows[i];
                var o = r[lane];
                if (o != Obstacle.Truck && o != Obstacle.Train) continue;
                double end = r.z + Motion.Reach(r, lane, cfg);
                if (end < from) continue;
                bool ramp = o == Obstacle.Train && r.Speed(lane) == 0 && cfg.trains != null;
                if (ramp && own && r.z + cfg.trains.rampLen >= from + 1) continue; // its ramp is ahead of (or under) us: run up it
                if (ramp && !own && r.z >= to - 0.5) continue;                     // only the ramp's foot is in range: fine to move over
                return true;
            }
            return false;
        }

        static int NextObstacleRow(List<Row> rows, int start, int lane, double z, out Obstacle kind)
        {
            kind = Obstacle.None;
            for (int i = start; i < rows.Count; i++)
            {
                var r = rows[i];
                if (r.z + RunSession.ThinDepth < z - RunSession.RunnerHalfDepth) continue;
                if (r[lane] == Obstacle.None || r[lane] == Obstacle.Truck || r[lane] == Obstacle.Train) continue;
                kind = r[lane];
                return i;
            }
            return -1;
        }
    }
}
