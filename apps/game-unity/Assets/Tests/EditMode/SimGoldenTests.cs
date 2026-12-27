// Unity Test Runner (Window > General > Test Runner > EditMode).
// Needs: an assembly definition for Tests referencing the game assembly + nunit,
// and com.unity.nuget.newtonsoft-json in Packages/manifest.json.
using System.IO;
using NUnit.Framework;
using Newtonsoft.Json.Linq;
using DotBoard.Sim;

public class SimGoldenTests
{
    static JObject Golden()
    {
        // apps/game-unity/Assets -> ../../../packages/sim/vectors/golden.json
        var path = Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath, "../../../packages/sim/vectors/golden.json"));
        return JObject.Parse(File.ReadAllText(path));
    }

    [Test]
    public void Rng_matches_typescript()
    {
        foreach (var s in Golden()["rng"])
        {
            var r = new Rng((int)s["seed"]);
            foreach (var v in s["first10"]) Assert.AreEqual((double)v, r.Next(), 1e-15);
        }
    }

    [Test]
    public void Curves_match_typescript()
    {
        var c = new GameConfig();
        foreach (var p in Golden()["curves"])
        {
            double t = (double)p["t"];
            Assert.AreEqual((double)p["speed"], Curves.SpeedAt(t, c), 1e-9);
            Assert.AreEqual((double)p["dist"], Curves.DistAt(t, c), 1e-6);
        }
    }

    static Obstacle Parse(JToken t) => t.Type == JTokenType.Null ? Obstacle.None
        : (string)t == "low" ? Obstacle.Low : (string)t == "bar" ? Obstacle.Bar : Obstacle.Truck;

    [Test]
    public void Level_matches_typescript()
    {
        var c = new GameConfig();
        foreach (var lv in Golden()["levels"])
        {
            var level = new Level((int)lv["seed"], c).Ensure(3000);
            var rows = (JArray)lv["rows"];
            for (int i = 0; i < rows.Count; i++)
            {
                Assert.AreEqual((double)rows[i]["z"], level.Rows[i].z, 1e-6, $"row {i} z");
                var lanes = (JArray)rows[i]["lanes"];
                for (int k = 0; k < 3; k++) Assert.AreEqual(Parse(lanes[k]), level.Rows[i][k], $"row {i} lane {k}");
            }
            var sh = (JArray)lv["shawarmas"];
            for (int i = 0; i < sh.Count; i++)
            {
                Assert.AreEqual((int)sh[i]["lane"], level.Shawarmas[i].lane, $"shawarma {i} lane");
                Assert.AreEqual((double)sh[i]["z"], level.Shawarmas[i].z, 1e-6, $"shawarma {i} z");
            }
            var co = (JArray)lv["coins"];
            for (int i = 0; i < co.Count; i++) Assert.AreEqual((double)co[i]["z"], level.Coins[i].z, 1e-6, $"coin {i} z");
        }
    }
}
