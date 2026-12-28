// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Physics.Shapes;
using Ore.Simulation;
using Ore.Simulation.Actors;
using Ore.Simulation.Definitions;
using Ore.Simulation.Movement;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.Spawning;
using Ore.Simulation.State;

namespace Ore.AI.Tests;

[TestClass]
public sealed class KnowsStarterTests
{
    private sealed class Full : Value<FullLife>
    {
        protected override void Describe(in FullLife question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected override double GetBase(in FullLife question, WorldView world) => 100;
    }

    [TestMethod]
    public void WhoeverComesKnowsWhoStartedTheSpawner()
    {
        GameSetup setup = new(new MemoryContentFiles
        {
            ["entities/all.json"] = """
                [{ "id": "goblin", "body": { "radius": 0.4, "height": 1.8 } },
                 { "id": "hole", "body": { "radius": 0.4, "height": 1.8 }, "rules": { "spawner": {
                   "rule": "entities:spawner", "what": "goblin", "alive": 1, "startsOff": true, "gives": [{ "rule": "ai:knows-starter" }] } } }]
                """,
        });
        setup.Rules.AddMovement(new MovementOptions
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
            AgentTypes = [],
        });
        Life life = setup.Rules.AddLife(new Full());
        Awareness awareness = setup.Rules.AddAwareness(new AwarenessOptions { Life = life, CanNotice = static (_, _, _) => false });
        EntityDefinitions entities = setup.AddEntities(new EntityOptions { GetStates = _ => [life.WithFull()] });
        Spawners spawners = setup.AddSpawners(new SpawnerOptions { Entities = entities });
        setup.Rules.AddKnowsStarter(spawners, awareness);
        Assert.IsTrue(setup.TryBuild(out RuleSchema? schema, out _));
        World world = new(schema, ticksPerSecond: 10, seed: 1) { ThrowsOnRuleError = true };
        EntityId hole = world.Create(entities.Make(new DefinitionId("hole"), new NavigationPlace(default)));
        EntityId intruder = world.Create(new NewEntity
        {
            Body = new CylinderShape(0.4f, 1.8f),
            Place = new NavigationPlace(new(9, 0, 0)),
            States = [life.WithFull()],
        });
        world.Step();

        world.Request(spawners.Start, new StartSpawner(hole, intruder));
        world.Step();
        world.Step();

        List<EntityId> found = [];
        Spawners.FindAlive(world.View, hole, found);
        Assert.IsTrue(awareness.TryGetKnown(world.View, Assert.ContainsSingle(found), intruder, out KnownOther known));
        Assert.AreEqual(9, known.Place.Position.X);
    }
}
