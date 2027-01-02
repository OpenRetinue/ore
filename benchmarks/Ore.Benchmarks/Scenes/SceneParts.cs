// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.AI.Moods;
using Ore.Content;
using Ore.Navigation;
using Ore.Navigation.DotRecast;
using Ore.Physics.Bepu;
using Ore.Simulation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.Saves;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Statuses;

namespace Ore.Benchmarks.Scenes;

/// <summary>What the scenes have in common: an open floor, walking that is not strict, and a world on them.</summary>
internal static class SceneParts
{
    public const int TicksPerSecond = 20;
    public const float FloorHalfSizeMeters = 50;

    public static NavigationGeometry FloorGeometry { get; } = new()
    {
        Vertices = [new(-FloorHalfSizeMeters, 0, -FloorHalfSizeMeters), new(-FloorHalfSizeMeters, 0, FloorHalfSizeMeters), new(FloorHalfSizeMeters, 0, FloorHalfSizeMeters), new(FloorHalfSizeMeters, 0, -FloorHalfSizeMeters)],
        Triangles = [0, 1, 2, 0, 2, 3],
        TriangleLayers = [1, 1],
    };

    private static readonly NavigationMesh Floor = NavigationMesh.Build(FloorGeometry, new NavigationMeshSettings());

    /// <summary>Anger at whoever is a threat of 5, and a taunt.</summary>
    public const string Moods = """[{ "id": "anger", "raisedBy": [{ "on": "threat", "to": "threat" }], "stages": [{ "at": 5, "status": "angry" }] }]""";

    public const string Statuses = """
        [{ "id": "angry", "kind": "fixed", "seconds": 3, "again": "keepsStronger", "strength": 1, "gives": { "target": { "rule": "ai:forced-target" } } },
         { "id": "taunted", "kind": "fixed", "seconds": 2, "again": "keepsStronger", "strength": 2, "gives": { "target": { "rule": "ai:forced-target" } } }]
        """;

    public static MovementOptions Movement { get; } = new()
    {
        Walks = new WalkSettings { LeastProgressMeters = 0.05f, WaitSeconds = 1, ForceSeconds = 1, StallSeconds = 4, BlockedSeconds = 10, ArrivalMeters = 0.05f, NearGoalMeters = 0.5f, NearGoalSeconds = 1 },
        AgentTypes = [new() { Radius = 0.4f, Height = 1.8f, StandingLayers = 1, PathLayers = 1 }],
    };

    public static OrderOptions Orders { get; } = new() { Line = new StackId("orders") { IsLine = true } };

    public static StackId Actions { get; } = new("actions") { IsLine = true };

    /// <summary>Two of whom one has the flag and the other has not.</summary>
    public static Func<WorldView, EntityId, EntityId, bool> Apart(FlagKind side) =>
        (world, one, other) => world.Exists(one) && world.Exists(other) && world.Has(one, side) != world.Has(other, side);

    public static Func<WorldView, EntityId, EntityId, bool> AtSomebody(Life life, Func<WorldView, EntityId, EntityId, bool> hostile) =>
        (world, one, other) => world.Has(other, life) && hostile(world, one, other);

    public static KnownAbilities Knows(Abilities abilities, params IEnumerable<string> names) =>
        new([.. names.Select(name => new DefinitionReference<AbilityDefinition>(abilities.Find(new(name))!))]);

    public static FeelsMood AngerOf(GameMoods moods) => new(new DefinitionReference<MoodDefinition>(moods.Find(new("anger"))!));

    public static ChangeMood Taunt(EntityId who, EntityId by, GameStatuses statuses) =>
        new(who, new("anger"), by) { To = 100, Status = new ActiveStatus(new DefinitionReference<StatusDefinition>(statuses.All.First(static status => status.Id == new DefinitionId("taunted")))) };

    public static RuleSchema Build(GameSetup setup, string scene) => setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems) ? schema
        : throw new InvalidOperationException($"The content of the {scene} has problems: " + string.Join(" ", problems));

    public static World Open(RuleSchema schema, int seed, out BepuSpatialIndexProvider indexes, NavigationMesh? floor = null)
    {
        indexes = new BepuSpatialIndexProvider();
        return Open(schema, seed, new WorldPhysics(SpatialIndexes: indexes), floor);
    }

    /// <summary>A world that goes on from a save.</summary>
    public static World Open(RuleSchema schema, WorldRecord saved, out BepuSpatialIndexProvider indexes)
    {
        indexes = new BepuSpatialIndexProvider();
        return saved.CreateWorld(schema, navigator: new DotRecastNavigator(Floor), physics: new WorldPhysics(SpatialIndexes: indexes));
    }

    public static World Open(RuleSchema schema, int seed, WorldPhysics physics, NavigationMesh? floor = null) =>
        new(schema, TicksPerSecond, (ulong)seed, navigator: new DotRecastNavigator(floor ?? Floor), physics: physics);
}
