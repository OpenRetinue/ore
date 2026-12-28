// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Navigation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Movement;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Abilities;

public sealed partial class AbilityTests
{
    private const string Mark = """{ "id": "mark", "volume": { "shape": { "kind": "sphere", "size": [3, 3, 3], "facing": 0 } } }, """;

    private const string Quake = """
        "id": "quake", "targets": ["enemy", "point"], "range": { "most": 25 },
        "do": [{ "delayed": { "after": 1.5, MEMBERS "telegraph": { "create": "mark", "seconds": 1 },
                              "do": [{ "area": { "sphere": 1.5, "counts": "anybody", "do": [{ "strike": { "harm": [{ "least": 10 }] } }] } }] } }]
        """;

    // Told in the worlds of all steps, since each is saved and loaded.
    private readonly List<AbilityTelegraphed> _signs = [];

    private static string QuakeWith(string members) => Quake.Replace("MEMBERS", members, StringComparison.Ordinal);

    private void StartWithSign(float enemyAt, string ability)
    {
        _moreEntities = Mark;
        Start(enemyAt, ability);
    }

    private AbilityTelegraphed RunUntilSign()
    {
        for (int step = 0; _signs.Count == 0; step++)
        {
            Assert.IsLessThan(40, step);
            Run(1);
        }
        return _signs[0];
    }

    // It falls for half a second and strikes the head, a step before it would be on the ground.
    [TestMethod]
    public void AShotFromAboveLandsAsItsSignEnds()
    {
        StartWithSign(enemyAt: 8, """
            "id": "comet", "targets": "point", "range": { "most": 15 },
            "do": [{ "delayed": { "telegraph": { "create": "mark", "seconds": 1.5 }, "do": [{ "shoot": { "what": "ball", "from": "above", "height": 10 } }] } }],
            "onHit": [{ "strike": { "harm": [{ "least": 10 }] } }]
            """);
        Assert.IsNull(_abilities.Use(_world, _user, Find("comet"), new(new NavigationPlace(new Vector3(8, 0, 0))), isOnce: true));
        AbilityTelegraphed sign = RunUntilSign();
        List<double> harm = RunDelayed(20);

        Assert.AreEqual((_user, 1.5f), (sign.User, sign.Seconds));
        AssertNear(new(8, 0, 0), sign.Point);
        Assert.AreEqual(10, harm.Sum());
        Assert.IsInRange(12, 14, harm.FindIndex(static one => one > 0));
        Assert.IsFalse(View.Exists(sign.Sign));
        Assert.IsFalse(IsStillToCome());
    }

    // The place is settled as the sign appears.
    [TestMethod]
    [DataRow("stays", 90, 100)]
    [DataRow("walks out", 100, 100)]
    [DataRow("another walks in", 90, 90)]
    [DataRow("the sign is removed", 100, 100)]
    public void WhoeverIsNoLongerInASignIsNotStruck(string what, double enemy, double other)
    {
        StartWithSign(enemyAt: 5, QuakeWith(""));
        EntityId beside = Create(5, z: 6);
        Run(1);
        Assert.IsNull(Use("quake", isOnce: true));
        AbilityTelegraphed sign = RunUntilSign();
        Run(4);
        List<AbilityTelegraphed> found = [];
        Simulation.Abilities.Abilities.FindTelegraphs(View, _enemy, found);
        Assert.AreEqual(sign.Sign, Assert.ContainsSingle(found).Sign);
        Assert.AreEqual(0.6f, found[0].Seconds, 0.001f);
        switch (what)
        {
            case "walks out":
                _world.PutBodies([new(_enemy, new NavigationPlace(new Vector3(5, 0, -6)))]);
                break;
            case "another walks in":
                _world.PutBodies([new(beside, new NavigationPlace(new Vector3(5, 0, 1)))]);
                break;
            case "the sign is removed":
                _world.Remove(sign.Sign);
                break;
        }
        Run(3);
        Simulation.Abilities.Abilities.FindTelegraphs(View, _enemy, found);
        Assert.HasCount(what is "walks out" or "the sign is removed" ? 0 : 1, found);
        Simulation.Abilities.Abilities.FindTelegraphs(View, found);
        Assert.HasCount(what == "the sign is removed" ? 0 : 1, found);
        Run(6);

        Assert.AreSequenceEqual((double[])[enemy, other], LifeOf([_enemy, beside]));
        Assert.IsFalse(IsStillToCome());
    }

    [TestMethod]
    public void NobodyStandsInASignThatIsAway()
    {
        StartWithSign(enemyAt: 5, QuakeWith(""));
        Assert.IsNull(Use("quake", isOnce: true));
        AbilityTelegraphed sign = RunUntilSign();
        List<AbilityTelegraphed> found = [];
        Simulation.Abilities.Abilities.FindTelegraphs(View, _enemy, found);
        Assert.HasCount(1, found);

        _world.Leave(sign.Sign);
        Run(1);
        Simulation.Abilities.Abilities.FindTelegraphs(View, _enemy, found);
        Assert.IsEmpty(found);
    }

    // Its second goes on meanwhile.
    [TestMethod]
    public void ASignThatWasAwayHasItsEffectWhenItWasToldTo()
    {
        StartWithSign(enemyAt: 5, QuakeWith(""));
        Assert.IsNull(Use("quake", isOnce: true));
        AbilityTelegraphed sign = RunUntilSign();
        _world.Leave(sign.Sign);
        Run(5);
        _world.Return(sign.Sign);
        Run(1);
        List<AbilityTelegraphed> found = [];
        Simulation.Abilities.Abilities.FindTelegraphs(View, _enemy, found);
        int left = (int)MathF.Round(Assert.ContainsSingle(found).Seconds * View.TicksPerSecond);
        Run(left - 1);
        Assert.AreEqual(100, EnemyLife);
        Run(1);
        Assert.AreEqual(90, EnemyLife);
    }

    // One of several is there until the last has ended, and can come back late.
    [TestMethod]
    [DataRow("", false, 100)]
    [DataRow("\"every\": 1, \"times\": 3,", true, 80)]
    public void NothingComesOfASignThatIsStillAwayAsItsTimeEnds(string members, bool comesBack, double life)
    {
        StartWithSign(enemyAt: 5, QuakeWith(members));
        Assert.IsNull(Use("quake", isOnce: true));
        AbilityTelegraphed sign = RunUntilSign();
        _world.Leave(sign.Sign);
        Run(15);
        Assert.AreEqual(comesBack, View.Exists(sign.Sign));
        if (comesBack)
        {
            _world.Return(sign.Sign);
        }
        Run(25);

        Assert.IsFalse(View.Exists(sign.Sign));
        Assert.AreEqual(life, EnemyLife);
        Assert.IsFalse(IsStillToCome());
    }

    [TestMethod]
    [DataRow("", 90)]
    [DataRow("\"until\": \"user\",", 100)]
    public void ASignGoesWithWhatIsStillToCome(string until, double life)
    {
        StartWithSign(enemyAt: 5, QuakeWith(until));
        Assert.IsNull(Use("quake", isOnce: true));
        AbilityTelegraphed sign = RunUntilSign();
        _world.Request(_life.Kill, new Kill(_user));
        Run(3);
        Assert.AreEqual(until.Length == 0, View.Exists(sign.Sign));
        Run(12);

        Assert.AreEqual(life, EnemyLife);
    }

    // A sign stands for 15 steps, the next follows after 5, and each shot leaves 5 before the end.
    [TestMethod]
    [DataRow(3, 1, 100)]
    [DataRow(12, 3, 90)]
    public void WithoutWhoeverShootsOnlyTheSignOfAShotOnItsWayStays(int deathAfter, int signs, double life)
    {
        StartWithSign(enemyAt: 8, """
            "id": "barrage", "targets": "point", "range": { "most": 15 },
            "do": [{ "delayed": { "every": 0.5, "times": 6, "telegraph": { "create": "mark", "seconds": 1.5 }, "do": [{ "shoot": { "what": "ball", "from": "above", "height": 10 } }] } }],
            "onHit": [{ "strike": { "harm": [{ "least": 10 }] } }]
            """);
        Assert.IsNull(_abilities.Use(_world, _user, Find("barrage"), new(new NavigationPlace(new Vector3(8, 0, 0))), isOnce: true));
        AbilityTelegraphed first = RunUntilSign();
        Run(deathAfter);
        _world.Request(_life.Kill, new Kill(_user));
        Run(2);

        List<AbilityTelegraphed> standing = [];
        Simulation.Abilities.Abilities.FindTelegraphs(View, standing);
        Assert.AreSequenceEqual(life < 100 ? [first.Sign] : [], standing.Select(static sign => sign.Sign));
        Run(30);
        Assert.HasCount(signs, _signs);
        Assert.AreEqual(life, EnemyLife);
        Assert.IsFalse(IsStillToCome());
    }

    [TestMethod]
    public void ASignForSomebodyOnAJumpIsWhereTheyComeDown()
    {
        StartWithSign(enemyAt: 5, QuakeWith(""));
        Assert.IsNull(Use("quake", isOnce: true));
        Run(3);
        _world.Attach(_enemy, new Jump(new NavigationPlace(new Vector3(5, 0, 6)), seconds: 1, height: 3));

        AssertNear(new(5, 0, 6), RunUntilSign().Point);
    }

    // The ground ends a metre behind the point.
    [TestMethod]
    public void WhatScattersComesDownWithinItsRadiusAndOnTheGround()
    {
        StartWithSign(enemyAt: 2, QuakeWith("\"every\": 0.1, \"times\": 60, \"scatter\": 4,"));
        Assert.IsNull(_abilities.Use(_world, _user, Find("quake"), new(new NavigationPlace(new Vector3(18.5f, 0, 0))), isOnce: true));
        Run(100);

        Assert.HasCount(60, _signs);
        float[] distances = [.. _signs.Select(static sign => Vector3.Distance(sign.Point, new(18.5f, 0, 0)))];
        Assert.IsLessThanOrEqualTo(4.01f, distances.Max());
        // Evenly over the circle, half of them are farther than 0.7 of the radius.
        Assert.IsGreaterThan(2, distances.Max());
        Assert.IsLessThan(2, distances.Min());
        Assert.IsLessThanOrEqualTo(20, _signs.Max(static sign => sign.Point.X));
    }

    [TestMethod]
    public void AnAreaPutsASignUnderEachWhomItCounts()
    {
        StartWithSign(enemyAt: 5, """
            "id": "pillars", "targets": "enemy", "range": { "most": 15 },
            "do": [{ "area": { "sphere": 5, "counts": "enemy", "do": [{ "delayed": { "telegraph": { "create": "mark", "seconds": 1 },
                "do": [{ "area": { "sphere": 1.5, "counts": "enemy", "do": [{ "strike": { "harm": [{ "least": 10 }] } }] } }] } }] } }]
            """);
        EntityId beside = Create(5, z: 4);
        Run(1);
        Assert.IsNull(Use("pillars", isOnce: true));
        RunUntilSign();
        Run(12);

        Assert.AreSequenceEqual((float[])[0, 4], [.. _signs.Select(static sign => MathF.Round(sign.Point.Z)).Order()]);
        Assert.AreSequenceEqual((double[])[90, 90], LifeOf([_enemy, beside]));
    }
}
