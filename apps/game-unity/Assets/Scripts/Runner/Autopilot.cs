// A simple bot player: dodges trucks, jumps low barriers, rolls under bar signs and
// steers toward the next shawarma. Used for the home screen's attract-mode demo run and
// by tests that check the server accepts real gameplay logs. Not perfect on purpose.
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
            double truckLen = s.Config.density.truckLen;
            if (!ReferenceEquals(session, s)) { session = s; cursor = 0; }
            while (cursor < rows.Count && rows[cursor].z + truckLen < z - 2) cursor++;
            double horizon = v * (0.42 + Reaction) + 2.0;

            // 1. Trucks: leave the lane early if one is coming (or alongside).
            if (TruckIn(rows, cursor, lane, z - 1, z + horizon, truckLen))
            {
                int best = -1;
                for (int l = lane - 1; l <= lane + 1; l += 2) // no allocation per step
                    if (l >= 0 && l <= 2 && !TruckIn(rows, cursor, l, z - 1.5, z + horizon, truckLen)) { best = l; break; }
                if (best >= 0) return best < lane ? RunnerAction.Left : RunnerAction.Right;
            }

            // 2. Low barrier / bar sign right ahead in our lane: jump or roll at the right distance.
            int ahead = NextObstacleRow(rows, cursor, lane, z, out var kind);
            if (ahead >= 0)
            {
                double d = rows[ahead].z - z;
                if (kind == Obstacle.Low && !m.Airborne && d <= v * (0.22 + Reaction) + 0.6) return RunnerAction.Jump;
                if (kind == Obstacle.Bar && !m.Rolling && d <= v * (0.30 + Reaction) + 0.6) return RunnerAction.Roll;
            }

            // 3. Steer toward the next shawarma when the way there is clear of trucks.
            var shaw = s.Level.Shawarmas;
            for (int k = System.Math.Max(0, s.Shawarmas - 1); k < shaw.Count; k++) // skip long-gone ones
            {
                var it = shaw[k];
                if (it.z < z) continue;
                if (it.z - z > v * 2.5 || it.lane == lane) break;
                int step = it.lane < lane ? -1 : 1;
                if (!TruckIn(rows, cursor, lane + step, z - 1.5, z + horizon, truckLen))
                    return step < 0 ? RunnerAction.Left : RunnerAction.Right;
                break;
            }
            return RunnerAction.None;
        }

        static bool TruckIn(System.Collections.Generic.List<Row> rows, int start, int lane, double from, double to, double len)
        {
            for (int i = start; i < rows.Count && rows[i].z <= to; i++)
            {
                var r = rows[i];
                if (r.z + len < from) continue;
                if (r[lane] == Obstacle.Truck) return true;
            }
            return false;
        }

        static int NextObstacleRow(System.Collections.Generic.List<Row> rows, int start, int lane, double z, out Obstacle kind)
        {
            kind = Obstacle.None;
            for (int i = start; i < rows.Count; i++)
            {
                var r = rows[i];
                if (r.z + RunSession.ThinDepth < z - RunSession.RunnerHalfDepth) continue;
                if (r[lane] == Obstacle.None || r[lane] == Obstacle.Truck) continue;
                kind = r[lane];
                return i;
            }
            return -1;
        }
    }
}
