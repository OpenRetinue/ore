// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Navigation.DotRecast;
using Ore.Physics.Shapes;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Definitions;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Projectiles;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Things;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Tests.Things;

/// <summary>Volumes of 4 m by 4 m around the middle that do something to whoever is inside.</summary>
[TestClass]
public sealed class AffectsTests
{
    private const int TicksPerSecond = 20;
    private const string Box = """ "volume": { "shape": { "kind": "box", "size": [4, 3, 4], "facing": 0 } } """;
    private const string Harm = """{ "command": "harm", "who": "target", "amount": 3 }""";

    private static readonly Vector3 Inside = new(1, 0, 0);
    private static readonly Vector3 Outside = new(8, 0, 0);

    private static readonly NavigationMesh Floor = NavigationMesh.Build(
        new NavigationGeometry
        {
            Vertices = [new(-20, 0, -20), new(-20, 0, 20), new(20, 0, 20), new(20, 0, -20)],
            Triangles = [0, 1, 2, 0, 2, 3],
            TriangleLayers = [1, 1],
        },
        new NavigationMeshSettings());

    private sealed record Ear : RuleParameters;

    private sealed class EarRule(AffectsTests test) : Rule<Ear>, IReactTo<Harmed>, IReactTo<Died>
    {
        private readonly AffectsTests _test = test;

        public void React(RuleContext rule, in Harmed happened) => _test._harmed.Add((rule.Owner, rule.Tick));

        public void React(RuleContext rule, in Died happened) => _test._killers.Add(happened.Source);
    }

    private sealed class Full : Value<FullLife>
    {
        protected internal override void Describe(in FullLife question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected internal override double GetBase(in FullLife question, WorldView world) => 10;
    }

    private readonly List<(EntityId Who, long Tick)> _harmed = [];
    private readonly List<EntityId> _killers = [];
    private readonly HashSet<EntityId> _party = [];
    private EntityId _uncounted;
    private EntityId _unread;
    private Ore.Simulation.Abilities.Abilities _abilities = null!;
    private EntityDefinitions _entities = null!;
    private Life _life = null!;
    private RuleSchema _schema = null!;
    private World _world = null!;

    [TestMethod]
    public void TurnsAreCountedFromTheBeginningWhoeverComesAndGoes()
    {
        Start($$"""{ "every": 1, "do": [{{Harm}}] }""");
        EntityId stays = Create(Inside);
        EntityId goes = Create(new(-1, 0, 0));
        EntityId comes = Create(Outside);
        Run(0.5f);
        Put(goes, new(-8, 0, 0));
        Run(0.2f);
        Put(goes, new(-1, 0, 0));
        Run(0.1f);
        Reload();
        Run(0.5f);
        Assert.AreEqual((7, 7, 10), (LifeOf(stays), LifeOf(goes), LifeOf(comes)));

        // Nobody is inside at the second turn, and whoever comes then waits for the third.
        Put(stays, new(8, 0, 3));
        Put(goes, new(-8, 0, 0));
        Run(1);
        Put(comes, Inside);
        Run(0.5f);
        Assert.HasCount(2, _harmed);
        Run(0.5f);

        Assert.AreEqual((7, 7, 7), (LifeOf(stays), LifeOf(goes), LifeOf(comes)));
        Assert.AreEqual(2 * TicksPerSecond, _harmed[2].Tick - _harmed[0].Tick);
    }

    [TestMethod]
    [DataRow("not target.in_party")]
    [DataRow("target.party_size == 0")]
    public void ASphereOfALevelSparesThePartyAtTheTurnsOfItsCycle(string when)
    {
        Start(level: $$"""
            [{ "id": "trap", "at": [0, 1, 0], "volume": { "shape": { "kind": "sphere", "size": [4, 4, 4], "facing": 0 } }, "rules": {
                "mechanism": { "rule": "things:mechanism", "positions": ["down", "up"] },
                "cycle": { "rule": "things:cycle", "every": 1 },
                "affects": { "rule": "things:affects", "in": ["up"], "do": [{ "command": "harm", "who": "target", "amount": 3, "when": "{{when}}" }] } } }]
            """);
        EntityId hero = Create(Inside);
        EntityId foe = Create(new(-1, 0, 0));
        _party.Add(hero);

        Run(1.5f);
        Assert.AreEqual(10, LifeOf(foe));
        Run(3);
        Assert.AreEqual((10, 4), (LifeOf(hero), LifeOf(foe)));
    }

    [TestMethod]
    [DataRow("", 10)]
    [DataRow(", \"byBody\": true", 7)]
    public void AFireByBodyReachesAGiantBesideItAndNoChildThere(string byBody, double lifeOfGiant)
    {
        Start(level: $$"""
            [{ "id": "fire", "at": [0, 0, 0], "volume": { "shape": { "kind": "cylinder", "size": [4, 0.5, 4], "facing": 0 }{{byBody}} },
               "rules": { "affects": { "rule": "things:affects", "every": 1, "do": [{{Harm}}] } } }]
            """);
        EntityId giant = Create(new(3, 0, 0), new(1.5f, 3));
        EntityId child = Create(new(-3, 0, 0), new(0.3f, 1));
        Run(1.5f);
        Assert.AreEqual((lifeOfGiant, 10), (LifeOf(giant), LifeOf(child)));
    }

    [TestMethod]
    public void HarmCountsForWhoeverMadeTheVolumeWhileTheyAreThere()
    {
        Start($$"""{ "every": 1, "do": [{{Harm.Replace("3", "10", StringComparison.Ordinal)}}] }""", isPlaced: false);
        EntityId maker = Create(new(-1, 0, 0));
        NewEntity fire = _entities.Make(new DefinitionId("fire"), new NavigationPlace(Vector3.Zero));
        _world.Create(fire with { States = [.. fire.States, _abilities.MadeBy.WithValue(new(new("burn"), new WeakId(maker), IsReaction: false))] });
        Create(Inside);
        Run(1.5f);
        Assert.AreEqual(10, LifeOf(maker));
        _world.Remove(maker);
        Create(new(0, 0, 1));
        Run(1);

        Assert.AreSequenceEqual([maker, default], _killers);
    }

    [TestMethod]
    public void TheMakerSaysWhoIsReachedAndEachActionSeesTheOneBefore()
    {
        Start($$"""{ "every": 1, "counts": "enemy", "do": [{{Harm}}, { "command": "heal", "who": "target", "amount": 1, "when": "target.is_hurt" }] }""", isPlaced: false);
        EntityId maker = Create(Outside);
        EntityId friend = Create(new(-1, 0, 0));
        EntityId foe = Create(Inside);
        _party.UnionWith([maker, friend]);
        NewEntity fire = _entities.Make(new DefinitionId("fire"), new NavigationPlace(Vector3.Zero));
        _world.Create(fire with { States = [.. fire.States, _abilities.MadeBy.WithValue(new(new("burn"), new WeakId(maker), IsReaction: false))] });
        Run(1.5f);
        Assert.AreEqual((10, 8), (LifeOf(friend), LifeOf(foe)));

        _world.Remove(maker);
        Run(1);
        Assert.AreEqual((10, 8), (LifeOf(friend), LifeOf(foe)));
    }

    [TestMethod]
    public void HarmThatIsRefusedForOneReachesTheOthers()
    {
        Start($$"""{ "every": 1, "do": [{{Harm}}] }""");
        EntityId spared = Create(new(-1, 0, 0));
        EntityId foe = Create(Inside);
        _world.Attach(spared, new Invulnerable());
        List<EntityId> refused = [];
        _world.Events.Listen<HarmRefused>(told => refused.Add(told.Event.Context.Target));

        Run(2.5f);
        _world.Events.Deliver();

        Assert.AreEqual((10, 4), (LifeOf(spared), LifeOf(foe)));
        Assert.AreSequenceEqual([spared, spared], refused);
    }

    [TestMethod]
    public void WhoeverCannotBeAskedAboutSparesNobodyElse()
    {
        Start($$"""{ "every": 1, "counts": "enemy", "do": [{ "command": "harm", "who": "target", "amount": 3, "when": "not target.is_hurt" }] }""", isPlaced: false);
        EntityId maker = Create(Outside);
        _party.Add(maker);
        (_uncounted, _unread) = (Create(new(-1, 0, 0)), Create(new(0, 0, 1)));
        EntityId foe = Create(Inside);
        NewEntity fire = _entities.Make(new DefinitionId("fire"), new NavigationPlace(Vector3.Zero));
        _world.Create(fire with { States = [.. fire.States, _abilities.MadeBy.WithValue(new(new("burn"), new WeakId(maker), IsReaction: false))] });
        _world.ThrowsOnRuleError = false;
        Run(1.5f);
        Assert.AreEqual((10, 10, 7), (LifeOf(_uncounted), LifeOf(_unread), LifeOf(foe)));
    }

    [TestMethod]
    [DataRow("""{ "every": 1, "do": [] }""", "'do' has one action or more")]
    [DataRow("""{ "every": 0, "do": [HARM] }""", "'every' is above 0")]
    [DataRow("""{ "every": 1, "counts": "foe", "do": [HARM] }""", "no kind of target 'foe'")]
    [DataRow("""{ "every": 1, "do": [{ "command": "harm", "who": "user", "amount": 3 }] }""", "'user' is nobody here")]
    [DataRow("""{ "do": [HARM] }""", "has no 'things:cycle'")]
    [DataRow("""{ "every": 1, "in": ["up"], "do": [HARM] }""", "'up', which is no position")]
    public void WhatCouldNeverWorkIsAProblem(string rule, string message)
    {
        string level = $$"""[{ "id": "fire", "at": [0, 1, 0], {{Box}}, "rules": { "affects": {{Named(rule.Replace("HARM", Harm, StringComparison.Ordinal))}} } }]""";
        Assert.Contains(message, Assert.ContainsSingle(Build("[]", level, out _)).Message);
    }

    [TestMethod]
    [DataRow(""" "what": "dome" """, "entities/all.json")]
    [DataRow(""" "what": "dome", "rules": { "turns": { "angle": 90 } } """, "entities/all.json", "levels/field.json")]
    [DataRow(Box + """, "rules": { "turns": { "rule": "abilities:deflects", "angle": 90, "to": ["nowhere"] } } """, "entities/all.json", "levels/field.json")]
    public void AFaultOfADomeIsToldOnceWhereItIsWritten(string thing, params string[] files)
    {
        string entities = $$"""[{ "id": "dome", {{Box}}, "rules": { "turns": { "rule": "abilities:deflects", "to": ["facing"] } } }]""";
        IReadOnlyList<ContentProblem> problems = Build(entities, $$"""[{ "id": "first", "at": [0, 0, 0], {{thing}} }]""", out _);
        Assert.AreSequenceEqual(files, problems.Select(static problem => problem.Path).Order(), string.Join('\n', problems));
    }

    private static string Named(string rule) => """{ "rule": "things:affects", """ + rule[1..];

    private void Start(string? rule = null, string level = "[]", bool isPlaced = true)
    {
        string entities = rule is null ? "[]" : $$"""[{ "id": "fire", {{Box}}, "rules": { "affects": {{Named(rule)}} } }]""";
        IReadOnlyList<ContentProblem> problems = Build(entities, level, out Levels levels);
        Assert.IsEmpty(problems, string.Join('\n', problems));
        _world = new World(_schema, TicksPerSecond, seed: 1, navigator: new DotRecastNavigator(Floor)) { ThrowsOnRuleError = true };
        if (rule is null)
        {
            levels.Create(_world, "field");
        }
        else if (isPlaced)
        {
            _world.Create(_entities.Make(new DefinitionId("fire"), new NavigationPlace(Vector3.Zero)));
        }
    }

    private IReadOnlyList<ContentProblem> Build(string entities, string level, out Levels levels)
    {
        GameSetup setup = new(new MemoryContentFiles { ["levels/field.json"] = level, ["entities/all.json"] = entities, ["abilities/none.json"] = "[]" });
        RuleSchemaBuilder rules = setup.Rules;
        _life = rules.AddLife(new Full());
        setup.AddLifeEffects(_life);
        rules.AddVolumes(new VolumeOptions());
        rules.AddProjectiles(new ProjectileOptions());
        rules.AddMovement(new MovementOptions
        {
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
        ActorOrders orders = rules.AddOrders(new OrderOptions { Line = new StackId("orders") { IsLine = true } });
        setup.AddMechanisms();
        setup.AddClocks();
        setup.Facts.AddActorFlag("in_party", (_, who) => _party.Contains(who));
        setup.Facts.AddActorNumber("party_size", (_, who) => _party.Contains(who) ? _party.Count : 0);
        setup.Facts.AddActorFlag("is_hurt", (world, who) => who == _unread ? throw new NotSupportedException() : world.Get(who, _life) < 10);
        _entities = setup.AddEntities();
        levels = setup.AddLevels(_entities);
        _abilities = setup.AddAbilities(new AbilityOptions
        {
            Life = _life,
            Orders = orders,
            Entities = _entities,
            Actions = new StackId("actions") { IsLine = true },
            GetSpeed = static (_, _) => 3,
            TargetKinds = new Dictionary<string, Func<WorldView, EntityId, EntityId, bool>>
            {
                ["enemy"] = (_, user, target) => target == _uncounted ? throw new NotSupportedException() : _party.Contains(user) != _party.Contains(target),
            },
        });
        rules.AddRule("ear", 1, new EarRule(this));
        setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems);
        _schema = schema!;
        return problems;
    }

    private EntityId Create(Vector3 at, CylinderShape? body = null)
    {
        EntityId who = _world.Create(new NewEntity { States = [_life.WithValue(10)], Body = body ?? new CylinderShape(0.4f, 1.8f), Place = new NavigationPlace(at) });
        _world.Attach(who, new Ear());
        return who;
    }

    private void Put(EntityId who, Vector3 at) => _world.PutBodies([new BodyPlacement(who, new NavigationPlace(at))]);

    private double LifeOf(EntityId who) => _world.View.Get(who, _life);

    private void Run(float seconds)
    {
        for (int step = 0; step < MathF.Round(seconds * TicksPerSecond); step++)
        {
            _world.Step();
        }
    }

    private void Reload()
    {
        StateSnapshot snapshot = _world.CreateSnapshot();
        _world.CopyTo(snapshot);
        using MemoryStream json = new();
        using (Utf8JsonWriter writer = new(json))
        {
            snapshot.Write(writer);
        }
        _world = World.Load(_schema, json.ToArray(), navigator: new DotRecastNavigator(Floor));
        _world.ThrowsOnRuleError = true;
    }
}
