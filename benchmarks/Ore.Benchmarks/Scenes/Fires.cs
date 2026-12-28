// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Physics.Bepu;
using Ore.Physics.Shapes;
using Ore.Simulation;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Definitions;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Things;
using Ore.Simulation.Volumes;

namespace Ore.Benchmarks.Scenes;

/// <summary>People who stand in volumes that harm and heal them twice a second.</summary>
public sealed class Fires : IScene
{
    private const int InARow = 10;
    private const float Spacing = 5;

    private readonly BepuSpatialIndexProvider _indexes;
    private readonly List<EntityId> _people = [];

    private Fires(World world, BepuSpatialIndexProvider indexes) => (World, _indexes) = (world, indexes);

    public World World { get; }

    public IReadOnlyList<EntityId> People => _people;

    /// <param name="people">How many people there are, who stand four to a place.</param>
    /// <param name="seed">The seed of what happens.</param>
    /// <param name="volumes">In how many of the places there is a volume.</param>
    public static Fires Create(int people, int seed = 1, int volumes = 50)
    {
        GameSetup setup = new(new MemoryContentFiles
        {
            ["entities/all.json"] = """
                [{ "id": "fire", "volume": { "shape": { "kind": "box", "size": [3, 2, 3], "facing": 0 } }, "rules": { "affects": {
                   "rule": "things:affects", "every": 0.5,
                   "do": [{ "command": "harm", "who": "target", "amount": 3 }, { "command": "heal", "who": "target", "amount": 3 }] } } }]
                """,
        });
        RuleSchemaBuilder rules = setup.Rules;
        Life life = rules.AddLife(new StandardLife());
        setup.AddLifeEffects(life);
        rules.AddVolumes(new VolumeOptions());
        setup.AddMechanisms();
        EntityDefinitions entities = setup.AddEntities();
        if (!setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems) || schema is null)
        {
            throw new InvalidOperationException("The content of the fires has problems: " + string.Join(" ", problems));
        }
        World world = SceneParts.Open(schema, seed, out BepuSpatialIndexProvider indexes);
        Fires fires = new(world, indexes);
        for (int volume = 0; volume < volumes; volume++)
        {
            world.Create(entities.Make(new DefinitionId("fire"), new(PlaceOf(volume))));
        }
        for (int index = 0; index < people; index++)
        {
            Vector3 beside = new(index % 2 == 0 ? -0.6f : 0.6f, 0, index % 4 < 2 ? -0.6f : 0.6f);
            fires._people.Add(world.Create(new NewEntity
            {
                States = [life.WithFull()],
                Body = new CylinderShape(0.4f, 1.8f),
                Place = new(PlaceOf(index / 4) + beside),
            }));
        }
        return fires;
    }

    public void Dispose() => _indexes.Dispose();

    public void Replenish() => World.Land();

    private static Vector3 PlaceOf(int index) => new(index % InARow * Spacing, 0, index / InARow * Spacing);
}
