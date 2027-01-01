// Decides which rows, coins and shawarmas of the Level are "live" around the runner.
// Pure C# (no UnityEngine) so it can be tested over whole runs outside the editor.
//
// Every Advance(z): Level.Ensure(z + Ahead + RowLead), spawn everything with item.z <= z + Ahead
// (rows RowLead further when vehicles move: a truck driving away is seen before the runner reaches
// the point where it meets it), despawn everything that is more than Behind metres behind the runner.
// The Level lists are append-only and sorted by z, so live items are always a contiguous
// index range [tail, head): the view can keep them in fixed ring buffers (no allocation).
using DotBoard.Sim;

namespace DotBoard.Runner
{
    /// <summary>Receives spawn/despawn calls. Implemented by the Unity track view (and by tests).</summary>
    public interface ITrackView
    {
        void SpawnRow(int index, in Row row);
        void DespawnRow(int index);
        void SpawnCoin(in Item coin);
        void DespawnCoin(int index);
        void SpawnShawarma(in Item shawarma);
        void DespawnShawarma(int index);
        void SpawnPower(in PowerItem power);
        void DespawnPower(int index);
        void SpawnAirCoin(in Item coin);
        void DespawnAirCoin(int index);
    }

    /// <summary>
    /// Pool sizes, about 2x the peak of a 15-minute run with the default config
    /// (measured: low 12, bar 12, truck 8, rows 9, coins 30, shawarmas 2).
    /// TrackWindowTests proves whole runs fit. If an admin config packs the track denser,
    /// the view skips what does not fit (and logs once) instead of allocating mid-run.
    /// </summary>
    public static class TrackBudget
    {
        public const int Chunks = 20;          // road chunks (README: pool 20)
        public const double ChunkLength = 10;  // m -> 200 m of road
        public const int Rows = 24;            // live rows (ring size)
        public const int Low = 24, Bar = 24, Truck = 16, Train = 12;
        public const int Tram = 8;             // moving trams (no ramp)
        public const int Coins = 64;           // live coins (ring size)
        public const int Shawarmas = 4;        // live shawarmas (ring size)
        public const int Powers = 4;           // live power-ups (ring size)
        public const int AirCoins = 64;        // live sky-trail coins (ring size)
    }

    public sealed class TrackWindow
    {
        public const double Ahead = 120;   // README: Level.Ensure(distance + 120)
        public const double Behind = 15;   // keep things briefly after passing (camera sits behind)
        public const double RowLead = 60;  // rows show this much earlier when vehicles move (config v4)

        public Level Level { get; }
        readonly GameConfig cfg;
        readonly ITrackView view;
        int rowTail, rowHead, coinTail, coinHead, shawTail, shawHead, powTail, powHead, airTail, airHead;

        public int LiveRows => rowHead - rowTail;
        public int LiveCoins => coinHead - coinTail;
        public int LiveShawarmas => shawHead - shawTail;
        public int LivePowers => powHead - powTail;
        public int LiveAirCoins => airHead - airTail;

        public TrackWindow(int seed, GameConfig config, ITrackView view) : this(new Level(seed, config), config, view) { }

        /// <summary>Share the Level with the RunSession so rules and visuals use the same track.</summary>
        public TrackWindow(Level level, GameConfig config, ITrackView view)
        {
            cfg = config;
            this.view = view;
            Level = level;
        }

        public void Advance(double z)
        {
            double ahead = z + Ahead, behind = z - Behind, rowAhead = ahead + (cfg.motion != null ? RowLead : 0);
            Level.Ensure(ahead + RowLead);

            var rows = Level.Rows;
            // A row's obstacles end at most LongestObstacle past its z (trams, else trucks).
            double longest = cfg.LongestObstacle;
            while (rowTail < rowHead && rows[rowTail].z + longest < behind) view.DespawnRow(rowTail++);
            while (rowHead < rows.Count && rows[rowHead].z <= rowAhead) { var r = rows[rowHead]; view.SpawnRow(rowHead++, r); }

            var coins = Level.Coins;
            while (coinTail < coinHead && coins[coinTail].z < behind) view.DespawnCoin(coinTail++);
            while (coinHead < coins.Count && coins[coinHead].z <= ahead) { var c = coins[coinHead++]; view.SpawnCoin(c); }

            var shaw = Level.Shawarmas;
            while (shawTail < shawHead && shaw[shawTail].z < behind) view.DespawnShawarma(shawTail++);
            while (shawHead < shaw.Count && shaw[shawHead].z <= ahead) { var s = shaw[shawHead++]; view.SpawnShawarma(s); }

            var pw = Level.Powers;
            while (powTail < powHead && pw[powTail].z < behind) view.DespawnPower(powTail++);
            while (powHead < pw.Count && pw[powHead].z <= ahead) { var p = pw[powHead++]; view.SpawnPower(p); }

            var air = Level.Air;
            while (airTail < airHead && air[airTail].z < behind) view.DespawnAirCoin(airTail++);
            while (airHead < air.Count && air[airHead].z <= ahead) { var a = air[airHead++]; view.SpawnAirCoin(a); }
        }

        /// <summary>Despawn everything (run over / restart).</summary>
        public void Clear()
        {
            while (rowTail < rowHead) view.DespawnRow(rowTail++);
            while (coinTail < coinHead) view.DespawnCoin(coinTail++);
            while (shawTail < shawHead) view.DespawnShawarma(shawTail++);
            while (powTail < powHead) view.DespawnPower(powTail++);
            while (airTail < airHead) view.DespawnAirCoin(airTail++);
        }
    }
}
