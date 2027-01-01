// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text;
using Ore.Navigation;
using Ore.Physics;
using Ore.Physics.Bepu;
using Ore.Physics.Shapes;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Tests.Abilities;

public sealed partial class AbilityTests
{
    private const string Fireball = """
        "id": "fireball", "targets": ["enemy", "point"], "range": { "most": 15 }, "windUp": 0.2, "costs": { "mana": 20 },
        "do": [{ "shoot": { "what": "ball" } }],
        "onHit": [{ "area": { "sphere": "1 + user.level", "counts": "enemy", "atEdge": 0.5, "do": [{ "strike": { "harm": [{ "kind": "fire", "least": 20 }] } }] } }]
        """;

    [TestMethod]
    public void WrongShotOrRestIsAProblem() => AssertEachIsAProblem(
        [
            new(""" "do": [{ "shoot": { "what": "ball" } }] """, "goes with 'shoot'"),
            new(""" "do": [{ "shoot": { "what": "wolf" } }], "onHit": [{ "strike": { "harm": [{ "least": 1 }] } }] """, "no 'projectile'"),
            new(""" "windUp": 1 """, "It does nothing"),
            new(""" "isCosmetic": true, "do": [{ "attach": { "rule": "note" }, "to": "user" }] """, "without 'do'"),
            new(""" "lasts": 2, "leaves": { "attach": { "rule": "note" }, "until": "user" } """, "'action'"),
            new(""" "leaves": { "create": "wolf" } """, "Nothing ends it"),
            new(""" "leaves": { "create": "wolf", "until": "user", "to": "target" } """, "who gets what 'attach' gives"),
            new(""" "leaves": { "create": "wolf", "until": "user", "atLimit": "replacesOldest" } """, "at the 'limit'"),
            new(""" "do": [{ "attach": { "rule": "abilities:change", "what": "costs", "share": -0.5 }, "to": "user" }] """, "no number 'costs' to change. They have range, cost"),
            new(""" "do": [{ "attach": { "rule": "abilities:change", "what": "cost", "marks": ["fier"], "share": -0.5 }, "to": "user" }] """, "has the mark 'fier', so nothing"),
            new(""" "id": "laid", "marks": ["hand"], "do": [{ "attach": { "rule": "abilities:replaces-next-use", "ability": "laid", "of": ["hand"] }, "to": "user" }] """, "that repeats has the mark 'hand'"),
            new(""" "on": "strikes", "hits": { "exceptMarks": ["spel"] }, "do": [{ "attach": { "rule": "note" }, "to": "user" }] """, "has the mark 'spel', so no blow"),
            new(""" "do": [{ "attach": { "rule": "ore:lift", "height": 1, "seconds": 2, "moveRange": 5 }, "to": "user" }] """, "goes with a 'moveSpeed'"),
            new(""" "leaves": { "attach": { "rule": "note" }, "until": "user", "placement": { "most": 5 } } """, "nobody carries"),
            new(""" "leaves": { "create": "wolf", "until": "user", "placement": { "least": 6, "most": 5 } } """, "not below 'least'"),
            new(""" "leaves": { "create": "wolf", "until": "user", "placement": { "most": 5, "directions": 33 } } """, "from 1 to 32"),
            new(""" "leaves": { "create": "wolf", "until": "user", "placement": { "most": "target.level" } } """, "without a target"),
            new(""" "do": [{ "area": { "sphere": "target.level", "counts": "enemy", "do": [{ "attach": { "rule": "note" }, "to": "target" }] } }] """, "size of an area"),
            new(""" "do": [{ "shoot": { "what": "ball", "every": -1 } }], "onHit": [{ "attach": { "rule": "note" }, "to": "user" }] """, "'every' is not below 0"),
            new(""" "isImmediate": true, "do": [{ "shoot": { "what": "ball", "every": 1 } }], "onHit": [{ "attach": { "rule": "note" }, "to": "user" }] """, "without 'every'"),
            new(""" "do": [{ "shoot": { "what": "ball", "every": 1 } }, { "shoot": { "what": "ball", "every": 1 } }], "onHit": [{ "attach": { "rule": "note" }, "to": "user" }] """, "Only one 'shoot'"),
            new(""" "attachmentPoint": "nose", "do": [{ "attach": { "rule": "note" }, "to": "user" }] """, "attachment point 'nose'"),
            new(""" "seenFrom": "eyes", "do": [{ "attach": { "rule": "note" }, "to": "user" }] """, "goes with 'needsSight'"),
            new(""" "needsSight": "not target.is_wet", "do": [{ "attach": { "rule": "note" }, "to": "user" }] """, "can read only the 'user'"),
            new(""" "needsSight": 1, "do": [{ "attach": { "rule": "note" }, "to": "user" }] """, "true, false or the text of a condition"),
            new(""" "do": [{ "shoot": { "what": "ball", "elevation": 91 } }], "onHit": [{ "attach": { "rule": "note" }, "to": "user" }] """, "from -90 to 90"),
            new(""" "do": [{ "shoot": { "what": "ball", "strays": { "chance": 0.5 } } }], "onHit": [{ "attach": { "rule": "note" }, "to": "user" }] """, "needs 'sideways' or 'upward'"),
            new(""" "do": [{ "shoot": { "what": "ball", "strays": { "upward": "target.level" } } }], "onHit": [{ "attach": { "rule": "note" }, "to": "user" }] """, "how they stray"),
            new(""" "do": [{ "shoot": { "what": "ball" } }], "onHit": [{ "shoot": { "what": "ball", "strays": { "sideways": 5 } } }] """, "without 'strays'"),
            new(""" "do": [{ "shoot": { "what": "ball", "from": "target" } }], "onHit": [{ "attach": { "rule": "note" }, "to": "user" }] """, "needs 'to' of 'nearest'"),
            new(""" "do": [{ "shoot": { "what": "ball", "to": "nearest" } }], "onHit": [{ "attach": { "rule": "note" }, "to": "user" }] """, "needs 'within'"),
            new(""" "do": [{ "shoot": { "what": "ball", "within": 3 } }], "onHit": [{ "attach": { "rule": "note" }, "to": "user" }] """, "go with 'to' of 'nearest'"),
            new(""" "do": [{ "shoot": { "what": "ball", "to": "nearest", "within": 3, "spread": 10 } }], "onHit": [{ "attach": { "rule": "note" }, "to": "user" }] """, "without 'every', 'spread'"),
            new(""" "do": [{ "shoot": { "what": "ball", "to": "nearest", "within": "target.level" } }], "onHit": [{ "attach": { "rule": "note" }, "to": "user" }] """, "how far they look"),
            new(""" "do": [{ "shoot": { "what": "ball" }, "to": "target" }], "onHit": [{ "attach": { "rule": "note" }, "to": "user" }] """, "stands within it"),
            new(""" "do": [{ "shoot": { "what": "ball" } }], "onHit": [{ "shoot": { "what": "ball", "from": "target", "to": "nearest", "within": 3 } }] """, "without 'from'"),
            new(""" "do": [{ "shoot": { "what": "ball", "attachmentPoint": "nose" } }], "onHit": [{ "attach": { "rule": "note" }, "to": "user" }] """, "attachment point 'nose'"),
            new(""" "do": [{ "shoot": { "what": "ball", "to": "among" } }], "onHit": [{ "attach": { "rule": "note" }, "to": "user" }] """, "'among' needs 'within'"),
            new(""" "do": [{ "shoot": { "what": "ball", "to": "nearest", "within": 3, "most": 2 } }], "onHit": [{ "attach": { "rule": "note" }, "to": "user" }] """, "'most' goes with"),
            new(""" "do": [{ "shoot": { "what": "ball", "from": "above" } }], "onHit": [{ "attach": { "rule": "note" }, "to": "user" }] """, "needs 'height'"),
            new(""" "do": [{ "shoot": { "what": "ball", "slant": 10 } }], "onHit": [{ "attach": { "rule": "note" }, "to": "user" }] """, "go with 'from' of 'above'"),
            new(""" "do": [{ "shoot": { "what": "ball", "orbits": { "radius": 2 }, "spread": 10 } }], "onHit": [{ "attach": { "rule": "note" }, "to": "user" }] """, "aimed at nobody"),
            new(""" "do": [{ "shoot": { "what": "ball", "orbits": { "radius": 0.1 } } }], "onHit": [{ "attach": { "rule": "note" }, "to": "user" }] """, "at least 0.2 m at the speed of 'ball'"),
            new(""" "do": [{ "shoot": { "what": "ball", "limit": 3 } }], "onHit": [{ "attach": { "rule": "note" }, "to": "user" }] """, "'limit' goes with 'orbits'"),
            new(""" "do": [{ "gives": { "mana": "maker.power" }, "to": "user" }] """, "only with \"source\": \"maker\""),
            new(""" "do": [{ "releases": "spark" }] """, "no ability whose shots have 'orbits'"),
            new(""" "do": [{ "area": { "sphere": 3, "counts": "enemy", "do": [{ "delayed": { "after": 1, "do": [{ "shoot": { "what": "ball", "orbits": { "radius": 2 } } }] } }] } }], "onHit": [{ "attach": { "rule": "note" }, "to": "user" }] """, "area"),
            new(""" "ai": { "aimsAt": "self" }, "do": [{ "attach": { "rule": "note" }, "to": "user" }] """, "'self' is a point on the ground"),
            new(""" "id": "a", "ai": { "if": "user.circling(a) < 1" }, "do": [{ "attach": { "rule": "note" }, "to": "user" }] """, "so nothing of it circles"),
            new(""" "do": [{ "shoot": { "what": "ball" } }], "onHit": [{ "shoot": { "what": "ball", "orbits": { "radius": 2 } } }] """, "without 'orbits'"),
            new(""" "do": [{ "shoot": { "what": "ball", "from": "above", "height": 10, "spread": 10 } }], "onHit": [{ "attach": { "rule": "note" }, "to": "user" }] """, "comes down on its target"),
            new(""" "do": [{ "shoot": { "what": "ball", "from": "above", "height": 10, "to": "nearest", "within": 3 } }], "onHit": [{ "attach": { "rule": "note" }, "to": "user" }] """, "'to' of 'target' or 'among'"),
            new(""" "do": [{ "shoot": { "what": "ball", "from": "above", "height": 41 } }], "onHit": [{ "attach": { "rule": "note" }, "to": "user" }] """, "flies 40 m in its time"),
            new(""" "do": [{ "shoot": { "what": "ball" } }], "onHit": [{ "shoot": { "what": "ball", "from": "above", "height": 10 } }] """, "without 'from'"),
            new(""" "do": [{ "shoot": { "what": "ball", "count": "3 * random" } }], "onHit": [{ "attach": { "rule": "note" }, "to": "user" }] """, "only in the 'prefers'"),
            new(""" "do": [{ "chain": { "most": 2, "within": 3, "counts": "enemy", "when": "random < 0.5", "do": [{ "attach": { "rule": "note" }, "to": "target" }] } }] """, "only in the 'prefers'"),
            new(""" "do": [{ "shoot": { "what": "ball", "from": "muzle" } }], "onHit": [{ "attach": { "rule": "note" }, "to": "user" }] """, "'muzle' is not a thing of a level"),
            new(""" "do": [{ "shoot": { "what": "ball", "from": [1, 2] } }], "onHit": [{ "attach": { "rule": "note" }, "to": "user" }] """, "A list of 3 numbers"),
            new(""" "do": [{ "shoot": { "what": "ball", "from": "muzzle", "attachmentPoint": "tip" } }], "onHit": [{ "attach": { "rule": "note" }, "to": "user" }] """, "attachment"),
            new(""" "do": [{ "shoot": { "what": "ball", "from": "muzzle", "orbits": { "radius": 2 } } }], "onHit": [{ "attach": { "rule": "note" }, "to": "user" }] """, "aimed at nobody"),
            new(""" "do": [{ "shoot": { "what": "ball", "to": "nearest", "within": 3, "needsSight": true } }], "onHit": [{ "attach": { "rule": "note" }, "to": "user" }] """, "'needsSight' of a 'shoot' goes with"),
            new(""" "do": [{ "shoot": { "what": "ball", "to": "among", "within": 3, "prefers": { "late": "turn" } } }], "onHit": [{ "attach": { "rule": "note" }, "to": "user" }] """, "turn"),
            new(""" "do": [{ "shoot": { "what": "ball" } }], "onHit": [{ "shoot": { "what": "ball", "to": "among", "within": 3 } }] """, "not 'among' several"),
            new(""" "do": [{ "shoot": { "what": "ball" } }], "onHit": [{ "shoot": { "what": "ball", "leads": true } }] """, "'leads' goes with that"),
            new(""" "do": [{ "shoot": { "what": "ball", "again": true } }], "onHit": [{ "attach": { "rule": "note" }, "to": "user" }] """, "only where it stands in the 'onHit'"),
            new(""" "do": [{ "shoot": { "what": "ball" } }], "onHit": [{ "shoot": { "what": "ball", "every": 1 } }] """, "without 'every'"),
            new(""" "do": [{ "shoot": { "what": "ball" } }], "onHit": [{ "shoot": { "what": "ball", "onHit": [{ "shoot": { "what": "ball" } }] } }] """, "stands in 'onHit' itself"),
            new(""" "do": [{ "shoot": { "what": "ball" } }], "onHit": [{ "area": { "sphere": 1, "counts": "self", "do": [{ "shoot": { "what": "ball" } }] } }] """, "stands in 'onHit' itself"),
        ],
        static members => $$"""{{members}}, "targets": "self" """);

    private EntityId CreateMuzzle(Vector3 at) =>
        _world.Create(new NewEntity { Name = new("muzzle"), Volume = new Volume(VolumeShape.Box(new Vector3(0.5f)), at) });

    private static string Statue(string shoot, string members = "") => $$"""
        "id": "statue", "targets": ["self", "enemy"], "range": { "most": 15 }, {{members}} "do": [{{shoot}}], "onHit": [{ "strike": { "harm": [{ "least": 10 }] } }]
        """;

    // The wall is between the user and the enemy, and somebody else is nearer to the muzzle.
    [TestMethod]
    [DataRow("{ \"shoot\": { \"what\": \"ball\", \"from\": \"muzzle\" } }", true, 90, 100)]
    [DataRow("{ \"shoot\": { \"what\": \"ball\", \"from\": [8, 1, 6] } }", true, 90, 100)]
    [DataRow("{ \"shoot\": { \"what\": \"ball\", \"from\": \"muzzle\", \"to\": \"nearest\", \"within\": 9 } }", false, 100, 90)]
    [DataRow("{ \"shoot\": { \"what\": \"ball\", \"from\": \"muzzle\", \"to\": \"among\", \"most\": 1, \"within\": 15 } }", false, 90, 100)]
    [DataRow("{ \"area\": { \"around\": \"user\", \"sphere\": 15, \"counts\": \"enemy\", \"do\": [{ \"shoot\": { \"what\": \"ball\", \"from\": \"muzzle\" } }] } }", false, 90, 90)]
    public void AShotFromAPlaceIsThatOfItsUserWhoNeitherWalksNorSees(string effect, bool isAtEnemy, double enemy, double other)
    {
        using BepuSolidGround ground = new();
        SolidObstacles solids = new(ground);
        _physics = new(solids);
        solids.Set(7, new BoxShape(new(0.2f, 20, 2), Quaternion.Identity), new(4, 0, 0));
        Start(enemyAt: 8, Statue(effect, "\"needsSight\": true,"));
        EntityId near = Create(11, z: 6);
        CreateMuzzle(new(8, 1, 6));
        Run(1);
        Assert.IsNull(_abilities.Use(_world, _user, Find("statue"), new(isAtEnemy ? _enemy : _user), isOnce: true));
        RunUntil("used statue");
        List<EntityId> flying = [];
        View.FindProjectiles(default, 100, flying);
        foreach (EntityId shot in flying)
        {
            Assert.AreEqual(_user, View.GetProjectile(shot).Shooter);
        }
        Run(15);

        Assert.AreEqual((enemy, other), (EnemyLife, View.Get(near, _life)));
        Assert.AreEqual(Vector3.Zero, View.GetPlace(_user).Position);
    }

    // By the distance alone it would be the first each time. Each use begins anew from a world that has been saved and loaded.
    [TestMethod]
    [DataRow("{ \"shoot\": { \"what\": \"ball\", \"from\": \"muzzle\", \"to\": \"among\", \"most\": 1, \"within\": 12, \"prefers\": { \"drawn\": \"random\" } } }", true)]
    [DataRow("{ \"chain\": { \"most\": 2, \"within\": 12, \"counts\": \"enemy\", \"prefers\": { \"drawn\": \"random\" }, \"do\": [{ \"strike\": { \"harm\": [{ \"least\": \"turn - 1\" }] } }] } }", false)]
    public void OneOfSeveralIsDrawnAnewAtEachUse(string effect, bool isShot)
    {
        string ability = Statue(effect);
        Start(enemyAt: 5, isShot ? ability : ability[..ability.IndexOf(", \"onHit\"", StringComparison.Ordinal)]);
        EntityId[] all = [_enemy, Create(-6), Create(0, z: 7)];
        CreateMuzzle(new(5, 4, 5));
        Run(1);
        int[] struck = new int[all.Length];
        for (int use = 0; use < 60; use++)
        {
            double[] before = [.. all.Select(who => View.Get(who, _life))];
            Assert.IsNull(_abilities.Use(_world, _user, Find("statue"), new(_user), isOnce: true));
            Run(12);
            int[] hit = [.. Enumerable.Range(0, all.Length).Where(index => View.Get(all[index], _life) < before[index])];
            struck[Assert.ContainsSingle(hit)]++;
            _world.Request(_life.Heal, new Heal(all[hit[0]], 100));
            _world.Land();
        }

        Assert.IsTrue(struck.All(static times => times is >= 10 and <= 30), string.Join(", ", struck));
    }

    [TestMethod]
    public void NobodyWalksForTheSightOfAPlace()
    {
        using BepuSolidGround ground = new();
        SolidObstacles solids = new(ground);
        _physics = new(solids);
        solids.Set(7, new BoxShape(new(3, 20, 0.2f), Quaternion.Identity), new(8, 0, 3));
        Start(enemyAt: 8, Statue("""{ "shoot": { "what": "ball", "from": "muzzle" } }""", "\"needsSight\": true,"));
        CreateMuzzle(new(8, 1, 6));
        Run(1);

        Assert.AreEqual(AbilityReasons.NoSight, Check("statue", new(_enemy))?.Kind);
        Assert.AreEqual(AbilityReasons.NoSight, Use("statue")?.Kind);
    }

    [TestMethod]
    public void WithoutItsPlaceAShotIsRefusedOrLeftOut()
    {
        Start(enemyAt: 8, Statue("""{ "shoot": { "what": "ball", "from": "muzzle", "count": 3, "every": 0.5 } }"""));
        Assert.AreEqual(AbilityReasons.NoPlace, Use("statue")?.Kind);
        CreateMuzzle(new(8, 1, 6));
        Run(1);
        Assert.IsNull(Use("statue", isOnce: true));
        RunUntil("used statue");
        Run(1);
        Assert.IsTrue(View.TryFind(new("muzzle"), out EntityId muzzle));
        _world.Remove(muzzle);
        Run(30);

        Assert.AreEqual(90, EnemyLife);
    }

    // At the middle of the target, at the thing that is the target, and within a wall.
    [TestMethod]
    [DataRow("[8, 0.9, 0], \"leads\": true, \"strays\": { \"sideways\": 5 }", false)]
    [DataRow("[8, 0.9, 0], \"count\": 3, \"spread\": 90, \"elevation\": 20", false)]
    [DataRow("[8, 0.9, 0], \"to\": \"nearest\", \"within\": 5", false)]
    [DataRow("\"statue\"", false)]
    [DataRow("[4, 1, 0]", true)]
    public void AShotCanBeginAtItsTargetOrInAWall(string from, bool isInWall)
    {
        using BepuSolidGround ground = new();
        SolidObstacles solids = new(ground);
        _physics = new(solids);
        solids.Set(7, new BoxShape(new(1, 20, 2), Quaternion.Identity), new(4, 0, 0));
        Start(enemyAt: 8, Statue($$"""{ "shoot": { "what": "ball", "from": {{from}} } }"""));
        EntityId statue = _world.Create(new NewEntity { Name = new("statue"), States = [_life.WithFull()], Body = new CylinderShape(0.4f, 1.8f), Place = new(new Vector3(0, 0, 5)) });
        Run(1);
        Assert.IsNull(_abilities.Use(_world, _user, Find("statue"), new(from == "\"statue\"" ? statue : _enemy), isOnce: true));
        RunUntil("used statue");
        Run(30);

        Assert.AreEqual(100, View.Get(statue, _life));
        if (isInWall)
        {
            Assert.AreEqual(100, EnemyLife);
        }
    }

    private const string Salvo = """
        "id": "salvo", "targets": "enemy", "range": { "most": 15 }, "costs": { "mana": 20 }, "recovery": 0.3,
        "do": [{ "shoot": { "what": "ball", "count": "1 + user.level", "every": "user.level / 10" } }], "onHit": [{ "strike": { "harm": [{ "kind": "steel", "least": 200 }] } }]
        """;

    // In which steps the shots leave, counted from the first, and which way they fly.
    private (List<int> Steps, List<Vector3> Ways) WatchShots(int steps, Action<int>? afterStep = null)
    {
        HashSet<EntityId> seen = [];
        List<int> left = [];
        List<Vector3> ways = [];
        List<EntityId> flying = [];
        for (int step = 0; step < steps; step++)
        {
            Run(1);
            View.FindProjectiles(default, 100, flying);
            foreach (EntityId shot in flying.Where(seen.Add))
            {
                left.Add(step);
                ways.Add(Vector3.Normalize(View.GetProjectile(shot).Velocity));
            }
            if (left.Count > 0)
            {
                afterStep?.Invoke(step - left[0]);
            }
        }
        return ([.. left.Select(step => step - left[0])], ways);
    }

    private const string Grenade = """
        "id": "grenade", "targets": ["enemy", "direction"], "range": { "most": 15 }, "do": [{ "shoot": { "what": "ball" } }],
        "onHit": [{ "when": "target.level > 0", "strike": { "harm": [{ "least": 20 }] } },
          { "shoot": { "what": "ball", "count": "2 * user.level", "spread": 360, "again": AGAIN, "onHit": [{ "strike": { "harm": [{ "least": "5 * user.level" }] } }] } }]
        """;

    // The two that fly on past the target touch it, and one of them comes to somebody behind it.
    [TestMethod]
    [DataRow("false", 80, 90)]
    [DataRow("true", 60, 100)]
    public void AShotSplitsWhereItEndsWithTheNumbersWithWhichItLeft(string again, double struck, double behind)
    {
        Start(enemyAt: 8, Grenade.Replace("AGAIN", again, StringComparison.Ordinal));
        EntityId other = Create(9.3f);
        _world.PutBodies([new(other, new NavigationPlace(new Vector3(9.3f, 0, 2)))]);
        Assert.IsNull(Use("grenade"));
        RunUntil("used grenade");
        _level = 4;
        _world.Remove(_user);
        List<EntityId> flying = [];
        for (int steps = 0; flying.Count != 4 && steps < 10; steps++)
        {
            Run(1);
            View.FindProjectiles(default, 100, flying);
        }
        Assert.HasCount(4, flying);
        Run(10);

        Assert.AreEqual((struck, behind), (EnemyLife, View.Get(other, _life)));
    }

    // From 0.2 m off the wall all four would strike whoever stands there, without a flight.
    [TestMethod]
    public void WhatLeavesFromAWallDoesNotBeginInSomebodyWhoStandsThere()
    {
        using BepuSolidGround ground = new();
        SolidObstacles solids = new(ground);
        _physics = new(solids);
        solids.Set(7, new BoxShape(new(1, 20, 20), Quaternion.Identity), new(5.5f, 0, 0));
        Start(enemyAt: 4.6f, Grenade.Replace("AGAIN", "false", StringComparison.Ordinal));
        _world.PutBodies([new(_enemy, new NavigationPlace(new Vector3(4.6f, 0, 5.5f)))]);
        Run(1);
        Assert.IsNull(_abilities.Use(_world, _user, Find("grenade"), new(new NavigationPlace(new Vector3(5, 0, 5))), isOnce: true));
        Run(15);

        Assert.AreEqual(80, EnemyLife);
    }

    // Before it the user has to end another ability, half of whose time has passed.
    [TestMethod]
    [DataRow("", 0f, false)]
    [DataRow(", \"leads\": true", 3f, true)]
    [DataRow("", 0.5f, false)]
    [DataRow(", \"from\": \"above\", \"height\": 12, \"leads\": true", 3f, false)]
    public void TheMomentWhenAShotArrivesIsForeseen(string how, float walkingSpeed, bool isBusy)
    {
        Start(enemyAt: 9, $$"""
            "id": "bow", "targets": "enemy", "range": { "most": 15 }, "windUp": 0.6, "do": [{ "shoot": { "what": "ball"{{how}} } }], "onHit": [{ "strike": { "harm": [{ "least": 5 }] } }]
            """, """ "id": "stretch", "targets": "self", "recovery": 1, "do": [{ "attach": { "rule": "note" }, "to": "user" }] """);
        if (walkingSpeed > 0)
        {
            _world.Attach(_enemy, new Walk(new NavigationPlace(new Vector3(9, 0, 10)), walkingSpeed));
        }
        if (isBusy)
        {
            Assert.IsNull(_abilities.Use(_world, _user, Find("stretch"), new(_user)));
        }
        Run(5);
        double steps = _abilities.GetSecondsToEffect(View, _user, Find("bow"), new(_enemy)) * _world.TicksPerSecond;
        Assert.IsNull(Use("bow"));

        int passed = 0;
        for (; EnemyLife == 100 && passed < 100; passed++)
        {
            Run(1);
        }

        Assert.AreEqual(steps, passed, 1.01);
    }

    [TestMethod]
    public void ShotsLeaveAtAnAngleAboveTheLevel()
    {
        Start(enemyAt: 8, """
            "id": "flare", "targets": "enemy", "range": { "most": 15 }, "do": [{ "shoot": { "what": "ball", "elevation": 30 } }],
            "onHit": [{ "shoot": { "what": "ball", "count": 2, "spread": 180, "elevation": -30 } }]
            """);
        Assert.IsNull(Use("flare"));
        (_, List<Vector3> ways) = WatchShots(30);

        Assert.HasCount(3, ways);
        Assert.AreEqual(0, Vector3.Distance(new(MathF.Cos(MathF.PI / 6), 0.5f, 0), ways[0]), 1e-4f);
        Assert.AreEqual(0, Vector3.Distance(new(0, -1, 0), ways[1] + ways[2]), 1e-4f);
    }

    // The true shot and the stray ones beside it, as somebody in a frenzy throws.
    [TestMethod]
    public void EachShotStraysByAnglesOfItsOwnAndOnlyWhereTheAbilitySaysSo()
    {
        const float Sideways = 20;
        const float Upward = 6;
        Start(enemyAt: 8, """
            "id": "frenzy", "targets": "enemy", "range": { "most": 15 }, "onHit": [{ "strike": { "harm": [{ "least": 1 }] } }],
            "do": [{ "shoot": { "what": "ball" } },
                   { "when": "user.level > 1", "shoot": { "what": "ball", "count": 40, "strays": { "sideways": "10 * user.level", "upward": "3 * user.level", "chance": "user.level / 4" } } }]
            """);
        Assert.IsNull(Use("frenzy"));
        (_, List<Vector3> ways) = WatchShots(4);
        static float Up(Vector3 way) => MathF.Asin(way.Y) * 180 / MathF.PI;
        float[] aside = [.. ways.Skip(1).Select(static way => MathF.Atan2(way.Z, way.X) * 180 / MathF.PI)];
        float[] up = [.. ways.Skip(1).Select(way => Up(way) - Up(ways[0]))];

        Assert.HasCount(41, ways);
        Assert.AreEqual(0, ways[0].Z, 1e-4f);
        Assert.IsInRange(10, 30, ways.Skip(1).Count(way => Vector3.Distance(way, ways[0]) < 1e-4f));
        Assert.IsInRange(-Sideways, -Sideways / 2, aside.Min());
        Assert.IsInRange(Sideways / 2, Sideways, aside.Max());
        Assert.IsInRange(-Upward, -Upward / 2, up.Min());
        Assert.IsInRange(Upward / 2, Upward, up.Max());
    }

    [TestMethod]
    [DataRow(""" "sideways": 0, "upward": 0 """)]
    [DataRow(""" "sideways": 20, "chance": 0 """)]
    public void ShotsThatCannotStrayDrawNothing(string strays)
    {
        double[] left = [.. new[] { "", $$""", "strays": { {{strays}} } """ }.Select(one =>
        {
            Start(enemyAt: 8, $$"""
                "id": "shot", "targets": "enemy", "range": { "most": 15 }, "do": [{ "shoot": { "what": "ball"{{one}} } }], "onHit": [{ "strike": { "harm": [{ "least": 1, "most": 90 }] } }]
                """);
            Assert.IsNull(Use("shot"));
            Run(20);
            return EnemyLife;
        })];

        Assert.IsLessThan(100, left[0]);
        Assert.AreEqual(left[0], left[1]);
    }

    [TestMethod]
    [DataRow("lives", 3)]
    [DataRow("is removed", 3)]
    [DataRow("lives, after another effect", 3)]
    [DataRow("user dies", 1)]
    [DataRow("user is stunned", 1)]
    [DataRow("user leaves", 1)]
    public void ShotsWithATimeBetweenThemLeaveOneAfterTheOtherForOnePriceUntilTheUserIsHeld(string what, int count)
    {
        bool isAfterAnother = what.EndsWith("another effect", StringComparison.Ordinal);
        Start(enemyAt: 5, isAfterAnother ? Salvo.Replace("\"do\": [", "\"do\": [{ \"gives\": { \"mana\": 5 }, \"to\": \"user\" }, ", StringComparison.Ordinal) : Salvo);
        Assert.AreEqual(0.4f, _abilities.GetTimes(View, _user, Find("salvo")).Lasts, 1e-6f);
        Assert.IsNull(Use("salvo"));
        int ended = -1;
        (List<int> steps, List<Vector3> ways) = WatchShots(12, step =>
        {
            if (step == 1 && what == "is removed")
            {
                _world.Remove(_enemy);
            }
            else if (step == 1 && what == "user dies")
            {
                _world.Request(_life.Kill, new Kill(_user));
            }
            else if (step == 1 && what == "user is stunned")
            {
                _world.Attach(_user, new Holds("stunned"));
            }
            else if (step is 1 or 6 && what == "user leaves")
            {
                if (step == 1)
                {
                    _world.Leave(_user);
                }
                else
                {
                    _world.Return(_user);
                }
            }
            if (step == 1 && count == 3)
            {
                Assert.IsTrue(Simulation.Abilities.Abilities.TryGetProgress(View, _user, out AbilityProgress progress));
                Assert.AreEqual((AbilityStage.Lasts, 0.4f), (progress.Stage, progress.StageSeconds));
            }
            ended = ended < 0 && _told.Exists(static told => told.StartsWith("ended salvo", StringComparison.Ordinal)) ? step : ended;
        });
        Assert.AreSequenceEqual(Enumerable.Range(0, count).Select(static shot => 2 * shot), steps);
        foreach (Vector3 way in ways)
        {
            Assert.AreEqual(1, Vector3.Dot(ways[0], way), 1e-4f, "They all fly to where the target was.");
        }
        Assert.AreEqual(isAfterAnother ? 35 : 30, View.Get(_user, _mana), 1e-6);
        if (count == 3)
        {
            Assert.AreEqual(what != "is removed", _deaths.Exists(death => death.Who == _enemy), "The first one kills.");
            Assert.AreEqual(4 + 3, ended, "The recovery begins with the last.");
        }
    }

    [TestMethod]
    public void TheTimeSinceTheBeginningOfAUseRisesWithShotsInTurnToo()
    {
        Start(enemyAt: 5, Salvo.Replace("\"recovery\"", "\"windUp\": 0.3, \"recovery\"", StringComparison.Ordinal));
        Use("salvo");
        List<float> since = [];
        while (Simulation.Abilities.Abilities.TryGetProgress(View, _user, out AbilityProgress progress))
        {
            Assert.AreEqual(0.4f, progress.Lasts, 1e-6f, $"{progress}");
            since.Add(progress.Seconds + (progress.Stage == AbilityStage.WindUp ? 0 : progress.WindUp) + (progress.Stage == AbilityStage.Recovery ? progress.Lasts : 0));
            Run(1);
        }

        Assert.HasCount(10, since);
        for (int step = 0; step < since.Count; step++)
        {
            Assert.AreEqual(step / 10f, since[step], 1e-4f);
        }
    }

    [TestMethod]
    [DataRow("lives")]
    [DataRow("dies")]
    [DataRow("is removed")]
    public void EachShotIsAimedAsItLeavesOrAtWhereTheTargetWasLast(string what)
    {
        Start(enemyAt: 9, Salvo);
        Use("salvo");
        (_, List<Vector3> ways) = WatchShots(8, step =>
        {
            if (step == 0)
            {
                _world.PutBodies([new(_enemy, new(new Vector3(0, 0, 9)))]);
                _world.Land();
                if (what == "dies")
                {
                    _world.Request(_life.Kill, new Kill(_enemy));
                }
                else if (what == "is removed")
                {
                    _world.Remove(_enemy);
                }
            }
        });
        Assert.HasCount(3, ways);
        Assert.IsGreaterThan(0.99f, ways[0].X);
        Assert.IsGreaterThan(0.99f, ways[1].Z);
        Assert.IsGreaterThan(0.99f, ways[2].Z);
    }

    [TestMethod]
    [DataRow(0, 0)]
    [DataRow(0.1, 0.1)]
    [DataRow(0.8, 0.8)]
    public void ReactionShootsItsFanInTurnAlsoIfWhatItLeavesEndsBefore(double lasts, double seconds)
    {
        string holds = lasts == 0 ? "" : $$""" "lasts": {{lasts}}, "leaves": { "attach": { "rule": "note" }, "to": "user", "until": "action", "seconds": {{seconds}} }, """;
        Start(enemyAt: 9, $$"""
            "id": "answer", "on": "strikes", "targets": "enemy", "range": { "most": 15 }, {{holds}}
            "do": [{ "shoot": { "what": "ball", "count": 3, "spread": 60, "every": 0.2 } }], "onHit": [{ "strike": { "harm": [{ "least": 1 }] } }]
            """);
        _world.Attach(_user, new KnownAbilities([new(Find("answer"))]));
        Run(1);
        Strike(_enemy, _user, 1);
        int ended = -1;
        (List<int> steps, List<Vector3> ways) = WatchShots(14, step =>
            ended = ended < 0 && _told.Exists(static told => told.StartsWith("ended answer", StringComparison.Ordinal)) ? step : ended);
        Assert.AreSequenceEqual([0, 2, 4], steps);
        Assert.AreEqual(MathF.PI / 6, MathF.Acos(Vector3.Dot(ways[0], ways[1])), 0.01f);
        Assert.AreEqual(MathF.PI / 3, MathF.Acos(Vector3.Dot(ways[0], ways[2])), 0.01f);
        Assert.IsGreaterThanOrEqualTo(lasts > 0.4 ? 8 : 4, ended);
        Assert.IsLessThanOrEqualTo(lasts > 0.4 ? 9 : 6, ended);
    }

    [TestMethod]
    public void ShotHasItsNumbersFromWhoeverIsDeadOrGoneByThen()
    {
        Start(enemyAt: 8, Fireball, """
            "id": "arrow", "targets": "enemy", "range": { "most": 15 }, "windUp": 0.2, "do": [{ "shoot": { "what": "ball" } }],
            "onHit": [{ "strike": { "harm": [{ "kind": "steel", "least": "10 * user.level" }] } }, { "attach": { "rule": "note" }, "to": "user" }]
            """);
        Use("fireball");
        RunUntil("used fireball");
        _world.Request(_life.Kill, new Kill(_user));
        Run(8);
        // It bursts at the edge of the body, so nearly all is left.
        Assert.AreEqual(80, EnemyLife, 4);
        Assert.Contains("harmed by fireball", _told);

        double before = EnemyLife;
        _user = Create(0);
        Run(1);
        Use("arrow");
        RunUntil("used arrow");
        _world.Remove(_user);
        Run(8);
        Assert.AreEqual(before - 20, EnemyLife);
    }

    [TestMethod]
    public void EffectThatReadsTheUserDoesNotHoldOnceTheyAreGone()
    {
        Start(enemyAt: 8, Fireball, """
            "id": "arrow", "targets": "enemy", "range": { "most": 15 }, "windUp": 0.2, "do": [{ "shoot": { "what": "ball" } }],
            "onHit": [{ "when": "user.level > 0", "strike": { "harm": [{ "kind": "steel", "least": 10 }] } }]
            """);
        Use("arrow");
        RunUntil("used arrow");
        double before = EnemyLife;
        _world.Remove(_user);
        Run(8);

        Assert.AreEqual(before, EnemyLife);
    }

    [TestMethod]
    public void AreaGoesOffWhereItsTargetWasIfThatOneDies()
    {
        Start(enemyAt: 5, """
            "id": "blast", "targets": ["enemy", "point"], "range": { "most": 8 }, "windUp": 0.5, "costs": { "mana": 20 },
            "do": [{ "area": { "sphere": 2, "counts": "enemy", "do": [{ "strike": { "harm": [{ "kind": "fire", "least": 20 }], "push": 10 } }] } }]
            """);
        EntityId other = Create(6);
        EntityId far = Create(9);
        Use("blast");
        Run(2);
        _world.Request(_life.Kill, new Kill(_enemy));
        Run(4);
        Assert.AreEqual(30, Mana);
        Assert.AreEqual(80, View.Get(other, _life));
        Assert.AreEqual(100, View.Get(far, _life));
    }

    [TestMethod]
    public void SeveralShotsLeaveTogetherAndCarryTheirOrigin()
    {
        Start(enemyAt: 8, Fireball.Replace("\"ball\"", "\"ball\", \"count\": \"1 + user.level\", \"spread\": 90", StringComparison.Ordinal));
        Use("fireball");
        RunUntil("used fireball");
        EntityId[] shots = FindMade();
        Assert.HasCount(3, shots);
        Assert.IsTrue(Simulation.Abilities.Abilities.TryGetOrigin(View, shots[0], out AbilityOrigin origin));
        Assert.AreEqual(new AbilityOrigin(new("fireball"), _user, false), origin);
        Assert.IsTrue(Has(shots[0], typeof(Note)));
    }

    [TestMethod]
    [DoNotParallelize]
    [DataRow(false, 1, DisplayName = "the game leaves them as they are")]
    [DataRow(true, 2, DisplayName = "the game is asked and changes nothing")]
    public void AFurtherShotOfAVolleyAllocatesOnlyWhatIsAskedFor(bool isAsked, int most)
    {
        const int Further = 40;
        // Of one entity to create with its projectile.
        const int Bytes = 450;
        _leavesCreated = true;
        _changesCreated = isAsked ? static made => made : null;
        const string Volley = """
            "id": "ID", "targets": "enemy", "range": { "most": 15 }, "do": [{ "shoot": { "what": "ball", "count": COUNT, "spread": 90 } }], "onHit": [{ "strike": { "harm": [{ "least": 0 }] } }]
            """;
        string Of(string id, int count) => Volley.Replace("ID", id, StringComparison.Ordinal).Replace("COUNT", $"{count}", StringComparison.Ordinal);
        Start(enemyAt: 8, Of("few", 1), Of("many", 1 + Further));
        long Shoot(string id)
        {
            _told.Clear();
            Assert.IsNull(Use(id, isOnce: true));
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int step = 0; step < 40; step++)
            {
                _world.Step();
            }
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            _world.Events.Deliver();
            Assert.Contains($"used {id}", _told);
            return bytes;
        }
        for (int warm = 0; warm < 30; warm++)
        {
            Shoot("many");
            Shoot("few");
        }

        long further = Shoot("many") - Shoot("few");
        Assert.IsInRange(0, Further * most * Bytes, further);
    }

    [TestMethod]
    [DataRow(""" "do": [{ "shoot": { "what": "ball", "count": 3, "spread": 60 } }] """)]
    [DataRow(""" "do": [{ "shoot": { "what": "ball", "from": "above", "height": 6 } }] """)]
    [DataRow(""" "do": [{ "shoot": { "what": "ball", "orbits": { "radius": 2 }, "count": 2 } }] """)]
    [DataRow(""" "do": [{ "shoot": { "what": "ball", "from": "target", "to": "nearest", "within": 9 } }] """)]
    [DataRow(""" "do": [{ "shoot": { "what": "ball" } }] """, """, { "shoot": { "what": "ball", "count": 4, "spread": 360, "onHit": [{ "strike": { "harm": [{ "least": 5 }] } }] } }""")]
    [DataRow(""" "do": [{ "shoot": { "what": "ball" } }] """, """, { "shoot": { "what": "ball", "count": 4, "spread": 360, "again": true, "onHit": [{ "strike": { "harm": [{ "least": 5 }] } }] } }""")]
    [DataRow(""" "do": [{ "shoot": { "what": "coin" } }] """)]
    public void ShotsAreTheSameWhetherTheGameIsAskedOrNotAndWhateverItAnswers(string shoot, string andOnHit = "")
    {
        _moreEntities = """{ "id": "coin", "projectile": { "speed": 12, "seconds": 1, "radius": 0.1 }, "rules": { "note": { "rule": "note" } } }, """;
        List<string> Play(Func<NewEntity, NewEntity>? change)
        {
            (_leavesCreated, _changesCreated) = (true, change);
            Start(enemyAt: 6, $$""" "id": "shot", "targets": "enemy", "range": { "most": 15 }, {{shoot}}, "onHit": [{ "strike": { "harm": [{ "least": 10 }] } }{{andOnHit}}] """);
            _world.Attach(_user, new HarmBonus { Share = 0.5 });
            Create(8, z: 5);
            Assert.IsNull(Use("shot"));
            List<string> saves = [];
            for (int step = 0; step < 20; step++)
            {
                Run(1);
                saves.Add(Encoding.UTF8.GetString(Save()));
            }
            Assert.IsTrue(saves.Exists(static save => save.Contains("abilities:shot", StringComparison.Ordinal)));
            return saves;
        }
        List<string> plain = Play(null);

        Assert.AreSequenceEqual(plain, Play(static made => made));
        Assert.AreSequenceEqual(plain, Play(static made => made with { }));
    }

    // They cross the line of fire 8 m away, a third as fast as the shot.
    [TestMethod]
    [DataRow("walks", "", false)]
    [DataRow("walks", "\"leads\": true", true)]
    [DataRow("walks", "\"leads\": true, \"to\": \"nearest\", \"within\": 15", true)]
    [DataRow("walks and is shot at later", "\"leads\": true", true)]
    [DataRow("is steered", "\"leads\": true", true)]
    [DataRow("stands", "\"leads\": true", true)]
    [DataRow("turns round", "\"leads\": true", false)]
    public void AShotThatLeadsMeetsWhoeverGoesOnAsTheyDo(string what, string members, bool isStruck)
    {
        const float Speed = 20f / 3;
        void WalkTo(float z) => _world.Attach(_enemy, new MoveTo(new Walk(new NavigationPlace(new Vector3(8, 0, z)), Speed)));

        string bow = Bow.Replace("HARM", "10", StringComparison.Ordinal).Replace("\"ball\"", members.Length == 0 ? "\"ball\"" : $"\"ball\", {members}", StringComparison.Ordinal);
        Start(enemyAt: 8, what.EndsWith("later", StringComparison.Ordinal)
            ? bow.Replace("[{ \"shoot\"", "[{ \"delayed\": { \"after\": 0.3, \"do\": [{ \"shoot\"", StringComparison.Ordinal).Replace("}], \"onHit\"", "}] } }], \"onHit\"", StringComparison.Ordinal) : bow);
        _world.PutBodies([new(_enemy, new NavigationPlace(new Vector3(8, 0, -6)))]);
        if (what == "is steered")
        {
            _world.Attach(_enemy, new Steer(0, Speed));
        }
        else if (what != "stands")
        {
            WalkTo(12);
        }
        Run(4);
        Assert.IsNull(Use("bow"));
        RunUntil("used bow");
        Run(1);
        if (what == "turns round")
        {
            WalkTo(-12);
        }
        Run(10);
        Assert.AreEqual(isStruck ? 90 : 100, EnemyLife);
    }
}
