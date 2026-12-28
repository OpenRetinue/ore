// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Navigation;
using Ore.Navigation.DotRecast;
using Ore.Simulation;
using Ore.Simulation.Definitions;
using Ore.Simulation.Movement;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;

namespace Ore.Narrative.Tests.ProgrammingPages;

/// <summary>The program of docs/programming/getting-started.md.</summary>
[TestClass]
public sealed class GettingStartedPageTests
{
    [TestMethod]
    public void TheHeroWalksToTheOtherEnd()
    {
        GameSetup setup = new(new FolderContentFiles(Path.Combine(AppContext.BaseDirectory, "data")));
        EntityDefinitions entities = setup.AddEntities();
        setup.Rules.AddMovement(new MovementOptions
        {
            AgentTypes = [new NavigationAgentType { Radius = 0.4f, Height = 1.8f, StandingLayers = 1, PathLayers = 1 }],
            Walks = new WalkSettings
            {
                ArrivalMeters = 0.05f,
                NearGoalMeters = 0.8f,
                NearGoalSeconds = 1,
                LeastProgressMeters = 0.05f,
                WaitSeconds = 1,
                ForceSeconds = 1,
                StallSeconds = 4,
                BlockedSeconds = 10,
            },
        });

        if (!setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems))
        {
            throw new InvalidOperationException(string.Join('\n', problems));
        }

        NavigationGeometry floor = new()
        {
            Vertices = [new(-10, 0, -10), new(-10, 0, 10), new(10, 0, 10), new(10, 0, -10)],
            Triangles = [0, 1, 2, 0, 2, 3],
            TriangleLayers = [1, 1],
        };
        NavigationMesh mesh = NavigationMesh.Build(floor, new NavigationMeshSettings());

        World world = new(schema, ticksPerSecond: 60, seed: 1, navigator: new DotRecastNavigator(mesh));
        EntityId hero = world.Create(entities.Make(new DefinitionId("hero"), new NavigationPlace(new Vector3(-5, 0, 0))));
        world.Attach(hero, new Walk(new NavigationPlace(new Vector3(5, 0, 0)), speed: 4));

        bool isThere = false;
        world.Events.Listen<WalkEnded>(told => isThere = told.Event.Result == WalkResult.Arrived);
        while (!isThere && world.Tick < 600)
        {
            world.Step();
            world.Events.Deliver();
        }
        Console.WriteLine($"{world.View.GetPlace(hero).Position} after {world.Tick / 60.0:0.0} s");

        Assert.IsTrue(isThere);
        Assert.IsInRange(2.4, 2.7, world.Tick / 60.0);
        Assert.AreEqual(5, world.View.GetPlace(hero).Position.X, 0.1f);
    }
}
