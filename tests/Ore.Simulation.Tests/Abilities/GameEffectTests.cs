// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Globalization;
using System.Numerics;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Navigation.DotRecast;
using Ore.Physics.Shapes;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Commands;
using Ore.Simulation.Definitions;
using Ore.Simulation.Facts;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Projectiles;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Things;

namespace Ore.Simulation.Tests.Abilities;

/// <summary>Effects that are commands: those of the engine that take somebody elsewhere and draw them in, and one that a game adds with nothing but what is public, which drains
/// them. The user stands at 0 on a floor of 40 m by 40 m, and everybody has 100 life at most.</summary>
[TestClass]
public sealed partial class GameEffectTests
{
    private const string Arrow = """
        "targets": "enemy", "range": { "most": 15 }, "do": [{ "shoot": { "what": "arrow" } }]
        """;

    private static readonly NavigationMesh Floor = NavigationMesh.Build(
        new NavigationGeometry { Vertices = [new(-20, 0, -20), new(-20, 0, 20), new(20, 0, 20), new(20, 0, -20)], Triangles = [0, 1, 2, 0, 2, 3], TriangleLayers = [1, 1] },
        new NavigationMeshSettings());

    private sealed class Hundred : Value<FullLife>
    {
        protected internal override void Describe(in FullLife question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected internal override double GetBase(in FullLife question, WorldView world) => 100;
    }

    private sealed record Drain(EntityId To, double Amount) : RuleParameters;

    private sealed class DrainRule(Life life) : Rule<Drain>, IReactTo<Attached>
    {
        private readonly Life _life = life;

        public void React(RuleContext rule, in Attached happened)
        {
            rule.Request(_life.Harm, new Harm(rule.Owner, Parameters(rule).Amount)).MayBeRefused();
            rule.Request(_life.Heal, new Heal(Parameters(rule).To, Parameters(rule).Amount)).MayBeRefused();
            rule.End();
        }
    }

    /// <summary>Whoever strikes the owner dies or is gone.</summary>
    private sealed record Banishes(bool Kills) : RuleParameters;

    private sealed class BanishesRule(Life life) : Rule<Banishes>, IReactTo<Struck>
    {
        private readonly Life _life = life;

        public void React(RuleContext rule, in Struck happened)
        {
            if (Parameters(rule).Kills)
            {
                rule.Request(_life.Kill, new Kill(happened.Outcome.Context.Source));
            }
            else
            {
                rule.Remove(happened.Outcome.Context.Source);
            }
        }
    }

    private readonly Dictionary<EntityId, float> _power = [];
    private string _blows = "{}";
    private float _turnRate = float.PositiveInfinity;
    private GameSetup _setup = null!;
    private RuleSchema _schema = null!;
    private Life _life = null!;
    private Simulation.Abilities.Abilities _abilities = null!;
    private World _world = null!;
    private EntityId _user;

    [TestMethod]
    public void SomebodyIsTakenToThePointThatWasAimedAt()
    {
        Start("""
            "targets": "point", "range": { "most": 10 }, "do": [{ "command": "put", "who": "user", "at": "point" }]
            """);

        Use(new(new NavigationPlace(new(6, 0, 3))));
        Run(2);

        Assert.AreEqual(0, Vector3.Distance(new(6, 0, 3), PlaceOf(_user)), 0.1f);
    }

    [TestMethod]
    public void EverybodyInAnAreaIsDrawnToItsMiddleByTheirShare()
    {
        Start("""
            "targets": "point", "range": { "most": 10 },
            "do": [{ "area": { "sphere": 4, "counts": "enemy", "atEdge": 0.5, "do": [{ "command": "pull", "who": "target", "towards": "middle", "metres": 2 }] } }]
            """);
        EntityId near = Create(6, 2), far = Create(3);

        Use(new(new NavigationPlace(new(6, 0, 0))));
        Run(10);

        // The share goes by the distance of the middles, of which one is 0.2 m and the other 0.9 m above the ground.
        Assert.AreEqual(0, Vector3.Distance(new(6, 0, 2 - (2 * ShareAt(2))), PlaceOf(near)), 0.05f);
        Assert.AreEqual(0, Vector3.Distance(new(3 + (2 * ShareAt(3)), 0, 0), PlaceOf(far)), 0.05f);

        static float ShareAt(float metres) => 1 - (0.5f * MathF.Sqrt((metres * metres) + (0.7f * 0.7f)) / 4);
    }

    [TestMethod]
    public void AShotHasTheNumbersOfItsUserFromWhenItLeftAndThoseOfTheTargetFromTheHit()
    {
        Start($$"""
            {{Arrow}}, "onHit": [{ "command": "drain", "from": "target", "to": "user", "amount": "10 + user.power" }, { "command": "wound", "who": "target", "amount": "target.power" }]
            """);
        EntityId enemy = Create(10);
        _world.Request(_life.SetLife, new SetLife(_user, 50));
        (_power[_user], _power[enemy]) = (5, 1);

        Use(new(enemy));
        Run(2);
        Assert.AreEqual(100, LifeOf(enemy), "it still flies");
        (_power[_user], _power[enemy]) = (50, 3);
        Run(10);

        Assert.AreEqual(100 - 15 - 3, LifeOf(enemy));
        Assert.AreEqual(65, LifeOf(_user));
    }

    [TestMethod]
    [DataRow("\"do\": {0}", 85)]
    [DataRow("\"do\": [{{ \"shoot\": {{ \"what\": \"arrow\" }} }}], \"onHit\": {0}", 90)]
    public void ACommandReadsTheHarmThatAReactionAnswersAndItsUserWhereItIsDone(string members, double left)
    {
        const string Effects = """[{ "command": "heal", "who": "user", "amount": "harm.done * user.power" }]""";
        Start($"{Near} \"on\": \"struck\", {string.Format(CultureInfo.InvariantCulture, members, Effects)}");
        _world.Attach(_user, new KnownAbilities([new(_abilities.Find(new("tried"))!)]));
        EntityId enemy = Create(10);
        _power[_user] = 0.25f;
        Run(1);

        _world.Request(_life.Strike, new Strike(_user, enemy, new BlowNumbers([new HarmRange(default, 20, 20)])));
        Run(2);
        _power[_user] = 0.5f;
        Run(10);

        Assert.AreEqual(left, LifeOf(_user));
    }

    [TestMethod]
    [DataRow("harmed", "{0}", DisplayName = "At once")]
    [DataRow("struck", "{0}", DisplayName = "To a blow alone, which it is not")]
    [DataRow("harmed", "{{ \"area\": {{ \"sphere\": 1, \"counts\": \"enemy\", \"do\": [{0}] }} }}", DisplayName = "In an area")]
    [DataRow("harmed", "{{ \"chain\": {{ \"most\": 1, \"within\": 1, \"counts\": \"enemy\", \"do\": [{0}] }} }}", DisplayName = "In a chain")]
    [DataRow("struck", "{{ \"command\": \"use\", \"who\": \"user\", \"ability\": \"at_once\", \"target\": \"target\" }}", DisplayName = "By an ability that is immediate")]
    public void NoReactionAnswersWhatACommandOfAReactionDoes(string on, string effect)
    {
        const string Harm = """{ "command": "harm", "who": "target", "amount": 1, "source": "user" }""";
        Start($$"""
            {{Near}} "on": "{{on}}", "do": [{{string.Format(CultureInfo.InvariantCulture, effect, Harm)}}] },
            { "id": "at_once", "isImmediate": true, {{Near}} "do": [{ "strike": { "harm": [{ "least": 1 }] } }]
            """);
        EntityId enemy = Create(5);
        foreach (EntityId who in (EntityId[])[_user, enemy])
        {
            _world.Attach(who, new KnownAbilities([new(_abilities.Find(new("tried"))!)]));
        }
        Run(1);

        _world.Request(_life.Strike, new Strike(_user, enemy, new BlowNumbers([new HarmRange(default, 1, 1)])));
        Run(5);

        Assert.AreEqual((99, 99), (LifeOf(_user), LifeOf(enemy)));
    }

    [TestMethod]
    public void AShotCarriesWhereItLeftFromBesideTheNumbersOfItsCommands()
    {
        _blows = """{ "avoidance": [{ "kind": "block", "end": "blocked", "kept": 0.5, "chance": "distance > 5 ? 1 : 0" }] }""";
        Start($$"""
            {{Arrow}}, "onHit": [{ "command": "wound", "who": "target", "amount": "user.power" }, { "strike": { "harm": [{ "least": 20 }] } },
              { "chance": 0, "strike": { "harm": [{ "least": 20 }] } }]
            """);
        EntityId enemy = Create(10);
        _power[_user] = 5;

        Use(new(enemy));
        Run(2);
        _power[_user] = 50;
        _world.PutBodies([new BodyPlacement(_user, new NavigationPlace(new(9, 0, 3)), 0)]);
        Run(10);

        Assert.IsLessThan(5, Vector3.Distance(PlaceOf(_user), PlaceOf(enemy)));
        Assert.AreEqual(100 - 5 - 10, LifeOf(enemy));
    }

    [TestMethod]
    [DataRow("exceptMarks", 20, 10, DisplayName = "All but spells")]
    [DataRow("marks", 10, 20, DisplayName = "Only spells")]
    public void AStepOfAvoidanceCountsByTheMarksOfTheAbilityAlsoForAShotAndABlowWithoutOneHasNone(string member, double ofSpell, double ofOther)
    {
        _blows = $$"""{ "avoidance": [{ "kind": "block", "end": "blocked", "kept": 0.5, "chance": 1, "{{member}}": ["spell"] }] }""";
        Start($$"""{{Arrow}}, "marks": ["spell"], "onHit": [{ "strike": { "harm": [{ "least": 20 }] } }]""");
        EntityId enemy = Create(10);

        Use(new(enemy));
        Run(12);
        Assert.AreEqual(100 - ofSpell, LifeOf(enemy));

        _world.Request(_life.Strike, new Strike(enemy, _user, new BlowNumbers([new HarmRange(default, 20, 20)])));
        Run(1);
        Assert.AreEqual(100 - ofSpell - ofOther, LifeOf(enemy));
    }

    [TestMethod]
    public void AStepOfAvoidanceForAMarkThatNoAbilityHasIsAProblem()
    {
        _blows = """{ "avoidance": [{ "kind": "dodge", "chance": 1, "exceptMarks": ["spel"] }] }""";
        AssertFailedException problem = Assert.ThrowsExactly<AssertFailedException>(() => Start($$"""{{Arrow}}, "marks": ["spell"], "onHit": [{ "strike": { "harm": [{ "least": 20 }] } }]"""));
        Assert.Contains("No ability has the mark 'spel'", problem.Message);
    }

    [TestMethod]
    public void WhatAShotDoesWithTheNumbersOfAUserWhoIsGoneIsDoneUnlessItNamesThem()
    {
        Start($$"""
            {{Arrow}}, "onHit": [{ "command": "drain", "from": "target", "to": "user", "amount": 40 }, { "command": "wound", "who": "target", "amount": "user.power" }]
            """);
        EntityId enemy = Create(10);
        _power[_user] = 5;

        Use(new(enemy));
        Run(2);
        _world.Remove(_user);
        Run(10);

        Assert.AreEqual(95, LifeOf(enemy));
    }

    private const string Near = """ "targets": "enemy", "range": { "most": 15 }, """;

    [TestMethod]
    [DataRow(0.3f, 0f, 5f)]
    [DataRow(0.6f, 5.6f, 0f)]
    public void WhoeverPressesAgainstTheUserIsPushedTheWayTheUserLooks(float at, float x, float z)
    {
        Start($$""" {{Near}} "isImmediate": true, "do": [{ "command": "push", "who": "target", "from": "user", "metres": 5, "nearerThan": 0.5, "along": "user" }] """);
        EntityId enemy = Create(at);

        Use(new(enemy));
        Run(8);

        Assert.AreEqual(0, Vector3.Distance(new(z > 0 ? at : x, 0, z), PlaceOf(enemy)), 0.1f);
    }

    [TestMethod]
    public void AnEffectReadsWhatThoseBeforeItHaveCounted()
    {
        Start($$"""
            {{Near}} "do": [{ "sets": [{ "fact": "hits", "add": 1 }] }, { "when": "hits == 3", "command": "wound", "who": "target", "amount": 50 },
              { "when": "hits == 3", "sets": [{ "fact": "hits", "to": 0 }] }]
            """);
        EntityId enemy = Create(5);
        foreach (double left in (double[])[100, 100, 50, 50, 50, 0])
        {
            Use(new(enemy));
            Run(2);
            Assert.AreEqual(left, LifeOf(enemy));
        }
        Assert.AreEqual(0, Hits);
    }

    [TestMethod]
    [DataRow("\"do\": {0}")]
    [DataRow("\"do\": [{{ \"shoot\": {{ \"what\": \"arrow\" }} }}], \"onHit\": {0}")]
    [DataRow("\"do\": [{{ \"area\": {{ \"sphere\": 2, \"counts\": \"enemy\", \"do\": {0} }} }}]")]
    public void AnEffectReadsWhatABlowBeforeItHasDone(string members)
    {
        const string Effects = """[{ "strike": { "harm": [{ "least": 60 }] } }, { "when": "target.life_share < 0.5", "command": "wound", "who": "target", "amount": 7 }]""";
        Start(Near + string.Format(CultureInfo.InvariantCulture, members, Effects));
        EntityId enemy = Create(5);
        Use(new(enemy));
        Run(10);
        Assert.AreEqual(33, LifeOf(enemy));
    }

    [TestMethod]
    public void InAnAreaTheNextReadsWhatWasDoneToTheOneBefore()
    {
        Start($$"""
            {{Near}} "do": [{ "area": { "sphere": 3, "counts": "enemy", "do": [{ "when": "hits == 0", "strike": { "harm": [{ "least": 10 }] } }, { "sets": [{ "fact": "hits", "add": 1 }] }] } }]
            """);
        EntityId[] enemies = [Create(5), Create(6)];
        Use(new(enemies[0]));
        Run(2);
        Assert.AreSequenceEqual([90, 100], enemies.Select(LifeOf).Order());
        Assert.AreEqual(2, Hits);
    }

    [TestMethod]
    [DataRow(true, 100 - 10 - 5 - 20)]
    [DataRow(false, 100 - 10 - 5)]
    public void TheListIsFinishedWithoutTheUserExceptForWhatNeedsThem(bool dies, double left)
    {
        Start($$"""
            {{Near}} "do": [{ "strike": { "harm": [{ "least": 10 }] } }, { "when": "target.life_share < 1", "command": "wound", "who": "target", "amount": 5 },
              { "command": "wound", "who": "target", "amount": "user.power" }, { "shoot": { "what": "arrow" } }], "onHit": [{ "command": "wound", "who": "user", "amount": 1 }]
            """);
        _power[_user] = 20;
        EntityId enemy = Create(5);
        _world.Attach(enemy, new Banishes(dies));
        Use(new(enemy));
        Run(10);
        Assert.AreEqual(left, LifeOf(enemy));
        Assert.AreEqual(dies, _world.View.Exists(_user));
    }

    [TestMethod]
    [DataRow(true, 0)]
    [DataRow(false, 1)]
    public void OfTwoEffectsThatExcludeEachOtherOneIsDoneIfItsConditionCannotComeTrueByTheOther(bool isNotFirst, double hits)
    {
        const string IfDead = """{ "when": "not (target.life_share > 0)", "sets": [{ "fact": "hits", "add": 1 }] }""";
        const string IfAlive = """{ "when": "target.life_share > 0", "command": "wound", "who": "target", "amount": 100 }""";
        Start($"{Near} \"on\": \"dies\", \"do\": [{(isNotFirst ? $"{IfDead}, {IfAlive}" : $"{IfAlive}, {IfDead}")}]");
        _world.Attach(_user, new KnownAbilities([new(_abilities.Find(new("tried"))!)]));
        EntityId enemy = Create(5);
        Run(1);
        _world.Request(_life.Harm, new Harm(_user, 100) { Source = enemy });
        Run(3);
        Assert.AreEqual(0, LifeOf(enemy));
        Assert.AreEqual(hits, Hits);
    }

    // It is 5 metres to the enemy.
    [TestMethod]
    [DataRow(""" "when": "distance > 4 and not behind", "command": "wound", "who": "target", "amount": 5 """)]
    [DataRow(""" "chance": "distance > 4 ? 1 : 0", "command": "wound", "who": "target", "amount": 5 """)]
    [DataRow(""" "command": "wound", "who": "target", "amount": "distance" """)]
    [DataRow(""" "when": "distance > 4", "attach": { "rule": "ore:harm-over-time", "amount": 5, "seconds": 1 }, "to": "target" """)]
    [DataRow(""" "chance": "distance > 4 ? 1 : 0", "attach": { "rule": "ore:harm-over-time", "amount": 5, "seconds": 1 }, "to": "target" """)]
    [DataRow(""" "when": "distance > 4", "sets": [{ "fact": "hits", "add": 1 }] }, { "when": "hits == 1", "command": "wound", "who": "target", "amount": 5 """)]
    public void InWhatIsNoBlowTheDistanceIsBetweenTheUserAndTheTargetToo(string effect)
    {
        Start($$""" {{Near}} "do": [{ {{effect}} }] """);
        EntityId enemy = Create(5);

        Use(new(enemy));
        Run(15);

        Assert.AreEqual(95, LifeOf(enemy), 0.001);
    }

    [TestMethod]
    public void AnEffectComesTheLaterTheFartherAwayItIsAimedAtSomebodyOrAtAPoint()
    {
        Assert.AreEqual((5, 11, 5, 11), (StepsUntil(4, isAtPoint: false), StepsUntil(10, isAtPoint: false), StepsUntil(4, isAtPoint: true), StepsUntil(10, isAtPoint: true)));

        int StepsUntil(float x, bool isAtPoint)
        {
            Start("""
                "targets": ["enemy", "point"], "range": { "most": 15 },
                "do": [{ "delayed": { "after": "distance(user, point) / 10", "do": [{ "area": { "sphere": 2, "counts": "enemy", "do": [{ "command": "wound", "who": "target", "amount": 10 }] } }] } }]
                """);
            EntityId enemy = Create(x);
            Use(isAtPoint ? new(new NavigationPlace(new Vector3(x, 0, 0))) : new(enemy));
            Run(1);
            int steps = 0;
            for (; LifeOf(enemy) == 100 && steps < 30; steps++)
            {
                Run(1);
            }
            return steps;
        }
    }

    [TestMethod]
    public void WhereAShotEndsThePointIsThere()
    {
        Start(""" "targets": "point", "range": { "most": 15 }, "do": [{ "shoot": { "what": "arrow" } }], "onHit": [{ "command": "wound", "who": "target", "amount": "distance(user, point)" }] """);
        EntityId inTheWay = Create(5);

        Use(new(new NavigationPlace(new Vector3(12, 0, 0))));
        Run(10);

        Assert.IsInRange(94, 96.5, LifeOf(inTheWay));
    }

    [TestMethod]
    public void WhomTheUserHoldsIsPulledAsFarAsThePointIsAway()
    {
        Start(""" "targets": "point", "range": { "most": 15 }, "do": [{ "command": "pull", "who": "held", "towards": "point", "metres": "distance(user, point)" }] """);
        EntityId held = Create(-6);
        _world.Attach(new Attach(held, new Lift { Height = 1.5f }) { Source = _user });
        Run(5);

        Use(new(new NavigationPlace(new Vector3(4, 0, 3))));
        Run(15);

        Vector3 way = PlaceOf(held) - new Vector3(-6, 0, 0);
        Assert.AreEqual(5, (way with { Y = 0 }).Length(), 0.1f);
        Assert.AreEqual(0, Vector3.Cross(Vector3.Normalize(way with { Y = 0 }), Vector3.Normalize(new(10, 0, 3))).Length(), 0.02f);
    }

    [TestMethod]
    public void WhoIsMadeAtSomebodyInTheAirStandsOnTheGround()
    {
        Start(""" "targets": "enemy", "range": { "most": 15 }, "do": [{ "command": "spawn", "what": "post", "count": 1, "at": "target" }] """);
        EntityId lifted = Create(4);
        _world.Attach(lifted, new Lift { Height = 8 });
        Run(5);

        Use(new(lifted));
        Run(3);

        List<EntityId> all = [];
        _world.View.FindPlaced(all);
        EntityId post = Assert.ContainsSingle(all.Where(one => one != lifted && one != _user));
        Assert.AreEqual(0, PlaceOf(post).Y, 0.2f);
    }

    [TestMethod]
    public void ThePlacesOfAnAbilityAreKnownNowhereElseAndNothingInALevelHasTheirNames()
    {
        Start(""" "targets": "self", "do": [{ "command": "wound", "who": "user", "amount": 1 }] """);
        Assert.Contains("known only in an ability", _setup.Commands.Check("put", ["user", "point"])!);
        Assert.Contains("known only in an ability", _setup.Commands.Check("wound", ["user", "distance(user, point)"])!);

        Assert.Contains("name of a place", Assert.ContainsSingle(Build(
            """ "targets": "self", "do": [{ "command": "wound", "who": "user", "amount": 1 }] """, """[{ "id": "point", "what": "post", "at": [0, 0, 0] }]""")).Message);
    }

    [TestMethod]
    public void NoShotBeginsAtAThingThatIsNowhere() => Assert.Contains("neither a body nor a volume", Assert.ContainsSingle(Build(
        """ "targets": "enemy", "range": { "most": 15 }, "do": [{ "shoot": { "what": "arrow", "from": "statue" } }], "onHit": [{ "strike": { "harm": [{ "least": 1 }] } }] """,
        """[{ "id": "statue", "what": "picture", "at": [0, 0, 0] }]""")).Message);

    [TestMethod]
    [DataRow("shake_camera", null, "1")]
    [DataRow("animate", "user", null, "1", "2")]
    [DataRow("animate", "user", "wave", null, null, null, null, "0.5", null, null, "0.7")]
    public void ACommandIsCheckedThoughSomeOfItIsKnownOnlyLater(string command, params string?[] arguments)
    {
        Start(""" "targets": "self", "do": [{ "command": "wound", "who": "user", "amount": 1 }] """);

        Assert.IsNull(_setup.Commands.Check(command, arguments));
    }

    [TestMethod]
    [DataRow("all", true)]
    [DataRow("fire", true)]
    [DataRow("", false)]
    [DataRow(" fire", false)]
    [DataRow("a:b:c", false)]
    public void OnlyWhatCanBeAnIdNamesACooldown(string what, bool isKnown)
    {
        Start(""" "targets": "self", "do": [{ "command": "wound", "who": "user", "amount": 1 }] """);

        Assert.AreEqual(isKnown, _setup.Commands.Check("end_cooldowns", ["user", what]) is null);
    }

    private IReadOnlyList<ContentProblem> Build(string ability, string level = "[]")
    {
        GameSetup setup = _setup = new(new MemoryContentFiles
        {
            ["abilities/all.json"] = $$"""[{ "id": "tried", {{ability}} }]""",
            ["entities/all.json"] = """
                [{ "id": "arrow", "projectile": { "speed": 20, "seconds": 2, "radius": 0.2 } }, { "id": "post", "body": { "radius": 0.4, "height": 1 } }, { "id": "picture" }]
                """,
            ["levels/yard.json"] = level,
            ["combat/blows.json"] = _blows,
            ["facts/all.json"] = """[{ "id": "hits", "type": "number" }]""",
        });
        setup.Facts.AddRole("stranger");
        foreach (string role in (string[])["user", "target", "stranger"])
        {
            setup.Facts.AddName(new GameName($"{role}.power", FormulaType.Number, scope => _power.GetValueOrDefault(scope[role])));
        }
        setup.Facts.AddFunction(GameFunction.Of<EntityDefinition>("speed_of", FormulaType.Number, static (_, what) => what.Projectile!.Speed));
        setup.Rules.AddProjectiles(new ProjectileOptions());
        Life life = _life = setup.Rules.AddLife(new Hundred(), steps: setup.AddBlowSteps());
        setup.AddHarmBonuses(life);
        setup.AddLifeEffects(life);
        setup.Rules.AddMovement(new MovementOptions
        {
            TurnRateOf = (_, _) => _turnRate,
            Walks = new WalkSettings
            {
                LeastProgressMeters = 0.05f,
                WaitSeconds = 1,
                ForceSeconds = 1,
                StallSeconds = 4,
                BlockedSeconds = 10,
                ArrivalMeters = 0.05f,
                NearGoalMeters = 0.5f,
                NearGoalSeconds = 1,
            },
            AgentTypes = [new() { Radius = 0.4f, Height = 1.8f, StandingLayers = 1, PathLayers = 1 }],
        });
        ActorOrders orders = setup.Rules.AddOrders(new OrderOptions { Line = new StackId("orders") { IsLine = true } });
        setup.Rules.AddRule("drain", 1, new DrainRule(life));
        setup.Rules.AddRule("banishes", 1, new BanishesRule(life));
        CommandParameter who = CommandParameter.Somebody("who");
        setup.AddOrderCommands(orders);
        setup.AddCameraShakes();
        setup.AddClocks();
        setup.Commands.Add(
            "drain", [CommandParameter.Somebody("from"), CommandParameter.Somebody("to"), CommandParameter.Formula("amount", 0)],
            static call => new Attach(call["from"], new Drain(call["to"], call.GetNumber("amount"))), waits: false);
        setup.Commands.Add(
            "wound", [who, CommandParameter.Formula("amount", 0), CommandParameter.Formula("times", 0).AsOptional()], life.Harm,
            static call => new Harm(call["who"], call.GetNumber("amount") * (call.Has("times") ? call.GetNumber("times") : 1)));
        EntityDefinitions entities = setup.AddEntities(new EntityOptions { GetStates = made => made.Body is null ? [] : [life.WithFull()] });
        Levels levels = setup.AddLevels(entities);
        _abilities = setup.AddAbilities(new AbilityOptions
        {
            Life = life,
            Orders = orders,
            Entities = entities,
            Levels = levels,
            Actions = new StackId("actions") { IsLine = true },
            GetSpeed = static (_, _) => 3,
            TargetKinds = new Dictionary<string, Func<WorldView, EntityId, EntityId, bool>> { ["enemy"] = static (_, user, target) => user != target },
        });
        setup.TryBuild(out _schema!, out IReadOnlyList<ContentProblem> problems);
        return problems;
    }

    private void Start(string ability)
    {
        IReadOnlyList<ContentProblem> problems = Build(ability);
        Assert.IsEmpty(problems, string.Join('\n', problems));
        _world = new World(_schema, ticksPerSecond: 10, seed: 1, navigator: new DotRecastNavigator(Floor));
        _user = Create(0);
    }

    private EntityId Create(float x, float z = 0) => _world.Create(new NewEntity
    {
        States = [_life.WithFull()],
        Body = new CylinderShape(0.4f, 1.8f),
        Place = new(new Vector3(x, 0, z)),
    });

    private void Use(AbilityTarget target)
    {
        _world.Land();
        Assert.IsNull(_abilities.Use(_world, _user, _abilities.Find(new("tried"))!, target));
    }

    private Vector3 PlaceOf(EntityId who) => _world.View.GetPlace(who).Position;

    private double Hits => _world.View.GetFact(_setup.Facts["hits"]);

    private double LifeOf(EntityId who) => _world.View.Get(who, _life);

    // Saves and loads the world after each step.
    private void Run(int steps, bool throws = true)
    {
        for (; steps > 0; steps--)
        {
            _world.ThrowsOnRuleError = throws;
            _world.Step();
            _world.Events.Deliver();
            if (_world.Errors.Count > 0)
            {
                continue;
            }
            StateSnapshot snapshot = _world.CreateSnapshot();
            _world.CopyTo(snapshot);
            _world = World.Load(_schema, snapshot.ToJson(), navigator: new DotRecastNavigator(Floor));
        }
    }
}
