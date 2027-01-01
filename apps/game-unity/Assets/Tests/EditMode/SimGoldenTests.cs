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
        var c = GameConfig.Default();
        foreach (var p in Golden()["curves"])
        {
            double t = (double)p["t"];
            Assert.AreEqual((double)p["speed"], Curves.SpeedAt(t, c), 1e-9);
            Assert.AreEqual((double)p["dist"], Curves.DistAt(t, c), 1e-6);
        }
    }

    static Obstacle Parse(JToken t) => t.Type == JTokenType.Null ? Obstacle.None
        : (string)t == "low" ? Obstacle.Low : (string)t == "bar" ? Obstacle.Bar : (string)t == "train" ? Obstacle.Train : Obstacle.Truck;

    static PowerKind ParsePower(string k) => k == "jetpack" ? PowerKind.Jetpack : k == "shoes" ? PowerKind.Shoes : k == "magnet" ? PowerKind.Magnet : PowerKind.Shield;

    [Test]
    public void Default_config_matches_typescript()
    {
        var g = Golden()["config"];
        var c = GameConfig.Default();
        Assert.AreEqual((int)g["version"], c.version);
        Assert.AreEqual((double)g["density"]["tau"], c.density.tau);
        Assert.AreEqual((double)g["trains"]["chance"], c.trains.chance);
        Assert.AreEqual((double)g["trains"]["rampLen"], c.trains.rampLen);
        Assert.AreEqual((double)g["trains"]["len"], c.trains.len);
        Assert.AreEqual((double)g["trains"]["coinChance"], c.trains.coinChance);
        var p = g["powerups"];
        Assert.AreEqual((double)p["firstAt"], c.powerups.firstAt);
        Assert.AreEqual((double)p["gapBase"], c.powerups.gapBase);
        Assert.AreEqual((double)p["gapJitter"], c.powerups.gapJitter);
        Assert.AreEqual((double)p["jetpackS"], c.powerups.jetpackS);
        Assert.AreEqual((double)p["shoesS"], c.powerups.shoesS);
        Assert.AreEqual((double)p["magnetS"], c.powerups.magnetS);
        Assert.AreEqual((double)p["shieldS"], c.powerups.shieldS);
        Assert.AreEqual((double)p["wMagnet"], c.powerups.wMagnet);
        Assert.AreEqual((double)p["trailSpacing"], c.powerups.trailSpacing);
        var m = g["motion"];
        Assert.AreEqual((double)m["tramMove"], c.motion.tramMove);
        Assert.AreEqual((double)m["tramSpeed"], c.motion.tramSpeed);
        Assert.AreEqual((double)m["tramJitter"], c.motion.tramJitter);
        Assert.AreEqual((double)m["truckMove"], c.motion.truckMove);
        Assert.AreEqual((double)m["truckSpeed"], c.motion.truckSpeed);
        Assert.AreEqual((double)m["truckJitter"], c.motion.truckJitter);
        Assert.AreEqual((double)m["landClear"], c.motion.landClear);
        Assert.AreEqual((double)m["jetShawarma"], c.motion.jetShawarma);
        Assert.AreEqual((double)m["weave"], c.motion.weave);
        Assert.AreEqual((double)m["weaveGap"], c.motion.weaveGap);
        Assert.IsNull(Golden()["v3Config"].ToObject<GameConfig>().motion, "a v3 config has nothing moving");
        // the server's JSON deserialises into the same thing
        var fromJson = g.ToObject<GameConfig>();
        Assert.AreEqual(c.powerups.jetpackS, fromJson.powerups.jetpackS);
        Assert.IsNull(Golden()["legacyConfig"].ToObject<GameConfig>().trains, "a config without trams stays without trams");
    }

    [Test]
    public void Legacy_v2_level_matches_typescript()
    {
        var g = Golden();
        var c = g["legacyConfig"].ToObject<GameConfig>();
        Assert.IsNull(c.powerups);
        foreach (var lv in g["legacyLevels"]) CheckLevel(lv, c);
    }

    static void CheckLevel(JToken lv, GameConfig c)
    {
        var level = new Level((int)lv["seed"], c).Ensure(6000);
        var rows = (JArray)lv["rows"];
        for (int i = 0; i < rows.Count; i++)
        {
            Assert.AreEqual((double)rows[i]["z"], level.Rows[i].z, 1e-6, $"row {i} z");
            var lanes = (JArray)rows[i]["lanes"];
            for (int k = 0; k < 3; k++) Assert.AreEqual(Parse(lanes[k]), level.Rows[i][k], $"row {i} lane {k}");
            var sp = rows[i]["speeds"] as JArray;
            Assert.AreEqual(sp != null, level.Rows[i].Moving, $"row {i} moving");
            for (int k = 0; k < 3; k++) Assert.AreEqual(sp != null ? (double)sp[k] : 0.0, level.Rows[i].Speed(k), 1e-9, $"row {i} speed {k}");
        }
        var sh = (JArray)lv["shawarmas"];
        for (int i = 0; i < sh.Count; i++)
        {
            Assert.AreEqual((int)sh[i]["lane"], level.Shawarmas[i].lane, $"shawarma {i} lane");
            Assert.AreEqual((double)sh[i]["z"], level.Shawarmas[i].z, 1e-6, $"shawarma {i} z");
            Assert.AreEqual(sh[i]["sky"] != null && (bool)sh[i]["sky"], level.Shawarmas[i].sky, $"shawarma {i} sky");
        }
        var co = (JArray)lv["coins"];
        for (int i = 0; i < co.Count; i++)
        {
            Assert.AreEqual((double)co[i]["z"], level.Coins[i].z, 1e-6, $"coin {i} z");
            Assert.AreEqual((int)co[i]["lane"], level.Coins[i].lane, $"coin {i} lane");
            Assert.AreEqual(co[i]["u"] != null ? (double)co[i]["u"] : 0.0, level.Coins[i].u, 1e-9, $"coin {i} u");
        }
        if (lv["powers"] is JArray pw)
        {
            Assert.Greater(pw.Count, 0);
            for (int i = 0; i < pw.Count; i++)
            {
                Assert.AreEqual((double)pw[i]["z"], level.Powers[i].z, 1e-6, $"power {i} z");
                Assert.AreEqual((int)pw[i]["lane"], level.Powers[i].lane, $"power {i} lane");
                Assert.AreEqual(ParsePower((string)pw[i]["kind"]), level.Powers[i].kind, $"power {i} kind");
            }
        }
        if (lv["air"] is JArray air)
        {
            Assert.Greater(air.Count, 0);
            for (int i = 0; i < air.Count; i++)
            {
                Assert.AreEqual((double)air[i]["z"], level.Air[i].z, 1e-6, $"air {i} z");
                Assert.AreEqual((int)air[i]["lane"], level.Air[i].lane, $"air {i} lane");
            }
        }
    }

    [Test]
    public void V3_level_matches_typescript()
    {
        var c = Golden()["v3Config"].ToObject<GameConfig>();
        Assert.IsNotNull(c.trains);
        Assert.IsNull(c.motion);
        foreach (var lv in Golden()["v3Levels"]) CheckLevel(lv, c);
    }

    [Test]
    public void Level_matches_typescript()
    {
        var c = GameConfig.Default();
        foreach (var lv in Golden()["levels"]) CheckLevel(lv, c);
    }
}
