// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json;
using Ore.AI.Decisions;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Simulation;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Definitions;
using Ore.Simulation.Facts;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Triggers;

namespace Ore.AI.Tests.Decisions;

[TestClass]
public sealed class DormantTests
{
    private const int TicksPerSecond = 10;

    private const string Rises = """ "waitSeconds": 0.5, "rises": { "clip": "dig_out", "seconds": 2 }, "sets": { "rising": 0, "shown": 0.6, "awake": 2 } """;

    private sealed class Full : Value<FullLife>
    {
        protected override void Describe(in FullLife question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected override double GetBase(in FullLife question, WorldView world) => 100;
    }

    private sealed record Scene : RuleParameters;

    private sealed class SceneRule(ConditionKind held) : Rule<Scene>
    {
        private readonly ConditionKind _held = held;

        protected override IEnumerable<Claim> GetClaims(Scene parameters, EntityId owner) => [_held.On(owner)];
    }

    private readonly HashSet<EntityId> _enemies = [];
    private EntityDefinitions _entities = null!;
    private Awareness _awareness = null!;
    private Life _life = null!;
    private TellOperation<Signal> _signals = null!;
    private FactDefinition _sleep = null!;
    private RuleSchema _schema = null!;
    private World _world = null!;

    private string[] Load(string sleeps)
    {
        GameSetup setup = new(new MemoryContentFiles
        {
            ["facts/all.json"] = """
                [{ "id": "sleep", "type": "choice", "of": "actor", "values": ["asleep", "rising", "shown", "awake"], "onlyRises": true },
                 { "id": "night", "type": "choice", "values": ["dark", "light"] }]
                """,
            ["entities/all.json"] = $$"""
                [{ "id": "person", "body": { "radius": 0.4, "height": 1.8 } },
                 { "id": "sentry", "inherits": "person", "rules": { "sight": { "rule": "ai:sight", "range": 12 } } },
                 { "id": "caller", "inherits": "person", "rules": { "calls": { "rule": "ai:calls-for-help", "range": 6, "share": 0.5 } } },
                 { "id": "ghoul", "inherits": "person", "rules": { "sight": { "rule": "ai:sight", "range": 5 }, "sleeps": { "rule": "ai:dormant", {{sleeps}} } } }]
                """,
        });
        RuleSchemaBuilder rules = setup.Rules;
        _signals = setup.Signals;
        _life = rules.AddLife(new Full());
        rules.AddMovement(new MovementOptions
        {
            Walks = new WalkSettings
            {
                LeastProgressMeters = 0.05f,
                WaitSeconds = 1,
                ForceSeconds = 1,
                StallSeconds = 3,
                BlockedSeconds = 6,
                ArrivalMeters = 0.05f,
                NearGoalMeters = 0.6f,
                NearGoalSeconds = 1.5f,
            },
            AgentTypes = [],
        });
        ActorOrders orders = rules.AddOrders(new OrderOptions { Line = new StackId("orders") { IsLine = true } });
        setup.AddOrderCommands(orders);
        rules.AddRule("test:scene", 1, new SceneRule(rules.AddClaim("held", new ClaimOptions { HoldsTarget = true })));
        _awareness = rules.AddAwareness(new AwarenessOptions { Life = _life, CanNotice = static (_, _, _) => true, Alarms = static (_, _, _) => true });
        setup.AddBrain(new BrainOptions
        {
            Life = _life,
            Awareness = _awareness,
            Orders = orders,
            IsHostile = (_, one, other) => _enemies.Contains(one) != _enemies.Contains(other),
            MakeAttack = static (_, _, _) => null,
        });
        _entities = setup.AddEntities(new EntityOptions { GetStates = _ => [_life.WithFull()] });
        if (!setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems))
        {
            return [.. problems.Select(static problem => $"{problem.JsonPath} {problem.Message}")];
        }
        _sleep = setup.Facts["sleep"];
        _schema = schema;
        _world = new World(schema, TicksPerSecond, seed: 1) { ThrowsOnRuleError = true };
        return [];
    }

    [TestMethod]
    [DataRow("sight", "enemy", true)]
    [DataRow("sight", "friend", false)]
    [DataRow("sight", "alarm", false)]
    [DataRow("alarm", "alarm", true)]
    [DataRow("alarm", "enemy", false)]
    [DataRow("harm", "blow", true)]
    [DataRow("harm", "refused harm", true)]
    [DataRow("harm", "enemy", false)]
    [DataRow("signal", "signal", true)]
    [DataRow("signal", "blow", false)]
    public void SomebodyRisesOnlyForWhatWakesThem(string wakesOn, string what, bool rises)
    {
        Assert.IsEmpty(Load($"""
            "fact": "owner.sleep", "wakesOn": "{wakesOn}", {Rises}
            """));
        EntityId ghoul = Create("ghoul", 0);
        Run(10);
        Assert.AreEqual("asleep", Sleep(ghoul));

        switch (what)
        {
            case "enemy":
                CreateEnemy(3);
                break;
            case "friend":
                Create("person", 3);
                break;
            case "alarm":
                Create("sentry", 10);
                CreateEnemy(20);
                break;
            case "blow":
                _world.Request(_life.Strike, new Strike(ghoul, CreateEnemy(20), new BlowNumbers([new HarmRange(default, 5, 5)])));
                break;
            case "refused harm":
                _world.Attach(ghoul, new Invulnerable());
                _world.Request(_life.Harm, new Harm(ghoul, 5));
                break;
            default:
                _world.Request(_signals, new Signal(ghoul, default));
                break;
        }
        Run(35);

        Assert.AreEqual(rises ? "awake" : "asleep", Sleep(ghoul));
        Assert.AreEqual(!rises, Has<Dormant>(ghoul));
    }

    [TestMethod]
    [DataRow("alarm", 3f, true)]
    [DataRow("alarm", 9f, false)]
    [DataRow("harm", 3f, false)]
    public void ACallForHelpWakesWhoeverAnAlarmWakesAndTellsThemOfTheAttacker(string wakesOn, float away, bool rises)
    {
        Assert.IsEmpty(Load($"""
            "fact": "owner.sleep", "wakesOn": "{wakesOn}", {Rises}
            """));
        EntityId caller = Create("caller", 0);
        EntityId ghoul = Create("ghoul", away);
        EntityId attacker = CreateEnemy(-20);
        _world.Request(_life.Strike, new Strike(caller, attacker, new BlowNumbers([new HarmRange(default, 40, 40)])));
        Run(1);
        _awareness.TryGetKnown(_world.View, ghoul, attacker, out KnownOther known);
        Assert.AreEqual(rises ? (NoticedBy.Friend, 20d) : default, (known.How, known.Threat));

        // It takes them 2.5 s, and what somebody is told is forgotten after 3 s, which begin when they are up.
        Run(47);
        Assert.AreEqual(rises ? "awake" : "asleep", Sleep(ghoul));
        Assert.AreEqual(rises, _awareness.TryGetKnown(_world.View, ghoul, attacker, out _));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void WhoeverIsStruckWithTheirEyesShutKnowsTheAttackerOnceTheyAreUp(bool isGone)
    {
        Assert.IsEmpty(Load($"""
            "fact": "owner.sleep", "wakesOn": "harm", {Rises}
            """));
        EntityId guard = Create("ghoul", 0);
        _world.End(RulesOf<Sight>(guard).Single());
        EntityId attacker = CreateEnemy(20);
        Run(1);
        _world.Request(_life.Strike, new Strike(guard, attacker, new BlowNumbers([new HarmRange(default, 5, 5)])));
        Run(1);
        if (isGone)
        {
            _world.Remove(attacker);
        }
        StepsUntil(guard, "awake");
        Run(1);

        _awareness.TryGetKnown(_world.View, guard, attacker, out KnownOther known);
        Assert.AreEqual(isGone ? default : NoticedBy.Harm, known.How);
        Assert.AreEqual(isGone ? 0 : 5, known.Threat, 0.1);
    }

    [TestMethod]
    public void TheyWaitAfterTheyHaveSeenSomebodyAndHarmCutsThatShort()
    {
        Assert.IsEmpty(Load($"""
            "fact": "owner.sleep", "wakesOn": ["sight", "harm"], {Rises}
            """));
        EntityId ghoul = Create("ghoul", 0);
        CreateEnemy(3);
        int waited = StepsUntil(ghoul, "rising");
        Assert.IsTrue(Has<Animate>(ghoul));
        Assert.AreEqual((6, 14), (StepsUntil(ghoul, "shown"), StepsUntil(ghoul, "awake")));

        EntityId other = Create("ghoul", 1);
        Run(waited - 2);
        Assert.AreEqual("asleep", Sleep(other));
        _world.Request(_life.Harm, new Harm(other, 5));
        Run(1);
        Assert.AreEqual("rising", Sleep(other));
    }

    [TestMethod]
    public void WhoWasUpBeforeIsUpAtOnce()
    {
        Assert.IsEmpty(Load($"""
            "fact": "owner.sleep", "wakesOn": "harm", {Rises}
            """));
        EntityId person = Create("person", 0);
        _world.SetFact(new SetFact(_sleep, _sleep.ValueOf("rising"), person));
        Run(1);
        EntityId ghoul = Create("ghoul", 9);
        _world.Attach(person, (Dormant)_world.View.GetParameters(RulesOf<Dormant>(ghoul).Single()));
        Run(1);
        Assert.AreEqual(("awake", false, false), (Sleep(person), Has<Dormant>(person), Has<Animate>(person)));

        _world.SetFact(new SetFact(_sleep, _sleep.ValueOf("shown"), ghoul));
        Run(2);
        Assert.AreEqual(("awake", false, false), (Sleep(ghoul), Has<Dormant>(ghoul), Has<Animate>(ghoul)));
    }

    [TestMethod]
    public void AfterASceneTheyRiseForWhomTheySawInIt()
    {
        Assert.IsEmpty(Load($"""
            "fact": "owner.sleep", "wakesOn": "sight", {Rises}
            """));
        EntityId ghoul = Create("ghoul", 0);
        EntityId scene = _world.Attach(ghoul, new Scene());
        CreateEnemy(3);
        Run(30);
        Assert.AreEqual("asleep", Sleep(ghoul));

        _world.End(scene);
        Run(35);
        Assert.AreEqual("awake", Sleep(ghoul));
    }

    [TestMethod]
    [DataRow(""" "fact": "night", "sets": { "light": 1 } """, "a choice of the owner")]
    [DataRow(""" "fact": "owner.sleep", "sets": {} """, "'sets' needs a value")]
    [DataRow(""" "fact": "owner.sleep", "sets": { "asleep": 1 } """, "'asleep' of 'sets'")]
    [DataRow(""" "fact": "owner.sleep", "sets": { "up": 1 } """, "'up' of 'sets'")]
    [DataRow(""" "fact": "owner.sleep", "sets": { "awake": 1, "rising": 2 } """, "'awake' of 'sets' comes at 1 s")]
    [DataRow(""" "fact": "owner.sleep", "sets": { "awake": 1 }, "waitSeconds": -1 """, "'waitSeconds'")]
    [DataRow(""" "fact": "owner.sleep", "sets": { "awake": 1 }, "rises": { "clip": "dig_out", "seconds": 0 } """, "'rises'")]
    public void WhatCannotRiseIsAProblem(string sleeps, string message) => Assert.Contains(message, Assert.ContainsSingle(Load(sleeps)));

    private EntityId Create(string id, float x)
    {
        EntityId made = _world.Create(_entities.Make(new DefinitionId(id), new NavigationPlace(new Vector3(x, 0, 0))));
        _world.Land();
        return made;
    }

    private EntityId CreateEnemy(float x)
    {
        EntityId enemy = Create("person", x);
        _enemies.Add(enemy);
        return enemy;
    }

    private string Sleep(EntityId who) => _sleep.Values![(int)_world.View.GetFact(_sleep, who)];

    private IEnumerable<EntityId> RulesOf<T>(EntityId who)
        where T : RuleParameters
    {
        List<EntityId> rules = [];
        _world.View.FindRules(who, rules);
        return rules.Where(rule => _world.View.GetParameters(rule) is T);
    }

    private bool Has<T>(EntityId who)
        where T : RuleParameters => RulesOf<T>(who).Any();

    private int StepsUntil(EntityId who, string sleep)
    {
        for (int steps = 1; steps < 100; steps++)
        {
            Run(1);
            if (Sleep(who) == sleep)
            {
                return steps;
            }
        }
        throw new InvalidOperationException($"They are never '{sleep}'.");
    }

    private void Run(int steps)
    {
        for (; steps > 0; steps--)
        {
            _world.Step();
            _world.Events.Deliver();
            StateSnapshot snapshot = _world.CreateSnapshot();
            _world.CopyTo(snapshot);
            using MemoryStream json = new();
            using (Utf8JsonWriter writer = new(json))
            {
                snapshot.Write(writer);
            }
            _world = World.Load(_schema, json.ToArray());
            _world.ThrowsOnRuleError = true;
        }
    }
}
