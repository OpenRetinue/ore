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

/// <summary>The hidden world of docs/programming/godot-performance.md, which plays behind the loading screen.</summary>
[TestClass]
public sealed class WarmUpTests
{
    private readonly RuleSchema _schema;
    private readonly EntityDefinitions _entities;
    private readonly NavigationMesh _mesh = NavigationMesh.Build(
        new NavigationGeometry
        {
            Vertices = [new(-10, 0, -10), new(-10, 0, 10), new(10, 0, 10), new(10, 0, -10)],
            Triangles = [0, 1, 2, 0, 2, 3],
            TriangleLayers = [1, 1],
        },
        new NavigationMeshSettings());

    public WarmUpTests()
    {
        GameSetup setup = new(new FolderContentFiles(Path.Combine(AppContext.BaseDirectory, "data")));
        _entities = setup.AddEntities();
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
        Assert.IsTrue(setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems), string.Join('\n', problems));
        _schema = schema;
    }

    [TestMethod]
    public void AHiddenWorldChangesNothingInTheNextOne()
    {
        List<Vector3> before = Play();

        WarmUp();

        CollectionAssert.AreEqual(before, Play());
        Assert.IsGreaterThan(4, before[^1].X, "The hero has walked.");
    }

    private void WarmUp()
    {
        (RuleSchema schema, EntityDefinitions entities, NavigationMesh mesh) = (_schema, _entities, _mesh);

        World hidden = new(schema, ticksPerSecond: 60, seed: 1, navigator: new DotRecastNavigator(mesh));
        EntityId walker = hidden.Create(entities.Make(new DefinitionId("hero"), new NavigationPlace(new Vector3(-5, 0, 0))));
        hidden.Attach(walker, new Walk(new NavigationPlace(new Vector3(5, 0, 0)), speed: 4));
        for (int step = 0; step < 300; step++)
        {
            hidden.Step();
            hidden.Events.Deliver();
        }

        Assert.IsGreaterThan(4, hidden.View.GetPlace(walker).Position.X, "The walker has walked.");
    }

    private List<Vector3> Play()
    {
        World world = new(_schema, ticksPerSecond: 60, seed: 1, navigator: new DotRecastNavigator(_mesh));
        EntityId hero = world.Create(_entities.Make(new DefinitionId("hero"), new NavigationPlace(new Vector3(-5, 0, 0))));
        world.Attach(hero, new Walk(new NavigationPlace(new Vector3(5, 0, 0)), speed: 4));
        List<Vector3> places = [];
        for (int step = 0; step < 150; step++)
        {
            world.Step();
            places.Add(world.View.GetPlace(hero).Position);
        }
        return places;
    }
}
