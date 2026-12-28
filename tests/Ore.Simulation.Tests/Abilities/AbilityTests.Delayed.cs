// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Navigation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Abilities;

public sealed partial class AbilityTests
{
    private const string Doom = """
        "id": "doom", "targets": ["enemy", "point"], "range": { "most": 15 }, LASTS
        "do": [{ "delayed": { "after": 0.5, "every": 0.3, "times": 3, UNTIL "do": [{ "strike": { "harm": [{ "least": "user.level * turn" }] } }] } }]
        """;

    private const string Barrage = """
        "id": "barrage", "targets": ["enemy", "point"], "range": { "most": 15 },
        "do": [{ "delayed": { "after": 1, "do": [{ "shoot": { "what": "ball", "count": "user.level" } }] } }], "onHit": [{ "strike": { "harm": [{ "least": "5 * user.level" }] } }]
        """;

    private static string DoomWith(string until, string lasts = "") =>
        Doom.Replace("LASTS", lasts, StringComparison.Ordinal).Replace("UNTIL", until.Length == 0 ? "" : $"\"until\": \"{until}\",", StringComparison.Ordinal);

    private bool IsStillToCome()
    {
        List<EntityId> left = [];
        View.FindRules<DelayedEffects>(left);
        return left.Count > 0;
    }

    // The harm in each step from the use on.
    private List<double> RunDelayed(int steps, Action<int>? before = null)
    {
        List<double> harm = [];
        for (int step = 0; step < steps; step++)
        {
            before?.Invoke(step);
            double life = EnemyLife;
            Run(1);
            harm.Add(life - EnemyLife);
        }
        return harm;
    }

    // The user is stronger once it has begun, which changes nothing.
    [TestMethod]
    public void WhatIsDelayedComesAtItsTimesWithTheNumbersOfItsBeginning()
    {
        Start(enemyAt: 5, DoomWith(""));
        _world.Attach(_user, new HarmBonus { Share = 1 });
        Run(1);
        Assert.IsNull(Use("doom", isOnce: true));
        RunUntil("used doom");
        _level = 9;
        List<double> harm = RunDelayed(20);

        int first = harm.FindIndex(static one => one > 0);
        Assert.AreEqual((4d, 8d, 12d), (harm[first], harm[first + 3], harm[first + 6]));
        Assert.AreEqual(24, harm.Sum());
        Assert.IsInRange(4, 5, first);
        Assert.IsFalse(IsStillToCome());
    }

    // It happens to the user or the target after the first of three times.
    [TestMethod]
    [DataRow("", "user dies", 12)]
    [DataRow("", "user is removed", 12)]
    [DataRow("user", "user dies", 2)]
    [DataRow("user", "user is removed", 2)]
    [DataRow("user", "user is away", 2)]
    [DataRow("user", "user is away for a while", 12)]
    [DataRow("target", "user dies", 12)]
    [DataRow("target", "target dies", 2)]
    [DataRow("", "target dies", 2)]
    [DataRow("", "target sleeps", 2)]
    public void WhatIsDelayedEndsWithWhomItNames(string until, string what, double harm)
    {
        Start(enemyAt: 5, DoomWith(until));
        Assert.IsNull(Use("doom", isOnce: true));
        RunUntil("used doom");
        while (EnemyLife == 100)
        {
            Run(1);
        }
        EntityId who = what.StartsWith("user", StringComparison.Ordinal) ? _user : _enemy;
        if (what.EndsWith("dies", StringComparison.Ordinal))
        {
            _world.Request(_life.Kill, new Kill(who));
        }
        else if (what.EndsWith("removed", StringComparison.Ordinal))
        {
            _world.Remove(who);
        }
        else
        {
            _world.Leave(who, keepsBonds: what.EndsWith("while", StringComparison.Ordinal));
        }
        Run(10);

        Assert.AreEqual(what == "target dies" ? 100 : harm, 100 - EnemyLife);
        Assert.IsFalse(IsStillToCome());
    }

    // An area goes on where the target was last while they are nowhere, and goes with them once they are back, such as after a journey.
    [TestMethod]
    public void AnAreaThatIsDelayedStaysWhereTheTargetWasUntilTheyAreBack()
    {
        Start(enemyAt: 5, """
            "id": "storm", "targets": "enemy", "range": { "most": 15 },
            "do": [{ "delayed": { "every": 0.5, "times": 3, "do": [{ "area": { "sphere": 2, "counts": "anybody", "do": [{ "strike": { "harm": [{ "least": 10 }] } }] } }] } }]
            """);
        EntityId beside = Create(5, z: 1);
        EntityId there = Create(-10);
        Run(1);
        Assert.IsNull(Use("storm", isOnce: true));
        RunUntil("used storm");
        _world.Leave(_enemy);
        Run(7);
        Assert.AreSequenceEqual((double[])[100, 90, 100], LifeOf([_enemy, beside, there]));
        _world.Return(_enemy);
        _world.PutBodies([new(_enemy, new NavigationPlace(new Vector3(-11, 0, 0)))]);
        Run(12);

        Assert.AreSequenceEqual((double[])[80, 90, 80], LifeOf([_enemy, beside, there]));
        Assert.IsFalse(IsStillToCome());
    }

    // The last of three times comes just as the 1.1 seconds end.
    [TestMethod]
    [DataRow(1.1, false, 12, false)]
    [DataRow(1.0, false, 6, false)]
    [DataRow(1.1, true, 0, false)]
    [DataRow(1.0, false, 6, true)]
    [DataRow(1.1, true, 0, true)]
    public void WhatIsDelayedUntilTheActionEndsComesOnlyWhileItLasts(double lasts, bool isStopped, double harm, bool isInArea)
    {
        string doom = DoomWith("action", FormattableString.Invariant($"\"lasts\": {lasts}, \"recovery\": 2,"));
        Start(enemyAt: 5, isInArea ? doom.Replace("[{ \"delayed\"", "[{ \"area\": { \"sphere\": 1, \"counts\": \"enemy\", \"do\": [{ \"delayed\"", StringComparison.Ordinal) + "} }]" : doom);
        Assert.IsNull(Use("doom", isOnce: true));
        RunUntil("used doom");
        if (isStopped)
        {
            _world.Attach(_user, new Holds("stunned"));
            _world.Request(_life.Kill, new Kill(_user));
        }
        Run(20);

        Assert.AreEqual(harm, 100 - EnemyLife);
    }

    // The use is over for want of what it holds after 0.7 seconds, and its recovery goes on.
    [TestMethod]
    public void WhatIsDelayedUntilTheActionEndsDoesNotGoOnThroughTheRecovery()
    {
        Start(enemyAt: 5, DoomWith("action", """ "lasts": 1.1, "recovery": 2, "leaves": { "attach": { "rule": "note" }, "until": "action", "seconds": 0.7 }, """));
        Assert.IsNull(Use("doom", isOnce: true));
        Run(20);

        Assert.AreEqual(2, 100 - EnemyLife);
    }

    // The user goes 5 m to the side once it has begun. Around the target or the point it lies on from where they were, and around the user from where they are.
    [TestMethod]
    [DataRow("target", false, "enemy ahead")]
    [DataRow("target", true, "enemy ahead")]
    [DataRow("user", false, "enemy across")]
    public void ALaneThatIsDelayedPointsFromWhereTheUserWasOrIs(string around, bool isAtPoint, string reached)
    {
        Start(enemyAt: 5, $$"""
            "id": "lance", "targets": ["enemy", "point"], "range": { "most": 15 },
            "do": [{ "delayed": { "after": 1, "do": [{ "area": { "around": "{{around}}", "length": 12, "width": 1, "counts": "enemy", "do": [{ "strike": { "harm": [{ "least": 10 }] } }] } }] } }]
            """);
        (string Name, EntityId Who)[] all = [("enemy", _enemy), ("ahead", Create(9)), ("across", Create(7.5f, z: 2.5f))];
        Run(1);
        Assert.IsNull(_abilities.Use(_world, _user, Find("lance"), isAtPoint ? new(new NavigationPlace(new Vector3(5, 0, 0))) : new(_enemy), isOnce: true));
        RunUntil("used lance");
        _world.PutBodies([new(_user, new NavigationPlace(new Vector3(0, 0, -5)))]);
        Run(13);

        Assert.AreEqual(reached, string.Join(' ', all.Where(one => View.Get(one.Who, _life) < 100).Select(static one => one.Name)));
    }

    // At a point 1 m away on the ground it would soon be below it.
    [TestMethod]
    public void ALaneInADirectionThatIsDelayedIsLevel()
    {
        Start(enemyAt: 8, Lance.Replace("[{ \"area\"", "[{ \"delayed\": { \"after\": 1, \"do\": [{ \"area\"", StringComparison.Ordinal) + "} }]");
        Assert.IsNull(_abilities.Use(_world, _user, Find("lance"), new(new NavigationPlace(new Vector3(1, 0, 0))), isOnce: true));
        Run(16);

        Assert.AreEqual(90, EnemyLife);
    }

    // The user goes 3 m to the side before the shots leave, and is stronger by then.
    [TestMethod]
    [DataRow("walks", 80)]
    [DataRow("dies", 100)]
    [DataRow("is removed", 100)]
    public void ShotsThatAreDelayedLeaveFromWhereTheUserIsWithTheNumbersOfTheBeginning(string what, double left)
    {
        Start(enemyAt: 5, Barrage);
        Assert.IsNull(Use("barrage", isOnce: true));
        RunUntil("used barrage");
        _level = 9;
        if (what == "walks")
        {
            _world.PutBodies([new(_user, new NavigationPlace(new Vector3(0, 0, 3)))]);
        }
        else if (what == "dies")
        {
            _world.Request(_life.Kill, new Kill(_user));
        }
        else
        {
            _world.Remove(_user);
        }
        Run(9);
        Assert.AreEqual(100, EnemyLife);
        List<EntityId> shots = [];
        for (int step = 0; step < 12; step++)
        {
            Run(1);
            if (shots.Count == 0)
            {
                View.FindRules<AbilityShot>(shots);
                Assert.IsTrue(shots.All(shot => View.GetProjectile(View.GetOwner(shot)).Position.Z > 1));
            }
        }

        Assert.AreEqual(left, EnemyLife);
        Assert.HasCount(what == "walks" ? 2 : 0, shots);
    }

    [TestMethod]
    public void AShotThatIsDelayedSeveralTimesLeavesEachTimeFromWhereTheUserIsAndNotOnceTheyAreDead()
    {
        Start(enemyAt: 5, """
            "id": "waves", "targets": "enemy", "range": { "most": 15 },
            "do": [{ "delayed": { "every": 1, "times": 3, "do": [{ "shoot": { "what": "ball" } }] } }], "onHit": [{ "strike": { "harm": [{ "least": 10 }] } }]
            """);
        Assert.IsNull(Use("waves", isOnce: true));
        RunUntil("used waves");
        List<int> sides = [];
        HashSet<EntityId> seen = [];
        List<EntityId> shots = [];
        foreach (float side in new[] { 3f, -3f, 3f })
        {
            _world.PutBodies([new(_user, new NavigationPlace(new Vector3(0, 0, side)))]);
            if (seen.Count == 2)
            {
                _world.Request(_life.Kill, new Kill(_user));
            }
            for (int step = 0; step < 10; step++)
            {
                Run(1);
                shots.Clear();
                View.FindRules<AbilityShot>(shots);
                sides.AddRange(shots.Where(seen.Add).Select(shot => MathF.Sign(View.GetProjectile(View.GetOwner(shot)).Position.Z)));
            }
        }
        Run(10);

        Assert.AreSequenceEqual((int[])[1, -1], sides);
        Assert.AreEqual(80, EnemyLife);
        Assert.IsFalse(IsStillToCome());
    }

    [TestMethod]
    public void ManyBeatsGoOnAfterTheDeathOfTheUser()
    {
        Start(enemyAt: 5, """
            "id": "curse", "targets": "enemy", "range": { "most": 15 },
            "do": [{ "delayed": { "every": 0.2, "times": 40, "do": [{ "strike": { "harm": [{ "least": 1 }] } }] } }]
            """);
        Assert.IsNull(Use("curse", isOnce: true));
        for (int step = 0; step < 50 && EnemyLife > 90; step++)
        {
            Run(1);
        }
        _world.Request(_life.Kill, new Kill(_user));
        Run(70);

        Assert.AreEqual(60, EnemyLife);
        Assert.IsFalse(IsStillToCome());
    }

    // Three stand in the area. After the first of four times one walks out, and after the second one dies and somebody walks in.
    [TestMethod]
    [DataRow("\"do\": [AREA]", "")]
    [DataRow("\"do\": [AREA]", "\"speed\": 30,")]
    [DataRow("\"do\": [{ \"shoot\": { \"what\": \"ball\" } }], \"onHit\": [AREA]", "")]
    public void WhatIsDelayedForEachInAnAreaGoesOnWithThem(string list, string speed)
    {
        Start(enemyAt: 5, "\"id\": \"plague\", \"targets\": \"enemy\", \"range\": { \"most\": 15 }, " + list.Replace("AREA", $$"""
            { "area": { "sphere": 3, {{speed}} "counts": "enemy", "do": [{ "delayed": { "every": 1, "times": 4, "do": [{ "strike": { "harm": [{ "least": "user.level" }] } }] } }] } }
            """, StringComparison.Ordinal));
        (EntityId walks, EntityId dies, EntityId comes) = (Create(6), Create(5, z: 1.5f), Create(-10));
        float level = _level;
        Run(1);
        Assert.IsNull(Use("plague", isOnce: true));
        // Without the save and load of each Run, after which each has numbers of its own.
        for (int step = 0; !_told.Contains("used plague"); step++)
        {
            Assert.IsLessThan(20, step);
            _world.Step();
            _world.Events.Deliver();
        }
        _level = 9;
        for (int step = 0; step < 5; step++)
        {
            _world.Step();
        }
        List<EntityId> begun = [];
        View.FindRules<DelayedEffects>(begun);
        Assert.HasCount(3, begun);
        Assert.ContainsSingle(begun.Select(one => ((DelayedEffects)View.GetParameters(one)).Kept).Distinct(ReferenceEqualityComparer.Instance));
        Run(10);
        _world.PutBodies([new(walks, new NavigationPlace(new Vector3(-11, 0, 0)))]);
        Run(10);
        double before = View.Get(dies, _life);
        _world.Request(_life.Kill, new Kill(dies));
        _world.PutBodies([new(comes, new NavigationPlace(new Vector3(5, 0, -1)))]);
        Run(30);

        Assert.AreEqual(100 - (2 * level), before);
        Assert.AreSequenceEqual((double[])[100 - (4 * level), 100 - (4 * level), 100], LifeOf([_enemy, walks, comes]));
        Assert.IsFalse(IsStillToCome());
    }

    [TestMethod]
    public void AShotThatIsDelayedForEachInAnAreaFliesAtEach()
    {
        Start(enemyAt: 5, """
            "id": "volley", "targets": "enemy", "range": { "most": 15 }, "onHit": [{ "strike": { "harm": [{ "least": 10 }] } }],
            "do": [{ "area": { "sphere": 4, "counts": "enemy", "do": [{ "delayed": { "after": 1, "do": [{ "shoot": { "what": "ball" } }] } }] } }]
            """);
        EntityId beside = Create(5, z: 3);
        Run(1);
        Assert.IsNull(Use("volley", isOnce: true));
        RunUntil("used volley");
        Run(9);
        Assert.AreSequenceEqual((double[])[100, 100], LifeOf([_enemy, beside]));
        Run(8);

        Assert.AreSequenceEqual((double[])[90, 90], LifeOf([_enemy, beside]));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AShotThatIsDelayedBeginsWhereItsTargetWasAlsoOnceTheyAreDeadOrGone(bool isGone)
    {
        Start(enemyAt: 8, """
            "id": "burst", "targets": "enemy", "range": { "most": 15 },
            "do": [{ "delayed": { "after": 0.5, "do": [{ "shoot": { "what": "ball", "from": "target", "to": "nearest", "within": 5 } }] } }], "onHit": [{ "strike": { "harm": [{ "least": 10 }] } }]
            """);
        EntityId other = Create(11);
        Assert.IsNull(Use("burst", isOnce: true));
        RunUntil("used burst");
        if (isGone)
        {
            _world.Remove(_enemy);
        }
        else
        {
            _world.Request(_life.Kill, new Kill(_enemy));
        }
        Run(12);

        Assert.AreEqual(90, View.Get(other, _life));
    }

    [TestMethod]
    public void AShotFromAboveCanComeDownLaterOnAPoint()
    {
        Start(enemyAt: 8, """
            "id": "comet", "targets": "point", "range": { "most": 15 },
            "do": [{ "delayed": { "after": 1, "do": [{ "shoot": { "what": "ball", "from": "above", "height": 10 } }] } }], "onHit": [{ "strike": { "harm": [{ "least": 10 }] } }]
            """);
        Assert.IsNull(_abilities.Use(_world, _user, Find("comet"), new(new NavigationPlace(new Vector3(8, 0, 0))), isOnce: true));
        RunUntil("used comet");
        Run(9);
        Assert.AreEqual(100, EnemyLife);
        Run(12);

        Assert.AreEqual(90, EnemyLife);
    }

    // In a chain the turn is that of the chain, and its own numbers read the one of the delay.
    [TestMethod]
    public void AChainThatIsDelayedHasItsOwnTurns()
    {
        EntityId[] row = StartRow("""
            "id": "zaps", "targets": "enemy", "range": { "most": 8 }, "do": [{ "delayed": { "every": 1, "times": 2, "do": [
                { "chain": { "most": "turn", "within": 3.2, "counts": "enemy", "do": [{ "strike": { "harm": [{ "least": "5 * turn" }] } }] } }] } }]
            """);
        Assert.IsNull(Use("zaps", isOnce: true));
        Run(35);

        Assert.AreSequenceEqual((double[])[90, 90, 100], LifeOf(row));
    }

    [TestMethod]
    public void WhereAShotEndsAnAreaCanFollowLater()
    {
        Start(enemyAt: 5, """
            "id": "mine", "targets": "enemy", "range": { "most": 15 }, "do": [{ "shoot": { "what": "ball" } }],
            "onHit": [{ "delayed": { "after": 1, "do": [{ "area": { "sphere": "user.level", "counts": "anybody", "do": [{ "strike": { "harm": [{ "least": "5 * user.level" }] } }] } }] } }]
            """);
        Assert.IsNull(Use("mine", isOnce: true));
        RunUntil("used mine");
        _world.Remove(_user);
        Run(10);
        Assert.AreEqual(100, EnemyLife);
        Run(8);

        Assert.AreEqual(90, EnemyLife);
    }

    private const string Later = "\"targets\": \"self\", \"do\": [{ \"delayed\": { ";
    private const string GivesMana = "\"do\": [{ \"gives\": { \"mana\": 1 }, \"to\": \"user\" }]";

    [TestMethod]
    public void WrongDelayIsAProblem() => AssertEachIsAProblem(
        [
            new($$""" {{Later}}{{GivesMana}} } }] """, "needs 'after'"),
            new($$""" {{Later}}"after": 1, "every": 1, {{GivesMana}} } }] """, "go together"),
            new($$""" {{Later}}"after": -1, {{GivesMana}} } }] """, "'after' is not below 0"),
            new($$""" {{Later}}"every": 0, "times": 2, {{GivesMana}} } }] """, "above 0"),
            new($$""" {{Later}}"every": 1, "times": 1001, {{GivesMana}} } }] """, "from 1 to 1000."),
            new($$""" {{Later}}"every": 1, "times": 33, "do": [{ "area": { "sphere": 1, "counts": "self", "do": [{ "gives": { "mana": "turn" }, "to": "user" }] } }] } }] """, "from 1 to 32 where something in 'do' reads 'turn'"),
            new($$""" {{Later}}"after": 1, "do": [] } }] """, "does nothing"),
            new($$""" {{Later}}"after": 1, "until": "death", {{GivesMana}} } }] """, "no end 'death'"),
            new($$""" {{Later}}"after": 1, "until": "action", {{GivesMana}} } }] """, "'lasts' goes with"),
            new($$""" {{Later}}"after": "turn", {{GivesMana}} } }] """, "only within a 'chain' or a 'delayed'"),
            new($$""" {{Later}}"after": 1, "do": [{ "delayed": { "after": 1, {{GivesMana}} } }] } }] """, "another 'delayed'"),
            new($$""" {{Later}}"after": 1, "do": [{ "area": { "sphere": 1, "counts": "self", "do": [{ "delayed": { "after": 1, {{GivesMana}} } }] } }] } }] """, "not in another 'delayed', also not in an 'area' there"),
            new($$""" "targets": "self", "lasts": 1, "do": [{ "area": { "sphere": 1, "speed": 5, "counts": "self", "do": [{ "delayed": { "after": 1, "until": "action", {{GivesMana}} } }] } }] """, "goes on without the action"),
            new(""" "targets": "point", "range": { "most": 5 }, "do": [{ "delayed": { "after": 1, "do": [{ "strike": { "harm": [{ "least": 1 }] } }] } }] """, "only for points"),
            new(""" "targets": "self", "do": [{ "shoot": { "what": "ball" } }], "onHit": [{ "delayed": { "after": 1, "do": [{ "shoot": { "what": "ball" } }] } }] """, "stands in 'onHit' itself"),
            new($$""" {{Later}}"after": 1, "scatter": 0, "do": [{ "area": { "sphere": 1, "counts": "anybody", "do": [{ "gives": { "mana": 1 }, "to": "user" }] } }] } }] """, "'scatter' is above 0"),
            new($$""" {{Later}}"telegraph": { "create": "aura", "seconds": 0 }, "do": [{ "area": { "sphere": 1, "counts": "anybody", "do": [{ "gives": { "mana": 1 }, "to": "user" }] } }] } }] """, "are above 0"),
            new($$""" {{Later}}"telegraph": { "create": "wolf", "seconds": 1 }, "do": [{ "area": { "sphere": 1, "counts": "anybody", "do": [{ "gives": { "mana": 1 }, "to": "user" }] } }] } }] """, "'wolf' is no sign"),
            new($$""" {{Later}}"scatter": 2, "do": [{ "area": { "sphere": 1, "counts": "anybody", "do": [{ "gives": { "mana": 1 }, "to": "user" }] } }] } }] """, "or a 'telegraph'"),
            new(""" "id": "a", "targets": "self", "do": [{ "area": { "sphere": 3, "counts": "anybody", "do": [{ "delayed": { "after": 1, "do": [{ "releases": "a" }] } }] } }] """, "neither in an 'area' nor in a 'chain'"),
            new($$""" {{Later}}"after": 1, "scatter": 2, "do": [{ "area": { "around": "user", "sphere": 1, "counts": "anybody", "do": [{ "gives": { "mana": 1 }, "to": "user" }] } }] } }] """, "without 'around' of 'user'"),
            new(""" "targets": "enemy", "range": { "most": 5 }, "do": [{ "delayed": { "after": 1, "scatter": 2, "do": [{ "strike": { "harm": [{ "least": 1 }] } }] } }] """, "at a place and has no target"),
        ]);

    private const string Fails = """{ "command": "fails", "who": "target" }""";

    // What it leaves on the ground or in the air is counted among the entities, seen or not.
    [TestMethod]
    [DataRow("\"do\": [{ \"delayed\": { \"after\": 0.3, \"every\": 0.3, \"times\": 3, \"do\": [FAILS] } }]", DisplayName = "Delayed")]
    [DataRow("\"do\": [{ \"delayed\": { \"telegraph\": { \"create\": \"mark\", \"seconds\": 0.5 }, \"do\": [{ \"area\": { \"sphere\": 2, \"counts\": \"fragile\", \"do\": [HIT] } }] } }]", DisplayName = "Telegraphed")]
    [DataRow("\"do\": [{ \"chain\": { \"most\": 2, \"within\": 3, \"counts\": \"enemy\", \"do\": [FAILS] } }]", DisplayName = "Chain")]
    [DataRow("\"do\": [{ \"area\": { \"sphere\": 3, \"counts\": \"fragile\", \"speed\": 10, \"do\": [HIT] } }]", DisplayName = "Spreading area")]
    [DataRow("\"leaves\": { \"create\": \"wolf\", \"after\": 0.5, \"seconds\": 1 }", DisplayName = "Comes later")]
    public void NothingIsLeftOfWhatAFunctionOfTheGameHasBrokenOff(string members)
    {
        StartWithSign(enemyAt: 5, """ "id": "tried", "targets": "enemy", "range": { "most": 8 }, """ + members.Replace("FAILS", Fails, StringComparison.Ordinal).Replace("HIT", """{ "strike": { "harm": [{ "least": 1 }] } }""", StringComparison.Ordinal));
        int before = _world.Store.Count;
        (_throwsOnError, _world.ThrowsOnRuleError, _fails) = (false, false, true);
        Assert.IsNull(Use("tried", isOnce: true));
        int errors = 0;
        for (int step = 0; step < 40; step++)
        {
            _world.Step();
            errors += _world.Errors.Count;
        }
        Assert.AreEqual(1, errors);
        Assert.AreEqual(before, _world.Store.Count);
    }

    [TestMethod]
    public void AnAbilityThatRepeatsIsPaidForOnceIfItThrows()
    {
        Start(enemyAt: 5, $$""" "id": "tried", "targets": "enemy", "range": { "most": 8 }, "costs": { "mana": 5 }, "windUp": 0.3, "repeats": true, "do": [{{Fails}}] """);
        (_throwsOnError, _world.ThrowsOnRuleError) = (false, false);
        Assert.IsNull(Use("tried"));
        Run(40);
        AssertTold("started tried", "used tried", "ended tried: Failed", "refused tried: ore:failed");
        Assert.AreEqual(45, Mana);
    }

    [TestMethod]
    public void AnApproachThatHasThrownIsNoMissingWay()
    {
        Start(enemyAt: 8, """ "id": "tried", "targets": "enemy", "range": { "most": 1 }, "takesPlace": true, "windUp": 0.3, "isCosmetic": true """);
        Assert.IsNull(Use("tried"));
        List<EntityId> found = [];
        View.FindRules<Approach>(found);
        _world.End(Assert.ContainsSingle(found), EndReason.Failed, Refusal.Failed);
        Run(1);
        AssertTold("refused tried: ore:failed");
    }
}
