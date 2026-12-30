// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Physics;
using Ore.Physics.Bepu;
using Ore.Physics.Shapes;
using Ore.Simulation.Abilities;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Projectiles;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Abilities;

// Shots that somebody turns away by abilities:deflects. The user stands at 0 and shoots along the x axis.
public sealed partial class AbilityTests
{
    private const float TowardsUser = -MathF.PI / 2;

    // 100 and what the level of the target adds, by the formulas of the first shooter.
    private const string Powerful = """
        "id": "bow", "targets": "enemy", "range": { "most": 15 }, "marks": ["arrow"], "do": [{ "shoot": { "what": "ball" } }], "onHit": [HIT]
        """;

    private static readonly DefinitionId Arrow = new("arrow");

    private static readonly DefinitionId Fire = new("fire");

    private void ShootAt(EntityId turner, Deflects deflects, int steps = 20)
    {
        _world.Attach(turner, deflects);
        Assert.IsNull(Use("bow"));
        Run(steps);
    }

    [TestMethod]
    public void AShotThatIsSentBackKillsItsShooterWithTheirOwnNumbers()
    {
        Start(enemyAt: 8, Powerful.Replace("HIT", PowerfulHit, StringComparison.Ordinal));
        ShootAt(_enemy, new Deflects([DeflectsTo.Shooter]));

        Assert.AreEqual((_user, _enemy), (Assert.ContainsSingle(_deaths).Who, _deaths[0].Source));
        Assert.AreEqual(100, EnemyLife);
    }

    public static IEnumerable<(Deflects Deflects, float Facing, bool IsTurned, double Mana)> Conditions =>
    [
        (new([DeflectsTo.Nowhere]) { Angle = 90 }, TowardsUser, true, 50),
        (new([DeflectsTo.Nowhere]) { Angle = 90 }, -TowardsUser, false, 50),
        (new([DeflectsTo.Nowhere]) { Marks = [Arrow] }, 0, true, 50),
        (new([DeflectsTo.Nowhere]) { Marks = [Fire] }, 0, false, 50),
        (new([DeflectsTo.Nowhere]) { ExceptMarks = [Arrow] }, 0, false, 50),
        (new([DeflectsTo.Nowhere]) { Counts = ["breakable"] }, 0, false, 50),
        (new([DeflectsTo.Nowhere]) { Costs = CostOf(20) }, 0, true, 30),
        (new([DeflectsTo.Nowhere]) { Costs = CostOf(60) }, 0, false, 50),
        (new([DeflectsTo.Nowhere]) { Costs = CostOf(20), Chance = Formula.FromNumber(0) }, 0, false, 50),
    ];

    [TestMethod]
    [DynamicData(nameof(Conditions))]
    public void AShotIsTurnedOnlyIfAllHolds(Deflects deflects, float facing, bool isTurned, double mana)
    {
        Start(enemyAt: 8, Bow.Replace("HARM", "10", StringComparison.Ordinal).Replace("\"range\"", "\"marks\": [\"arrow\"], \"range\"", StringComparison.Ordinal));
        _world.Remove(_enemy);
        _enemy = Create(8, facing);
        Run(1);
        ShootAt(_enemy, deflects, steps: 8);

        Assert.AreEqual((isTurned ? 100 : 90, mana), (EnemyLife, View.Get(_enemy, _mana)));
    }

    // The user has 10 of power and all others 1.
    [TestMethod]
    [DataRow("source.power / 10", 100)]
    [DataRow("power - 1", 90)]
    public void TheChanceReadsWhoeverIsStruckAndTheShooter(string chance, double life)
    {
        Start(enemyAt: 8, Bow.Replace("HARM", "10", StringComparison.Ordinal));
        _world.Attach(_enemy, new Deflects([DeflectsTo.Nowhere]) { Chance = Parse<Formula>(chance) });
        Assert.IsNull(Use("bow"));
        Run(8);
        Assert.AreEqual(life, EnemyLife);
    }

    [TestMethod]
    public void TheRuleEndsAfterItsShots()
    {
        Start(enemyAt: 8, Bow.Replace("HARM", "10", StringComparison.Ordinal));
        _world.Attach(_enemy, new Deflects([DeflectsTo.Nowhere]) { Shots = 2 });
        for (int shot = 1; shot <= 3; shot++)
        {
            Assert.IsNull(Use("bow", isOnce: true));
            Run(8);
            Assert.AreEqual((shot < 2, shot <= 2 ? 100 : 90), (Has(_enemy, typeof(Deflects)), EnemyLife));
        }
    }

    [TestMethod]
    public void AStatusThatIsRenewedTurnsAsManyShotsAsAtFirst()
    {
        _moreStatuses = """{ "id": "ward", "gives": { "turns": { "rule": "abilities:deflects", "to": "nowhere", "shots": 2 } } },""";
        Start(enemyAt: 8, Bow.Replace("HARM", "10", StringComparison.Ordinal));
        GiveStatus("ward", _enemy, _enemy);
        for (int shot = 1; shot <= 4; shot++)
        {
            Assert.IsNull(Use("bow", isOnce: true));
            Run(8);
            Assert.AreEqual(shot <= 3 ? 100 : 90, EnemyLife);
            if (shot == 1)
            {
                GiveStatus("ward", _enemy, _enemy);
            }
        }
    }

    // It flies 0.1 m in each step, and they run 1 m.
    [TestMethod]
    public void AShotThatIsOvertakenBouncesOffTheWayItFlies()
    {
        Start(enemyAt: 4, Bow.Replace("HARM", "10", StringComparison.Ordinal));
        _world.Attach(_enemy, new Deflects([DeflectsTo.Bounce]));
        _world.Attach(_enemy, new MoveTo(new Walk(new NavigationPlace(new Vector3(14, 0, 0)), 10)));
        EntityId shot = Launch(new(7, 1, 0), new(1, 0, 0), shooter: _user);
        Run(8);

        Projectile turned = View.GetProjectile(shot);
        Assert.AreEqual((1, 1f), (turned.Deflections, turned.Velocity.X));
    }

    // Others stand at 12 and at 16, behind whoever turns it at 8.
    [TestMethod]
    [DataRow(DeflectsTo.Nearest, 0f, "12")]
    [DataRow(DeflectsTo.Facing, -TowardsUser, "12")]
    [DataRow(DeflectsTo.Facing, TowardsUser, "0")]
    [DataRow(DeflectsTo.Facing, 0f, "")]
    [DataRow(DeflectsTo.Shooter, 0f, "0")]
    public void ItGoesWhereTheRuleSays(DeflectsTo to, float facing, string struck)
    {
        Start(enemyAt: 8, Bow.Replace("HARM", "10", StringComparison.Ordinal));
        _world.Remove(_enemy);
        _enemy = Create(8, facing);
        (EntityId near, EntityId far) = (Create(12), Create(16));
        Run(1);
        ShootAt(_enemy, new Deflects([to]));

        string[] harmed = [.. new[] { (_user, "0"), (_enemy, "8"), (near, "12"), (far, "16") }.Where(one => View.Get(one.Item1, _life) < 100).Select(static one => one.Item2)];
        Assert.AreEqual(struck, string.Join(' ', harmed));
    }

    [TestMethod]
    public void WithoutAnotherEnemyItGoesToTheShooterAndWithoutAShooterBackTheWayItCame()
    {
        Start(enemyAt: 8, Bow.Replace("HARM", "10", StringComparison.Ordinal));
        _world.Attach(_enemy, new Deflects([DeflectsTo.Nearest, DeflectsTo.Shooter]));
        Assert.IsNull(Use("bow"));
        Run(2);
        EntityId shot = Assert.ContainsSingle(FindMade());
        _world.Remove(_user);
        Run(5);
        Projectile back = View.GetProjectile(shot);
        Assert.AreEqual((_enemy, default(EntityId)), (back.Shooter, back.Target));
        Assert.IsLessThan(0, back.Velocity.X);
    }

    // One stands behind whoever turns it, another farther away at their side, and a crate at the other side.
    [TestMethod]
    [DataRow("enemy", true, "aside")]
    [DataRow("enemy", false, "behind")]
    [DataRow("breakable", true, "crate")]
    public void TheFirstThatIsPossibleCounts(string targets, bool isBusy, string struck)
    {
        Start(enemyAt: 8, Bow.Replace("HARM", "10", StringComparison.Ordinal), """
            "id": "stare", "targets": "enemy", "range": { "most": 15 }, "windUp": 5, "do": [{ "attach": { "rule": "note" }, "to": "target" }]
            """);
        (EntityId behind, EntityId aside, EntityId crate) = (Create(11), Create(8, z: 6), Create(8, z: -6));
        _crates.Add(crate);
        Run(1);
        if (isBusy)
        {
            Assert.IsNull(_abilities.Use(_world, _enemy, Find("stare"), new(aside)));
        }
        ShootAt(_enemy, new Deflects([DeflectsTo.CurrentTarget, DeflectsTo.Nearest]) { Targets = [targets] });

        string[] harmed = [.. new[] { (_user, "user"), (_enemy, "turner"), (behind, "behind"), (aside, "aside"), (crate, "crate") }
            .Where(one => View.Get(one.Item1, _life) < 100).Select(static one => one.Item2)];
        Assert.AreEqual(struck, string.Join(' ', harmed));
    }

    // It flies along the x axis and touches them 0.3 m beside their middle, with 0.6 m between the two, so 30 degrees from there.
    [TestMethod]
    [DataRow(1f, 0f, -10f, -17.3f)]
    [DataRow(0.5f, 0f, -2.5f, -13f)]
    [DataRow(1f, 0.5f, -12.5f, -13f)]
    public void ItBouncesOffByTheAngleAtWhichItCame(float elasticity, float friction, float x, float z)
    {
        Start(enemyAt: 14, Bow.Replace("HARM", "10", StringComparison.Ordinal));
        EntityId turner = Create(8, z: 0.3f);
        Run(1);
        ShootAt(turner, new Deflects([DeflectsTo.Bounce]) { Bounce = new() { Elasticity = elasticity, Friction = friction } }, steps: 7);

        Projectile shot = View.GetProjectile(Assert.ContainsSingle(FindMade()));
        Assert.AreEqual((1, default(EntityId)), (shot.Deflections, shot.Target));
        Assert.AreEqual(x, shot.Velocity.X, 0.5f);
        Assert.AreEqual(z, shot.Velocity.Z, 0.5f);
    }

    // Whoever turns them has 1 of power.
    [TestMethod]
    public void WhatIsTurnedStraysWithinItsBounds()
    {
        Start(enemyAt: 8, """
            "id": "bow", "targets": "enemy", "range": { "most": 15 }, "do": [{ "shoot": { "what": "ball", "count": 40 } }], "onHit": [{ "strike": { "harm": [{ "least": 1 }] } }]
            """);
        _world.Remove(_enemy);
        _enemy = Create(8, TowardsUser);
        Run(1);
        ShootAt(_enemy, new Deflects([DeflectsTo.Facing]) { Strays = new() { Sideways = Parse<Formula>("20 * power"), Upward = Formula.FromNumber(6) } }, steps: 7);

        Vector3[] ways = [.. FindMade().Select(shot => Vector3.Normalize(View.GetProjectile(shot).Velocity))];
        float[] aside = [.. ways.Select(static way => MathF.Atan2(way.Z, -way.X) * 180 / MathF.PI)];
        float[] up = [.. ways.Select(static way => MathF.Asin(way.Y) * 180 / MathF.PI)];
        Assert.HasCount(40, ways);
        Assert.IsInRange(-20, -10, aside.Min());
        Assert.IsInRange(10, 20, aside.Max());
        Assert.IsInRange(-6, -3, up.Min());
        Assert.IsInRange(3, 6, up.Max());
    }

    [TestMethod]
    public void WhatCannotStrayDrawsNothing()
    {
        double[] left = [.. new AbilityStraying?[] { null, new() { Sideways = Formula.FromNumber(0) }, new() { Sideways = Formula.FromNumber(20), Chance = Formula.FromNumber(0) } }.Select(strays =>
        {
            Start(enemyAt: 8, Bow.Replace("\"HARM\"", "1, \"most\": 90", StringComparison.Ordinal));
            ShootAt(_enemy, new Deflects([DeflectsTo.Shooter]) { Strays = strays });
            return View.Get(_user, _life);
        })];

        Assert.IsLessThan(100, left[0]);
        Assert.AreSequenceEqual([left[0], left[0], left[0]], left);
    }

    // The example of the page: a beginner lets the shot fall, and a master sends it back.
    [TestMethod]
    [DataRow(2, true, 100, 100)]
    [DataRow(8, true, 90, 100)]
    [DataRow(8, false, 100, 90)]
    public void WhatASwordDoesDependsOnTheMasteryOfWhoeverWearsIt(int swordplay, bool isArmed, double user, double enemy)
    {
        _attributes = """[{ "id": "swordplay", "is": 0 }]""";
        _moreEntities = $$"""
            { "id": "swordsman", "body": { "radius": 0.4, "height": 1.8 }, "equipment": "human", "attributes": { "swordplay": {{swordplay}} },
              "holds": [{{(isArmed ? """{ "item": "sword", "slots": ["main"] }""" : "")}}],
              "rules": {
                "parry": { "rule": "abilities:deflects", "while": "wears(sword) and swordplay < 5", "to": "ground" },
                "return": { "rule": "abilities:deflects", "while": "wears(sword) and swordplay >= 5", "to": ["currentTarget", "shooter"],
                  "strays": { "sideways": "20 - 2 * swordplay", "chance": "swordplay < 8 ? 1 : 0" } } } },
            """;
        Start(enemyAt: 14, Bow.Replace("HARM", "10", StringComparison.Ordinal));
        _enemy = _world.Create(_entities.Make(new DefinitionId("swordsman"), new NavigationPlace(new Vector3(8, 0, 0))));
        Run(1);
        Assert.IsNull(Use("bow"));
        Run(20);

        Assert.AreEqual((user, enemy), (View.Get(_user, _life), EnemyLife));
    }

    [TestMethod]
    [DataRow(false, 100)]
    [DataRow(true, 90)]
    public void WhatFallsToTheGroundBurstsThereOnlyIfItSaysSo(bool bursts, double life)
    {
        using BepuSolidGround ground = new();
        SolidObstacles solids = new(ground);
        _physics = new(solids);
        solids.Set(7, new BoxShape(new(60, 1, 60), Quaternion.Identity), new(0, -0.5f, 0));
        Start(enemyAt: 8, Powerful.Replace("HIT", """{ "area": { "sphere": 3, "counts": "enemy", "do": [{ "strike": { "harm": [{ "kind": "fire", "least": 10 }] } }] } }""", StringComparison.Ordinal));
        EntityId near = Create(9.5f);
        Run(1);
        ShootAt(_enemy, new Deflects([DeflectsTo.Ground]) { Bursts = bursts });

        // It is the burst of whoever turned it, so it spares them.
        Assert.AreEqual((100, life, 100), (EnemyLife, View.Get(near, _life), View.Get(_user, _life)));
    }

    [TestMethod]
    public void WhatASplitShotShootsIsThatOfWhoeverTurnedItAndCountsAsTurned()
    {
        Start(enemyAt: 8, """
            "id": "bow", "targets": "enemy", "range": { "most": 15 }, "do": [{ "shoot": { "what": "ball" } }], "onHit": [{ "shoot": { "what": "ball", "count": 2, "spread": 90, "onHit": [{ "gives": { "mana": 1 }, "to": "user" }] } }]
            """);
        _world.Attach(_enemy, new Deflects([DeflectsTo.Shooter]));
        Assert.IsNull(Use("bow"));
        for (int steps = 0; FindMade().Length < 2; steps++)
        {
            Assert.IsLessThan(30, steps);
            Run(1);
        }
        foreach (EntityId splinter in FindMade())
        {
            Assert.AreEqual((_enemy, 1), (View.GetProjectile(splinter).Shooter, View.GetProjectile(splinter).Deflections));
        }
    }

    [TestMethod]
    public void AFaultInTheRuleIsFoundAtLoad() =>
        WrongRecords.AssertEachIsAProblem(
            "entities/all.json",
            records =>
            {
                _moreEntities = $"\n{records},";
                return Build(Bow.Replace("HARM", "10", StringComparison.Ordinal));
            },
            [
                new(""" "to": "nowhere", "shots": 0 """, "'shots' is 1 or more"),
                new(""" "to": "shooter", "bursts": true """, "'bursts' goes with 'to' of 'ground'"),
                new(""" "to": [] """, "'to' says where"),
                new(""" "to": ["bounce", "shooter"] """, "nothing stands after 'bounce'"),
                new(""" "to": "nearest", "targets": "point" """, "goes without 'point'"),
                new(""" "to": "nearest", "targets": "friend" """, "There is no kind of target 'friend'"),
                new(""" "to": "shooter", "bounce": {} """, "'bounce' goes with"),
                new(""" "to": "bounce", "bounce": { "friction": 1 } """, "'friction' from 0 to below 1"),
                new(""" "to": "shooter", "strays": { "upward": 200 } """, "from 0 to 180 degrees"),
                new(""" "to": "shooter", "strays": { "upward": "user.power" } """, "'upward' reads the 'user'"),
                new(""" "to": "nowhere", "angle": 400 """, "'angle' is above 0"),
                new(""" "to": "nowhere", "counts": "friend" """, "There is no kind of target 'friend'"),
                new(""" "to": "nowhere", "costs": { "rage": 5 } """, "no amount 'rage'"),
                new(""" "to": "nowhere", "chance": "user.power" """, "'chance' reads the 'user'"),
                new(""" "to": "nowhere", "marks": ["beam"] """, "No ability with the mark 'beam' shoots"),
            ],
            static members => $$""" "body": { "radius": 0.4, "height": 1.8 }, "rules": { "turns": { "rule": "abilities:deflects", {{members}} } } """);

    private static Dictionary<string, float> CostOf(float mana) => new() { ["mana"] = mana };
}
