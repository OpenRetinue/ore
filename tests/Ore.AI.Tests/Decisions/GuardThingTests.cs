// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.AI.Decisions;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Simulation;
using Ore.Simulation.Actors;
using Ore.Simulation.Definitions;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Things;
using Ore.Simulation.Volumes;

namespace Ore.AI.Tests.Decisions;

[TestClass]
public sealed class GuardThingTests
{
    private sealed class Full : Value<FullLife>
    {
        protected override void Describe(in FullLife question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected override double GetBase(in FullLife question, WorldView world) => 100;
    }

    private EntityDefinitions _entities = null!;
    private Life _life = null!;
    private Levels _levels = null!;
    private World _world = null!;

    private string[] Load(string thing = "merchant")
    {
        GameSetup setup = new(new MemoryContentFiles
        {
            ["entities/all.json"] = """[{ "id": "person", "body": { "radius": 0.4, "height": 1.8 } }]""",
            ["levels/town.json"] = $$"""
                [{ "id": "guard", "what": "person", "at": [0, 0, 0], "rules": { "guards": { "rule": "ai:guard-thing", "thing": "{{thing}}", "share": 0.5 } } },
                 { "id": "stall", "volume": { "shape": { "kind": "box", "size": [1, 1, 1], "facing": 0 } }, "at": [9, 0, 0] }]
                """,
            ["levels/shop.json"] = """[{ "id": "merchant", "what": "person", "at": [5, 0, 0] }]""",
        });
        RuleSchemaBuilder rules = setup.Rules;
        rules.AddVolumes(new VolumeOptions());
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
        Awareness awareness = rules.AddAwareness(new AwarenessOptions { Life = _life, CanNotice = static (_, _, _) => false });
        setup.AddBrain(new BrainOptions
        {
            Life = _life,
            Awareness = awareness,
            Orders = rules.AddOrders(new OrderOptions { Line = new StackId("orders") { IsLine = true } }),
            IsHostile = static (_, _, _) => false,
            MakeAttack = static (_, _, _) => null,
        });
        _entities = setup.AddEntities(new EntityOptions { GetStates = _ => [_life.WithFull()] });
        _levels = setup.AddLevels(_entities);
        if (!setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems))
        {
            return [.. problems.Select(static problem => $"{problem.JsonPath} {problem.Message}")];
        }
        _world = new World(schema, ticksPerSecond: 10, seed: 1) { ThrowsOnRuleError = true };
        return [];
    }

    [TestMethod]
    public void AGuardWaitsForWhomTheLevelNamesAndGuardsThemAgainWhenTheyComeBack()
    {
        Assert.IsEmpty(Load());
        _levels.Create(_world, "town");
        Run(25);
        Assert.IsNull(Guarded());

        _levels.Create(_world, "shop");
        Run(12);
        EntityId merchant = Find("merchant");
        Assert.AreEqual(new Guard(merchant, 0.5), Guarded());

        _world.Remove(merchant);
        Run(3);
        Assert.IsNull(Guarded());
        _levels.Create(_world, "shop");
        Run(12);
        merchant = Find("merchant");
        Assert.AreEqual(new Guard(merchant, 0.5), Guarded());

        _world.Request(_life.Kill, new Kill(merchant));
        Run(25);
        Assert.IsNull(Guarded());
        _world.Request(_life.Revive, new Revive(merchant, 1));
        Run(12);
        Assert.AreEqual(new Guard(merchant, 0.5), Guarded());
    }

    [TestMethod]
    public void AGuardWhomSomethingElseGaveAnotherToGuardKeepsThatOne()
    {
        Assert.IsEmpty(Load());
        _levels.Create(_world, "town");
        _levels.Create(_world, "shop");
        EntityId other = _world.Create(_entities.Make(new DefinitionId("person"), new NavigationPlace(new Vector3(3, 0, 0))));
        Run(12);
        EntityId newer = _world.Attach(Find("guard"), new Guard(other));
        Run(25);
        Assert.AreEqual(new Guard(other), Guarded());

        _world.End(newer);
        Run(12);
        Assert.AreEqual(new Guard(Find("merchant"), 0.5), Guarded());
    }

    [TestMethod]
    [DataRow("stall", "'stall' has no body")]
    [DataRow("marchant", "'marchant'")]
    public void WhomNobodyCanGuardIsAProblem(string thing, string message) => Assert.Contains(message, Assert.ContainsSingle(Load(thing)));

    private EntityId Find(string name) => _world.View.TryFind(new DefinitionId(name), out EntityId found) ? found : throw new InvalidOperationException($"There is no '{name}'.");

    private Guard? Guarded()
    {
        List<EntityId> rules = [];
        _world.View.FindRules(Find("guard"), rules);
        return rules.Select(rule => _world.View.GetParameters(rule)).OfType<Guard>().SingleOrDefault();
    }

    private void Run(int steps)
    {
        for (; steps > 0; steps--)
        {
            _world.Step();
            _world.Events.Deliver();
        }
    }
}
