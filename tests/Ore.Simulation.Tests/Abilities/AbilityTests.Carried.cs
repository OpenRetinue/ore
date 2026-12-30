// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Globalization;
using System.Numerics;
using Ore.Content;
using Ore.Navigation;
using Ore.Physics;
using Ore.Physics.Bepu;
using Ore.Physics.Shapes;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Abilities;

public sealed partial class AbilityTests
{
    [TestMethod]
    public void AShotKeepsWhatItWoundsWithAlsoIfItsUserIsGone()
    {
        Start(enemyAt: 8, """
            "id": "barb", "targets": "enemy", "range": { "most": 15 }, "do": [{ "shoot": { "what": "ball" } }], "onHit": [{ "harms": { "amount": "10 * user.level" }, "to": "target", "over": 2 }]
            """);
        _user = MakeArcher();
        _level = 2;
        Run(1);
        Assert.IsNull(Use("barb"));
        RunUntil("used barb");
        _world.Remove(_user);
        Run(35);
        Assert.AreEqual(80, EnemyLife);
    }

    [TestMethod]
    public void AShotKeepsByWhatItsCriticalBlowIsMultiplied()
    {
        Start(enemyAt: 8, Bow.Replace("\"HARM\" }]", "10 }], \"criticalChance\": 1, \"criticalFactor\": \"1 + user.level\"", StringComparison.Ordinal));
        _user = MakeArcher();
        _level = 3;
        Run(1);
        Assert.IsNull(Use("bow"));
        RunUntil("used bow");
        _level = 1;
        RunUntil("harmed by bow");
        Assert.AreEqual(60, EnemyLife);
    }

    [TestMethod]
    [DataRow(false, 60)]
    [DataRow(true, 90)]
    public void AReactionThatAShotCarriesReadsTheHarmAndItsUserAtTheHit(bool isGone, double left)
    {
        Start(enemyAt: 8, Bow.Replace("HARM", "10", StringComparison.Ordinal), """
            "id": "echo", "on": "strikes", "targets": "enemy", "range": { "most": 15 }, "chance": "harm.done / 10",
            "do": [{ "strike": { "harm": [{ "least": "harm.done * user.level" }] } }]
            """);
        _user = MakeArcher();
        _world.Attach(_user, new KnownAbilities([new(Find("echo"))]));
        Run(1);
        Assert.IsNull(Use("bow"));
        RunUntil("used bow");
        _level = 3;
        if (isGone)
        {
            _world.Remove(_user);
        }
        RunUntil("harmed by bow");
        Run(1);
        Assert.AreEqual(left, EnemyLife);
    }

    [TestMethod]
    [DataRow(""" "area": { "sphere": 3, "counts": "enemy", "speed": 10, "do": [HIT] } """)]
    [DataRow(""" "chain": { "most": 1, "within": 3, "counts": "enemy", "do": [HIT] } """)]
    [DataRow(""" "delayed": { "telegraph": { "create": "mark", "seconds": 0.5 }, "do": [{ "area": { "sphere": 3, "counts": "enemy", "do": [HIT] } }] } """)]
    public void AReactionThatAShotCarriesAnswersWhatTheShotLeaves(string left)
    {
        _moreEntities = Mark;
        Start(enemyAt: 8, $$"""
            "id": "bow", "targets": "enemy", "range": { "most": 15 }, "do": [{ "shoot": { "what": "ball" } }],
            "onHit": [{ {{left.Replace("HIT", """{ "strike": { "harm": [{ "kind": "steel", "least": 10 }] } }""", StringComparison.Ordinal)}} }]
            """, """
            "id": "echo", "on": "strikes", "targets": "enemy", "range": { "most": 15 }, "do": [{ "strike": { "harm": [{ "least": 20 }], "push": 1 } }]
            """);
        _user = MakeArcher();
        _world.Attach(_user, new KnownAbilities([new(Find("echo"))]));
        Run(1);
        Assert.IsNull(Use("bow"));
        RunUntil("harmed by bow");
        Run(2);
        Assert.AreEqual(70, EnemyLife);
    }

    private const string PowerfulHit = """{ "strike": { "harm": [{ "kind": "steel", "least": "10 * user.power + target.level" }] } }""";

    [TestMethod]
    [DataRow("HIT")]
    [DataRow("""{ "area": { "sphere": 3, "counts": "enemy", "speed": 10, "do": [HIT] } }""")]
    [DataRow("""{ "chain": { "most": 1, "within": 3, "counts": "enemy", "do": [HIT] } }""")]
    public void AShotThatBecomesThatOfAnotherKeepsItsNumbersAndTheKillIsTheirs(string effect)
    {
        Start(enemyAt: 8, $$"""
            "id": "bow", "targets": "enemy", "range": { "most": 15 }, "do": [{ "shoot": { "what": "ball" } }],
            "onHit": [{{effect.Replace("HIT", PowerfulHit, StringComparison.Ordinal)}}, { "gives": { "mana": -5 }, "to": "user" }]
            """);
        EntityId other = Create(16);
        Assert.IsNull(Use("bow"));
        RunUntil("used bow");
        EntityId shot = Assert.ContainsSingle(FindMade());
        _world.ChangeProjectile(new(shot) { Shooter = other });
        Run(1);
        Assert.IsTrue(Simulation.Abilities.Abilities.TryGetOrigin(View, shot, out AbilityOrigin origin));
        Assert.AreEqual(other, origin.User);
        Run(8);

        Assert.AreEqual(other, Assert.ContainsSingle(_deaths).Source);
        Assert.AreEqual((50, 45), (Mana, View.Get(other, _mana)));
    }

    [TestMethod]
    [DataRow("HIT")]
    [DataRow("""{ "area": { "sphere": 3, "counts": "enemy", "speed": 10, "do": [HIT] } }""")]
    public void AReactionThatAShotCarriesFallsAwayOnceItIsThatOfAnother(string effect)
    {
        Start(enemyAt: 8, $$"""
            "id": "bow", "targets": "enemy", "range": { "most": 15 }, "do": [{ "shoot": { "what": "ball" } }],
            "onHit": [{{effect.Replace("HIT", """{ "strike": { "harm": [{ "kind": "steel", "least": 10 }] } }""", StringComparison.Ordinal)}}]
            """, """
            "id": "echo", "on": "strikes", "targets": "enemy", "range": { "most": 15 }, "do": [{ "strike": { "harm": [{ "least": 20 }] } }]
            """);
        _user = MakeArcher();
        _world.Attach(_user, new KnownAbilities([new(Find("echo"))]));
        EntityId other = Create(16);
        Run(1);
        Assert.IsNull(Use("bow"));
        RunUntil("used bow");
        _world.ChangeProjectile(new(Assert.ContainsSingle(FindMade())) { Shooter = other });
        Run(8);
        Assert.AreEqual(90, EnemyLife);
    }

    // The target at 8 m looks away from the user, or toward them.
    [TestMethod]
    [DataRow(MathF.PI / 2, 20)]
    [DataRow(-MathF.PI / 2, 10)]
    public void AShotCarriesTheBonusOfItsSourceAndItCountsFromBehindAndNotFromTheFront(float facing, double harm)
    {
        Start(enemyAt: 20, """
            "id": "bow", "targets": "enemy", "range": { "most": 15 },
            "do": [{ "shoot": { "what": "ball" } }], "onHit": [{ "strike": { "harm": [{ "kind": "steel", "least": 10 }] } }]
            """);
        (_user, _enemy) = (MakeArcher(), Create(8, facing));
        _world.Attach(_user, new HarmBonus { Share = 1, When = ParseCondition("behind") });
        Run(1);
        Assert.IsNull(Use("bow"));
        RunUntil("harmed by bow");
        Assert.AreEqual(100 - harm, View.Get(_enemy, _life), 1e-6);
    }

    [TestMethod]
    [DataRow("ranged", "lives", true)]
    [DataRow("melee", "lives", false)]
    [DataRow("ranged", "dies", true)]
    [DataRow("ranged", "is removed", true)]
    public void AShotCarriesTheReactionsOfItsUserToAHitEvenIfTheUserIsGoneMeanwhile(string reach, string user, bool held)
    {
        Start(enemyAt: 8, """
            "id": "bow", "targets": "enemy", "range": { "most": 15 },
            "do": [{ "shoot": { "what": "ball" } }], "onHit": [{ "strike": { "harm": [{ "kind": "steel", "least": 10 }] } }]
            """, StunOnHit.Replace("REACH", reach, StringComparison.Ordinal));
        _user = MakeArcher();
        _world.Attach(_user, new KnownAbilities([new(Find("stun"))]));
        Run(1);
        Assert.IsNull(Use("bow"));
        RunUntil("used bow");
        if (user == "dies")
        {
            _world.Request(_life.Kill, new Kill(_user));
        }
        else if (user == "is removed")
        {
            _world.Remove(_user);
        }
        RunUntil("harmed by bow");
        Run(1);
        Assert.AreEqual(held, View.Has(_enemy, _stunned));
    }

    [TestMethod]
    public void WhatAShotCarriesPushesTheWayItFlies()
    {
        Start(enemyAt: 8, Bow.Replace("HARM", "10", StringComparison.Ordinal), """
            "id": "shove", "on": "strikes", "targets": "enemy", "range": { "most": 15 }, "do": [{ "strike": { "harm": [{ "kind": "steel", "least": 1 }], "push": 50 } }]
            """);
        _world.Remove(_user);
        _user = _world.Create(_entities.Make(new DefinitionId("archer"), new NavigationPlace(new Vector3(16, 0, 0))));
        _world.Attach(_user, new KnownAbilities([new(Find("shove"))]));
        Run(1);
        Assert.IsNull(Use("bow"));
        RunUntil("harmed by shove");
        Assert.AreEqual(-50, _pushes[^1].X, 1);
    }

    // Its count reads the user as well.
    [TestMethod]
    [DataRow(false, 85)]
    [DataRow(true, 90)]
    public void AReactionThatShootsNeedsItsUserAlsoIfAShotCarriesIt(bool isGone, double left)
    {
        Start(enemyAt: 8, Bow.Replace("HARM", "10", StringComparison.Ordinal), """
            "id": "second", "on": "strikes", "targets": "enemy", "range": { "most": 15 },
            "do": [{ "shoot": { "what": "ball", "count": "user.level / user.level" } }], "onHit": [{ "strike": { "harm": [{ "kind": "steel", "least": 5 }] } }]
            """);
        _user = MakeArcher();
        _world.Attach(_user, new KnownAbilities([new(Find("second"))]));
        Run(1);
        Assert.IsNull(Use("bow"));
        RunUntil("used bow");
        if (isGone)
        {
            _world.Remove(_user);
        }
        Run(20);
        Assert.IsEmpty(_world.Errors);
        Assert.AreEqual(left, EnemyLife);
    }

    private const string Bow = """
        "id": "bow", "targets": "enemy", "range": { "most": 15 },
        "do": [{ "shoot": { "what": "ball" } }], "onHit": [{ "strike": { "harm": [{ "kind": "steel", "least": "HARM" }] } }]
        """;

    private const string Glance = """
        "id": "glance", "on": "strikes", "marks": ["answer"], "hits": { "ends": ["hit", "blocked"], "onlyIfSurvived": false }, "targets": "enemy", "range": { "most": 15 },
        "do": [{ "shoot": { "what": "ball", "from": "target", "to": "nearest", "within": WITHIN, "count": 5 } }], "onHit": [{ "strike": { "harm": [{ "kind": "steel", "least": 10 }] } }]
        """;

    private sealed record Vanishes : RuleParameters;

    private sealed class VanishesRule : Rule<Vanishes>, IReactTo<Died>
    {
        public void React(RuleContext rule, in Died happened) => rule.Remove(rule.Owner);
    }

    // The bonus counts only with both numbers right, whatever the blow left from. The target is 3 m away on the level.
    [TestMethod]
    [DataRow("strike", 0, 3f)]
    [DataRow("strike", 1, 3.162f)]
    [DataRow("shot", 0, 3f)]
    [DataRow("shot", 1, 3.162f)]
    [DataRow("area with a speed", 0, 3f)]
    [DataRow("area with a speed", 1, 3.162f)]
    [DataRow("delayed", 0, 3f)]
    [DataRow("delayed", 1, 3.162f)]
    [DataRow("chain", 0, 3f)]
    public void HeightAndDistanceAreFromTheGroundUnderTheUserToThatUnderTheTarget(string what, int up, float distance)
    {
        const string Harm = """{ "strike": { "harm": [{ "least": 10 }] } }""";
        string does = what switch
        {
            "shot" => $$""" "do": [{ "shoot": { "what": "ball" } }], "onHit": [{{Harm}}] """,
            "area with a speed" => $$""" "do": [{ "area": { "around": "user", "sphere": 5, "counts": "enemy", "speed": 10, "do": [{{Harm}}] } }] """,
            "delayed" => $$""" "do": [{ "delayed": { "after": 0.2, "do": [{{Harm}}] } }] """,
            "chain" => $$""" "do": [{ "chain": { "most": 1, "within": 5, "counts": "enemy", "do": [{{Harm}}] } }] """,
            _ => $$""" "do": [{{Harm}}] """,
        };
        Start(enemyAt: 3, $$""" "id": "hit", "targets": "enemy", "range": { "most": 9 }, {{does}} """);
        _world.PutBodies([new(_user, new NavigationPlace(new Vector3(0, up, 0)))]);
        _world.Attach(_user, new HarmBonus
        {
            Share = 1,
            When = ParseCondition(string.Create(CultureInfo.InvariantCulture, $"height > {up - 0.01f} and height < {up + 0.01f} and distance > {distance - 0.01f} and distance < {distance + 0.01f}")),
        });
        Run(1);
        Assert.IsNull(Use("hit", isOnce: true));
        RunUntil("harmed by hit");
        Assert.AreEqual(80, EnemyLife, 1e-6);
    }

    // One stands 3 m from whoever is struck, and one 4 m.
    [TestMethod]
    [DataRow("lives", 3, 90, 100)]
    [DataRow("lives", 4, 90, 90)]
    [DataRow("lives", 2, 100, 100)]
    [DataRow("dies", 3, 90, 100)]
    [DataRow("is removed", 3, 90, 100)]
    [DataRow("blocks", 3, 90, 100)]
    [DataRow("is behind a wall", 4, 100, 90)]
    public void AShotGlancesFromWhomeverABlowStruckToTheNearestOthers(string what, int within, double near, double farther)
    {
        using BepuSolidGround ground = new();
        if (what == "blocks")
        {
            _steps = AlwaysBlocks();
        }
        else if (what == "is behind a wall")
        {
            SolidObstacles solids = new(ground);
            _physics = new(solids);
            solids.Set(7, new BoxShape(new(0.4f, 20, 2), Quaternion.Identity), new(6.5f, 0, 0));
        }
        Start(enemyAt: 5, Glance.Replace("WITHIN", $"{within}", StringComparison.Ordinal));
        EntityId[] others = [Create(8), Create(5, z: 4)];
        _world.Attach(_user, new KnownAbilities([new(Find("glance"))]));
        if (what == "is removed")
        {
            _world.Attach(_enemy, new Vanishes());
        }
        Run(1);
        Strike(_enemy, _user, what is "dies" or "is removed" ? 200 : 20);
        Run(10);

        Assert.AreSequenceEqual((double[])[near, farther], others.Select(who => View.Get(who, _life)));
        Assert.AreEqual(what != "is removed", View.Exists(_enemy));
        if (what != "is removed")
        {
            Assert.AreEqual(what switch { "dies" => 0, "blocks" => 100, _ => 80 }, EnemyLife);
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AShotThatAnotherOneCarriesGlancesOffWhomeverThatKilled(bool isRemoved)
    {
        Start(enemyAt: 8, Bow.Replace("HARM", "200", StringComparison.Ordinal), Glance.Replace("WITHIN", "3", StringComparison.Ordinal));
        EntityId other = Create(8, z: 3);
        _user = MakeArcher();
        _world.Attach(_user, new KnownAbilities([new(Find("glance"))]));
        if (isRemoved)
        {
            _world.Attach(_enemy, new Vanishes());
        }
        Run(1);
        Assert.IsNull(Use("bow"));
        Run(20);

        Assert.AreEqual((!isRemoved, 90d), (View.Exists(_enemy), View.Get(other, _life)));
    }

    // They look as far as the user could as the first shot left.
    [TestMethod]
    public void WhatASplitShotShootsCanSeekTheNearestOthers()
    {
        Start(enemyAt: 8, """
            "id": "seeker", "targets": "enemy", "range": { "most": 15 }, "do": [{ "shoot": { "what": "ball" } }],
            "onHit": [{ "shoot": { "what": "ball", "to": "nearest", "within": "1.5 * user.level", "count": 5, "onHit": [{ "strike": { "harm": [{ "least": 5 }] } }] } }]
            """);
        EntityId[] others = [Create(8, z: 2), Create(8, z: -5)];
        Run(1);
        Assert.IsNull(Use("seeker"));
        RunUntil("used seeker");
        _level = 4;
        Run(20);

        Assert.AreSequenceEqual((double[])[100, 95, 100], new[] { _enemy, others[0], others[1] }.Select(who => View.Get(who, _life)));
    }

    // In place of the user, who would stand in the way.
    private EntityId MakeArcher()
    {
        _world.Remove(_user);
        return _world.Create(_entities.Make(new DefinitionId("archer"), new NavigationPlace(default)));
    }

    [TestMethod]
    [DataRow("\"on\": \"strikes\", \"targets\": \"self\"", "10", true)]
    [DataRow("\"on\": [\"strikes\", \"kills\"], \"targets\": \"self\"", "200", true)]
    [DataRow("\"on\": \"strikes\", \"targets\": \"enemy\", \"range\": { \"most\": 15 }, \"needs\": [{ \"if\": \"user.level > 5\", \"reason\": \"low\" }]", "10", false)]
    public void ReactionsThatAShotCannotCarryStayWithItsUser(string members, string harm, bool reacts)
    {
        Start(enemyAt: 8, Bow.Replace("HARM", harm, StringComparison.Ordinal), $$""" "id": "zeal", {{members}}, "do": [{ "attach": { "rule": "note" }, "to": "user" }] """);
        _user = MakeArcher();
        _world.Attach(_user, new KnownAbilities([new(Find("zeal"))]));
        Run(1);
        Assert.IsNull(Use("bow"));
        RunUntil("harmed by bow");
        Run(1);
        Assert.AreEqual(reacts, Has(_user, typeof(Note)));
    }

    [TestMethod]
    public void AShotIsNoBetterForWhatIsNotKnownOfAShooterWhoIsGone()
    {
        Start(enemyAt: 8, Bow.Replace("HARM", "10", StringComparison.Ordinal));
        _user = MakeArcher();
        _world.Attach(_user, new HarmBonus { Share = 1, When = ParseCondition("source.life_share < 0.5") });
        Run(1);
        Assert.IsNull(Use("bow"));
        RunUntil("used bow");
        _world.Remove(_user);
        RunUntil("harmed by bow");
        Assert.AreEqual(90, View.Get(_enemy, _life), 1e-6);
    }
}
