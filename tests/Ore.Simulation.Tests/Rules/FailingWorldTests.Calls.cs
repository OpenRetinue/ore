// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Navigation;
using Ore.Navigation.DotRecast;
using Ore.Simulation.Movement;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Rules;

// Here one call of a function fails and the next one answers, so that a fault comes also in the middle of what has been checked. A loaded world would draw
// other faults, so there is none beside it.
public sealed partial class FailingWorldTests
{
    private static readonly NavigationAgentType Person = new() { Radius = 0.3f, Height = 1.8f, StandingLayers = 1, PathLayers = 1 };

    // A horseshoe, so that the way from one arm to the other has to be searched.
    private static readonly NavigationMesh Floor = NavigationMesh.Build(
        new NavigationGeometry
        {
            Vertices =
            [
                new(-10, 0, -10), new(-10, 0, 1), new(10, 0, 1), new(10, 0, -10), new(-10, 0, 5), new(0, 0, 5), new(0, 0, 1), new(-10, 0, 10), new(10, 0, 10), new(10, 0, 5),
            ],
            Triangles = [0, 1, 2, 0, 2, 3, 1, 4, 5, 1, 5, 6, 4, 7, 8, 4, 8, 9],
            TriangleLayers = [1, 1, 1, 1, 1, 1],
        },
        new NavigationMeshSettings());

    private Random? _calls;

    [TestMethod]
    [TestCategory("Slow")]
    public void WhicheverCallFailsTheStepEnds()
    {
        for (int run = 0; run < Runs; run++)
        {
            Random random = new(run);
            Draws draws = new([.. Enumerable.Range(0, 8000).Select(_ => (uint)random.NextInt64(uint.MaxValue))]);
            _calls = new Random(run);
            World world = new(_schema, ticksPerSecond: 10, seed: 1, navigator: new DotRecastNavigator(Floor), avoidance: new DotRecastAvoidance(0.1f));
            List<EntityId> actors = [];
            for (int step = 0; step < Steps; step++)
            {
                Action<World, List<EntityId>>[] asked = [.. DrawStep(draws, world, actors), DrawMove(draws, actors.Count)];
                try
                {
                    TakeStep(world, asked, actors);
                }
                catch (Exception error)
                {
                    Assert.Fail($"World {run}, step {step}: {error}");
                }
            }
        }
        string[] all = ["agent type", "avoidance layers", "avoidance mask", "blocking", "full life", "full mana", "layout", "path priority", "precedence", "turn rate", "weight"];
        Assert.IsEmpty(all.Except(_failed.Keys), "These never failed: " + string.Join(", ", all.Except(_failed.Keys)));
    }

    private static Action<World, List<EntityId>> DrawMove(Draws draws, int actors)
    {
        (int choice, int some) = (draws.Next(8), actors == 0 ? 0 : draws.Next(actors));
        NavigationPlace there = new(new Vector3(draws.Next(8), 0, draws.Next(3) == 0 ? 7 : 0));
        return (one, all) =>
        {
            if (all.Count == 0)
            {
                return;
            }
            switch (choice)
            {
                case 0:
                    one.PutBodies([new(all[some], there)], 2);
                    break;
                case 1:
                    one.Attach(all[some], new Jump(there, seconds: 0.5f, height: 1));
                    break;
                case 2:
                    one.Attach(all[some], new Face(all[0]));
                    break;
                default:
                    one.Attach(all[some], new Walk(there, 2));
                    break;
            }
        };
    }

    private T Call<T>(string what, T answer) => _mayFail && _calls?.NextDouble() < 0.03 ? Fail<T>(what) : answer;
}
