// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Abilities;

public sealed partial class AbilityTests
{
    private const string Zap = """
        "id": "zap", "targets": "enemy", "range": { "most": 8 }, "do": [{ "chain": { "most": 4, "within": 3.2, "counts": "enemy", "do": [
            { "strike": { "harm": [{ "least": "5 * user.level * turn" }] } }, { "gives": { "mana": "-user.level * turn" }, "to": "target" }] } }]
        """;

    private EntityId[] StartRow(params string[] abilities)
    {
        Start(enemyAt: 5, abilities);
        EntityId[] row = [_enemy, Create(8), Create(11)];
        Run(1);
        return row;
    }

    private void RunChains()
    {
        for (int steps = 0; steps < 40; steps++)
        {
            Run(1);
        }
        List<EntityId> left = [];
        View.FindRules<ChainUnderWay>(left);
        Assert.IsEmpty(left);
    }

    // The fourth turn finds nobody. The user is stronger once it has begun, which changes nothing.
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AChainGivesEachInARowOneTurnWithTheNumbersOfItsBeginning(bool isShot)
    {
        EntityId[] row = StartRow(isShot ? Zap.Replace("\"do\": [{ \"chain\"", "\"do\": [{ \"shoot\": { \"what\": \"ball\" } }], \"onHit\": [{ \"chain\"", StringComparison.Ordinal) : Zap);
        Assert.IsNull(Use("zap"));
        RunUntil("used zap");
        _level = 5;
        RunChains();

        Assert.AreSequenceEqual((double[])[90, 80, 70], row.Select(who => View.Get(who, _life)));
        Assert.AreSequenceEqual((double[])[48, 46, 44], row.Select(who => View.Get(who, _mana)));
        Assert.AreSequenceEqual(
            (ChainSetOff[])[new(_user, new("zap"), row[0], row[1], new(5, 0.9f, 0), 2, 0.2f), new(_user, new("zap"), row[1], row[2], new(8, 0.9f, 0), 3, 0.2f)], _setOffs);
        Assert.AreSequenceEqual((ChainArrived[])[new(_user, new("zap"), row[0], row[1], 2, true), new(_user, new("zap"), row[1], row[2], 3, true)], _arrivals);
    }

    [TestMethod]
    public void AShotGivesWhatItsUserHadToGiveAsItLeft()
    {
        Start(enemyAt: 8, """
            "id": "drain", "targets": "enemy", "range": { "most": 10 }, "do": [{ "shoot": { "what": "ball" } }], "onHit": [{ "gives": { "mana": "-5 * user.level" }, "to": "target" }]
            """);
        Assert.IsNull(Use("drain"));
        RunUntil("used drain");
        _level = 4;
        _world.Remove(_user);
        Run(10);

        Assert.AreEqual(40, View.Get(_enemy, _mana));
    }

    [TestMethod]
    [DataRow("next dies", 90, 0, 70)]
    [DataRow("next is removed", 90, -1, 70)]
    [DataRow("user dies", 90, 80, 100)]
    [DataRow("user is removed", 90, 80, 100)]
    public void AChainPassesWhoeverDiesOnTheWayAndEndsAfterItsUser(string what, double first, double second, double third)
    {
        EntityId[] row = StartRow(Zap);
        Assert.IsNull(Use("zap"));
        while (_setOffs.Count == 0)
        {
            Run(1);
        }
        EntityId who = what.StartsWith("user", StringComparison.Ordinal) ? _user : row[1];
        if (what.EndsWith("dies", StringComparison.Ordinal))
        {
            _world.Request(_life.Kill, new Kill(who));
        }
        else
        {
            _world.Remove(who);
        }
        RunChains();

        Assert.AreSequenceEqual((double[])[first, second, third], row.Select(one => View.Exists(one) ? View.Get(one, _life) : -1));
        Assert.AreEqual(second > 0, _arrivals[0].HasEffect);
    }

    [TestMethod]
    public void TwoChainsAtOnceGoEachTheirOwnWay()
    {
        EntityId[] row = StartRow(Zap);
        EntityId other = Create(-1);
        Run(1);
        Assert.IsNull(Use("zap"));
        Assert.IsNull(_abilities.Use(_world, other, Find("zap"), new(_enemy)));
        RunChains();

        Assert.AreSequenceEqual((double[])[80, 60, 40], row.Select(who => View.Get(who, _life)));
    }

    // The first stands at 5, and the others at 3.5, 6.2 and 7.6.
    [TestMethod]
    [DataRow("", new[] { 6.2f, 7.6f, 3.5f })]
    [DataRow("\"nearestTo\": \"first\", ", new[] { 6.2f, 3.5f, 7.6f })]
    [DataRow("\"from\": \"first\", \"nearestTo\": \"first\", \"when\": \"turn == 2 or distance > 4\", ", new[] { 6.2f, 7.6f })]
    [DataRow("\"again\": true, ", new[] { 6.2f, 5f, 6.2f })]
    public void AChainChoosesWhoIsNext(string members, float[] expected)
    {
        Start(enemyAt: 5, Zap.Replace("\"within\": 3.2, ", "\"within\": 4, " + members, StringComparison.Ordinal));
        foreach (float x in (float[])[3.5f, 6.2f, 7.6f])
        {
            Create(x);
        }
        Run(1);
        Assert.IsNull(Use("zap"));
        RunChains();

        Assert.AreSequenceEqual(expected, _setOffs.Select(one => View.GetPlace(one.To).Position.X));
    }

    // The first stands at 5, with crates at 6 and 12.
    [TestMethod]
    [DataRow(true, new[] { 10f, 12f, 6f })]
    [DataRow(false, new[] { 6f, 12f })]
    public void AChainGoesToASecondKindOnlyIfNobodyOfTheFirstCanBeNext(bool hasSecondEnemy, float[] expected)
    {
        Start(enemyAt: 5, Zap.Replace("\"within\": 3.2, \"counts\": \"enemy\"", """
            "within": 6, "counts": ["enemy", "breakable"], "prefers": { "enemies_first": "target.breaks > 0 ? 0 : 1" }
            """, StringComparison.Ordinal));
        _crates.Add(Create(6));
        _crates.Add(Create(12));
        if (hasSecondEnemy)
        {
            Create(10);
        }
        Run(1);
        Assert.IsNull(Use("zap"));
        RunChains();

        Assert.AreSequenceEqual(expected, _setOffs.Select(one => View.GetPlace(one.To).Position.X));
    }

    // Its radius is that of the turn, and so is what the edge does later.
    [TestMethod]
    public void AnAreaInAChainReadsTheTurn()
    {
        EntityId[] row = StartRow("""
            "id": "zap", "targets": "enemy", "range": { "most": 8 }, "do": [{ "chain": { "most": 2, "within": 3.2, "counts": "enemy", "speed": 10, "do": [
                { "area": { "sphere": "1.4 * turn", "counts": "enemy", "speed": 10, "do": [{ "strike": { "harm": [{ "least": "10 * turn + 0 * target.level" }] } }] } }] } }]
            """);
        Assert.IsNull(Use("zap"));
        RunChains();

        Assert.AreEqual(0.3f, Assert.ContainsSingle(_setOffs).Seconds, 1e-4f);
        Assert.AreSequenceEqual((double[])[70, 80, 80], row.Select(who => View.Get(who, _life)));
    }
}
