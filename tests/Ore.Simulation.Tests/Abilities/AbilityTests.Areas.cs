// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Navigation;
using Ore.Physics;
using Ore.Physics.Bepu;
using Ore.Physics.Shapes;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Abilities;

public sealed partial class AbilityTests
{
    private const string Breath = """
        "id": "breath", "targets": "enemy", "range": { "most": 4 }, "ai": { "reaches": 2 },
        "do": [{ "area": { "around": "user", "sphere": 6, "angle": 90, "counts": "enemy", "do": [{ "strike": { "harm": [{ "least": 10 }] } }] } }]
        """;

    // The enemy is at 4 m, with somebody before them, one behind the user, and one at 40 and one at 50 degrees to the side.
    [TestMethod]
    [DataRow("")]
    [DataRow("\"speed\": 20, ")]
    public void AConeFromTheUserReachesWhoeverHasTheirMiddleInIt(string speed)
    {
        Start(enemyAt: 4, Breath.Replace("\"angle\"", speed + "\"angle\"", StringComparison.Ordinal));
        (string Name, EntityId Who)[] all = [("enemy", _enemy), ("near", Create(1)), ("behind", Create(-1)), ("inside", CreateAt(3, 40)), ("outside", CreateAt(3, 50))];
        Run(1);
        Assert.IsNull(Use("breath"));
        Run(8);

        Assert.AreEqual("enemy near inside", string.Join(' ', all.Where(one => View.Get(one.Who, _life) < 100).Select(static one => one.Name)));
    }

    private const string Lance = """
        "id": "lance", "targets": ["enemy", "direction"], "range": { "most": 15 },
        "do": [{ "area": { "around": "user", "length": 10, "width": 1, "counts": "enemy", "do": [{ "strike": { "harm": [{ "least": 10 }] } }] } }]
        """;

    // A wall hides only the one behind it, who stands a little to the side.
    [TestMethod]
    [DataRow("", "enemy walled end")]
    [DataRow("\"needsSight\": true, ", "enemy end")]
    [DataRow("\"speed\": 40, ", "enemy walled end")]
    [DataRow("\"height\": 0.1, ", "enemy walled end")]
    public void ALaneFromTheUserReachesWhoeverTouchesIt(string members, string reached)
    {
        using BepuSolidGround ground = new();
        SolidObstacles solids = new(ground);
        _physics = new(solids);
        solids.Set(7, new BoxShape(new(0.2f, 4, 0.5f), Quaternion.Identity), new(5, 1, 0.55f));
        Start(enemyAt: 2, Lance.Replace("\"counts\"", members + "\"counts\"", StringComparison.Ordinal));
        (string Name, EntityId Who)[] all = [("enemy", _enemy), ("walled", Create(6, z: 0.6f)), ("end", Create(10.2f)), ("beside", Create(4, z: 2)), ("behind", Create(-1)), ("beyond", Create(11))];
        Run(1);
        Assert.IsNull(Use("lance"));
        Run(8);

        Assert.AreEqual(reached, string.Join(' ', all.Where(one => View.Get(one.Who, _life) < 100).Select(static one => one.Name)));
    }

    // It goes up to somebody 4 m higher, and in a direction it stays level, here past the end of the range, also beside a shot, which leaves higher.
    [TestMethod]
    [DataRow(false, false, "enemy above")]
    [DataRow(true, false, "ahead")]
    [DataRow(true, true, "ahead")]
    public void ALaneTiltsTowardItsTargetAndIsLevelInADirection(bool isInDirection, bool alsoShoots, string reached)
    {
        string lance = isInDirection ? Lance.Replace("\"most\": 15", "\"most\": 5", StringComparison.Ordinal) : Lance;
        Start(enemyAt: 4, alsoShoots
            ? lance.Replace("\"do\": [{ \"area\"", "\"onHit\": [{ \"attach\": { \"rule\": \"note\" }, \"to\": \"user\" }], \"do\": [{ \"shoot\": { \"what\": \"ball\" } }, { \"area\"", StringComparison.Ordinal)
            : lance);
        (string Name, EntityId Who)[] all = [("enemy", _enemy), ("above", Create(6)), ("ahead", Create(isInDirection ? -7 : 7))];
        _world.PutBodies([new(_enemy, new NavigationPlace(new Vector3(4, 4, 0))), new(all[1].Who, new NavigationPlace(new Vector3(6, 6, 0)))]);
        Run(1);
        Assert.IsNull(_abilities.Use(_world, _user, Find("lance"), isInDirection ? new(new NavigationPlace(new Vector3(-3, 0, 0))) : new(_enemy)));
        Run(8);

        Assert.AreEqual(reached, string.Join(' ', all.Where(one => View.Get(one.Who, _life) < 100).Select(static one => one.Name)));
    }

    private EntityId CreateAt(float metres, float degrees)
    {
        EntityId who = Create(metres);
        (float sin, float cos) = MathF.SinCos(degrees * MathF.PI / 180);
        _world.PutBodies([new(who, new NavigationPlace(new Vector3(metres * cos, 0, metres * sin)))]);
        return who;
    }

    // The user looks along z, and aims along x.
    [TestMethod]
    [DataRow("the hit goes on", "beyond")]
    [DataRow("at oneself", "ahead")]
    [DataRow("around a user who is gone", "")]
    public void AConeOpensInTheWayOfTheShotOrToWhereTheUserLooks(string what, string reached)
    {
        const string Cone = """[{ "area": { "sphere": 4, "angle": 60, "counts": "anybody", "do": [{ "strike": { "harm": [{ "least": 10 }] } }] } }]""";
        bool isShot = what != "at oneself";
        string cone = what.StartsWith("around", StringComparison.Ordinal) ? Cone.Replace("\"sphere\": 4", "\"sphere\": 20, \"around\": \"user\"", StringComparison.Ordinal) : Cone;
        Start(enemyAt: 6, isShot
            ? $$""" "id": "cone", "targets": "enemy", "range": { "most": 15 }, "do": [{ "shoot": { "what": "ball" } }], "onHit": {{cone}} """
            : $$""" "id": "cone", "targets": "self", "do": {{cone}} """);
        (string Name, EntityId Who)[] all = [("beyond", Create(8)), ("ahead", CreateAt(3, 90)), ("behind", Create(-2))];
        Run(1);
        Assert.IsNull(isShot ? Use("cone") : _abilities.Use(_world, _user, Find("cone"), new(_user)));
        RunUntil("used cone");
        if (what.StartsWith("around", StringComparison.Ordinal))
        {
            _world.Remove(_user);
        }
        Run(10);

        Assert.AreEqual(reached, string.Join(' ', all.Where(one => View.Get(one.Who, _life) < 100).Select(static one => one.Name)));
    }

    // From where the user stands now, nobody is within 6 m. At 4.8 m from the enemy, whoever stands between them is.
    [TestMethod]
    public void AWeighingCountsWhomAConeReachesFromWhereTheUserWouldStand()
    {
        Start(enemyAt: 12, Breath);
        Create(9);
        Create(14);
        Run(1);
        using AbilityWeighing weighing = _abilities.WeighTargets(View, _user, Find("breath"));

        Assert.IsNull(weighing.Weigh(new(_enemy), out AbilityWorth worth));
        Assert.AreEqual(2, worth.Reached);
    }

    private const string Wave = """
        "id": "wave", "targets": "self",
        "do": [{ "area": { "sphere": 5, "counts": "anybody", "speed": 10, "atEdge": 0, "do": [{ "strike": { "harm": [{ "kind": "fire", "least": 50 }] } }] } }]
        """;

    // The edge moves a metre in a step, and a body begins 0.4 metres before its middle.
    [TestMethod]
    [DataRow("stands")]
    [DataRow("user is removed")]
    public void AnAreaWithASpeedReachesEachOnceWhenItsEdgeComes(string what)
    {
        Start(enemyAt: 2, Wave);
        EntityId far = Create(4);
        EntityId outside = Create(6);
        _world.Attach(_user, new HarmBonus { Share = 1 });
        Run(1);
        Assert.IsNull(_abilities.Use(_world, _user, Find("wave"), new(_user)));
        List<(double, double)> lives = [];
        for (int step = 0; step < 8; step++)
        {
            Run(1);
            lives.Add((View.Get(_enemy, _life), View.Get(far, _life)));
            if (what == "user is removed" && _told.Contains("used wave") && View.Exists(_user))
            {
                _world.Remove(_user);
            }
        }

        int near = lives.FindIndex(static life => life.Item1 < 100);
        Assert.AreEqual(2, lives.FindIndex(static life => life.Item2 < 100) - near);
        Assert.AreEqual((40, 80), (Math.Round(lives[^1].Item1), Math.Round(lives[^1].Item2)));
        Assert.AreEqual(100, View.Get(outside, _life));
        List<EntityId> left = [];
        View.FindRules<SpreadingArea>(left);
        Assert.IsEmpty(left);
    }

    [TestMethod]
    public void WhoeverIsNotCountedAsTheEdgePassesIsNotReachedLater()
    {
        Start(enemyAt: 1, Wave);
        _world.Request(_life.Kill, new Kill(_enemy));
        Assert.IsNull(_abilities.Use(_world, _user, Find("wave"), new(_user)));
        while (!_told.Contains("used wave"))
        {
            Run(1);
        }
        Run(2);
        _world.Request(_life.Revive, new Revive(_enemy, 100));
        Run(1);
        List<EntityId> left = [];
        View.FindRules<SpreadingArea>(left);
        Assert.IsNotEmpty(left);
        Run(5);
        Assert.AreEqual(100, View.Get(_enemy, _life));
    }

    // The edge passes both at 1.6 m, beside the cone, which opens along z.
    [TestMethod]
    public void WhoeverWalksIntoAConeBeforeItsEdgeIsThereIsReached()
    {
        Start(enemyAt: 2, Wave.Replace("\"sphere\": 5", "\"sphere\": 10, \"angle\": 60", StringComparison.Ordinal).Replace("\"speed\": 10", "\"speed\": 5", StringComparison.Ordinal));
        EntityId stays = Create(-2);
        Run(1);
        Assert.IsNull(_abilities.Use(_world, _user, Find("wave"), new(_user)));
        RunUntil("used wave");
        Run(6);
        _world.PutBodies([new(_enemy, new NavigationPlace(new Vector3(0, 0, 7)))]);
        Run(20);
        Assert.AreEqual((true, 100d), (EnemyLife < 100, View.Get(stays, _life)));
    }

    [TestMethod]
    public void AShotCarriesItsBonusesIntoTheAreaThatSpreadsWhereItEnds()
    {
        Start(enemyAt: 5, Fireball.Replace("\"atEdge\": 0.5", "\"speed\": 5", StringComparison.Ordinal));
        _world.Attach(_user, new HarmBonus { Share = 1 });
        Run(1);
        Assert.IsNull(Use("fireball"));
        Run(20);
        Assert.AreEqual(60, View.Get(_enemy, _life));
    }

    [TestMethod]
    [DataRow("\"speed\": 0", "above 0")]
    [DataRow("\"speed\": 5", "'item'")]
    [DataRow("\"angle\": 0", "up to 360")]
    [DataRow("\"length\": 10, \"width\": 10", "either 'sphere', or")]
    [DataRow("\"height\": 10", "either 'sphere', or")]
    public void WrongSpeedOrAngleOfAnAreaIsAProblem(string speed, string message) =>
        Assert.Contains(message, Assert.ContainsSingle(Build($$""" "id": "a", "targets": "self", "do": [{ "area": { "sphere": 5, "counts": "self", {{speed}}, "do": [{ "gives": { "mana": "{{(speed.EndsWith('0') ? "1" : "item.offered")}}" }, "to": "target" }] } }] """)).Message);
}
