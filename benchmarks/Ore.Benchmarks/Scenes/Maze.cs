// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Navigation.DotRecast;
using Ore.Physics.Bepu;
using Ore.Physics.Shapes;
using Ore.Simulation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Attributes;
using Ore.Simulation.Combat;
using Ore.Simulation.Definitions;
using Ore.Simulation.Facts;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Things;
using Ore.Simulation.Volumes;

namespace Ore.Benchmarks.Scenes;

/// <summary>What is rare in a game, and dear when it comes: a crowd walks from one room to another, and the door between them shuts when they are close to it, so that all turn back and take
/// the long way through a maze. A few set out later and go through the door once it is open again. In each room a giant with a large hitbox strikes all near them at once, and every fourth
/// of the people has a rule that goes by a fact of the world, which changes in every step.</summary>
public sealed class Maze : IScene
{
    private const int RoundSteps = 800;
    private const int SendSteps = 20;
    private const int ShutAtStep = 70;
    private const int OpenAtStep = 190;
    private const int LateSteps = 200;
    private const int PerLate = 10;
    private const int PerRunner = 4;
    private const int StompAtStep = 780;
    private const int BeatSteps = 20;
    private const int InARow = 10;
    private const float Spacing = 1.4f;
    private const float Cell = 3;
    private const float WallHeight = 3;

    // The door is in the middle of the short way, which has a bend on each side of it. The rooms are 5 by 5 cells.
    private static readonly string[] Floor =
    [
        "  ... ... ... ...     ",
        "  . . . . . . . .     ",
        "  . . . . . . . .     ",
        "  . . . . . . . .     ",
        "  . ... ... ... ...   ",
        "  .               .   ",
        ".....            .....",
        ".....            .....",
        ".....   .....    .....",
        ".....   .   .    .....",
        ".........   ..........",
    ];

    private const string Entities = """
        [{ "id": "walker", "body": { "radius": 0.4, "height": 1.8 } },
         { "id": "runner", "inherits": "walker", "rules": {
             "hurry": { "rule": "attributes:change", "of": "pace", "share": 0.2, "while": "beat < 10" } } },
         { "id": "giant", "body": { "radius": 1, "height": 4 }, "hitbox": { "size": [5, 5, 5] }, "rules": {
             "known": { "rule": "abilities:known", "abilities": ["stomp"] } } }]
        """;

    private const string Stomp = """
        [{ "id": "stomp", "targets": "self", "windUp": 0.3, "do": [{ "area": { "sphere": 4.5, "counts": "enemy", "do": [{ "strike": { "harm": [{ "kind": "steel", "least": 1, "most": 3 }] } }] } }] }]
        """;

    private static readonly Vector3 DoorAt = MiddleOf(10, 8) + new Vector3(0, WallHeight / 2, 0);
    private static readonly Vector3 DoorSize = new(0.4f, WallHeight, Cell);
    private static readonly Vector3[] GiantsAt = [MiddleOf(0, 8), MiddleOf(21, 8)];
    private static readonly Vector3[] Rooms = [MiddleOf(2, 8), MiddleOf(19, 8)];
    private static readonly NavigationMesh Mesh = NavigationMesh.Build(CreateGeometry(), new NavigationMeshSettings());

    private readonly BepuSpatialIndexProvider _indexes;
    private readonly Life _life;
    private readonly Mechanisms _mechanisms;
    private readonly Abilities _abilities;
    private readonly FactDefinition _beat;
    private readonly EntityId _door;
    private readonly EntityId[] _giants;
    private readonly List<EntityId> _people = [];
    private int _steps;

    private Maze(World world, BepuSpatialIndexProvider indexes, Life life, Mechanisms mechanisms, Abilities abilities, FactDefinition beat, EntityDefinitions entities, int people, int seed)
    {
        (World, _indexes, _life, _mechanisms, _abilities, _beat) = (world, indexes, life, mechanisms, abilities, beat);
        _door = world.Create(new NewEntity { Volume = new Volume(VolumeShape.Box(DoorSize), DoorAt), Rules = [new Mechanism(["open", "closed"], seconds: 0.3f), new Blocks(["closed"])] });
        _giants = [.. GiantsAt.Select(at => world.Create(entities.Make(new DefinitionId("giant"), new NavigationPlace(at))))];
        Random random = new(seed);
        for (int index = 0; index < people; index++)
        {
            Vector3 beside = new(random.NextSingle() * 0.2f, 0, random.NextSingle() * 0.2f);
            _people.Add(world.Create(entities.Make(new DefinitionId(index % PerRunner == 0 ? "runner" : "walker"), new NavigationPlace(PlaceIn(1, index) + beside))));
        }
        world.Land();
    }

    public World World { get; }

    public static Maze Create(int people, int seed = 1)
    {
        GameSetup setup = new(new MemoryContentFiles
        {
            ["abilities/all.json"] = Stomp,
            ["attributes/all.json"] = """[{ "id": "pace", "is": 1 }]""",
            ["entities/all.json"] = Entities,
            ["facts/all.json"] = """[{ "id": "beat", "type": "number" }]""",
        });
        RuleSchemaBuilder rules = setup.Rules;
        rules.AddVolumes(new VolumeOptions());
        Mechanisms mechanisms = setup.AddMechanisms();
        Life life = null!;
        EntityDefinitions entities = setup.AddEntities(new EntityOptions { GetStates = made => made.Body is null ? [] : [life.WithFull()] });
        GameAttributes attributes = setup.AddAttributes();
        rules.AddMovement(SceneParts.Movement with { Speed = attributes.AsValue<MoveSpeed>("pace", static asked => asked.Of, static (asked, pace) => asked.Base * pace) });
        life = rules.AddLife(new StandardLife());
        Abilities abilities = setup.AddAbilities(new AbilityOptions
        {
            Life = life,
            Orders = rules.AddOrders(new OrderOptions { Line = new StackId("orders") { IsLine = true } }),
            Entities = entities,
            Actions = new StackId("actions") { IsLine = true },
            GetSpeed = static (_, _) => 4,
            TargetKinds = new Dictionary<string, Func<WorldView, EntityId, EntityId, bool>> { ["enemy"] = (world, one, other) => one != other && world.Has(other, life) },
        });
        if (!setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems) || schema is null)
        {
            throw new InvalidOperationException("The content of the maze has problems: " + string.Join(" ", problems));
        }
        BepuSpatialIndexProvider indexes = new();
        World world = new(
            schema, SceneParts.TicksPerSecond, (ulong)seed, navigator: new DotRecastNavigator(Mesh), avoidance: new DotRecastAvoidance(1f / SceneParts.TicksPerSecond),
            physics: new(SpatialIndexes: indexes));
        return new Maze(world, indexes, life, mechanisms, abilities, setup.Facts["beat"], entities, people, seed);
    }

    public void Dispose() => _indexes.Dispose();

    public void Replenish()
    {
        World.Land();
        (int round, int step) = Math.DivRem(_steps, RoundSteps);
        World.SetFact(new SetFact(_beat, _steps % BeatSteps));
        for (int index = 0; index < _people.Count; index++)
        {
            if (step == (index % SendSteps) + (index % PerLate == 0 ? LateSteps : 0))
            {
                World.Request(_life.Heal, new Heal(_people[index], 100));
                // To get around each other would cost more than all that this scene is for.
                World.Attach(_people[index], new Walk(new NavigationPlace(PlaceIn(round % 2, index)), speed: 5) { IgnoresOthers = true });
            }
        }
        switch (step)
        {
            case ShutAtStep or OpenAtStep:
                World.Request(_mechanisms.Move, new MoveMechanism(_door, step == ShutAtStep ? "closed" : "open"));
                break;
            case StompAtStep:
                foreach (EntityId giant in _giants)
                {
                    _abilities.Use(World, giant, _abilities.Find(new("stomp"))!, new AbilityTarget(giant));
                }
                break;
        }
        _steps++;
    }

    private static Vector3 PlaceIn(int room, int index) =>
        Rooms[room] + (new Vector3((index % InARow) - ((InARow - 1) / 2f), 0, (index / InARow % InARow) - ((InARow - 1) / 2f)) * Spacing);

    private static Vector3 MiddleOf(int column, int row) => new((column + 0.5f) * Cell, 0, (row + 0.5f) * Cell);

    private static NavigationGeometry CreateGeometry()
    {
        List<Vector3> vertices = [];
        List<int> triangles = [];
        for (int row = 0; row < Floor.Length; row++)
        {
            for (int column = 0; column < Floor[row].Length; column++)
            {
                if (Floor[row][column] == '.')
                {
                    (float x, float z, int first) = (column * Cell, row * Cell, vertices.Count);
                    vertices.AddRange([new(x, 0, z), new(x, 0, z + Cell), new(x + Cell, 0, z + Cell), new(x + Cell, 0, z)]);
                    triangles.AddRange([first, first + 1, first + 2, first, first + 2, first + 3]);
                }
            }
        }
        return new NavigationGeometry
        {
            Vertices = vertices,
            Triangles = triangles,
            TriangleLayers = [.. Enumerable.Repeat(1u, triangles.Count / 3)],
            PreparedObstacles = new Dictionary<ulong, NavigationObstacle> { [1] = new(DoorAt, DoorSize, 0) },
        };
    }
}
