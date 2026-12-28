// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.AI;
using Ore.AI.Decisions;
using Ore.AI.Moods;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Navigation.DotRecast;
using Ore.Physics;
using Ore.Physics.Bepu;
using Ore.Physics.Shapes;
using Ore.Simulation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Definitions;
using Ore.Simulation.Groups;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Statuses;
using Ore.Simulation.Things;
using Ore.Simulation.Volumes;

namespace Ore.Benchmarks.Scenes;

/// <summary>A party of four among walls, against many who come at it with melee blows: two rooms, and between them a corridor with a door at one end that opens and closes. The party is put
/// from one place to the next, the first room, the corridor and right behind the door, and the others come after it. Whoever falls of them is made anew in the room that is farther away. For more
/// than <see cref="PeopleOfOne"/> people there are several such dungeons beside each other, each with a party of its own.</summary>
public sealed class Dungeon : IScene
{
    private const int PeopleOfOne = 40;
    private const int PartySize = 4;
    private const int StaySteps = 200;
    private const int DoorOpenSteps = 60;
    private const int DoorClosedSteps = 30;
    private const int SendEverySteps = 20;
    private const int HealEverySteps = 10;
    private const int TauntEverySteps = 40;

    private const float Wall = 0.4f;
    private const float WallHeight = 3;
    private const float Depth = 8;
    private const float FirstRoomEnd = 9;
    private const float CorridorEnd = 19.4f;
    private const float SecondRoom = CorridorEnd + Wall;
    private const float SecondRoomEnd = SecondRoom + 7;
    private const float CorridorHalfWidth = 1.25f;
    private const float DoorHalfWidth = 0.7f;
    private const float BetweenDungeons = 12;

    private const string Abilities = """
        [{ "id": "blow", "targets": "enemy", "range": { "most": 1 }, "takesPlace": true, "windUp": 0.4, "recovery": 0.4, "repeats": true,
           "do": [{ "strike": { "harm": [{ "kind": "steel", "least": 6, "most": 14 }] } }] },
         { "id": "cleave", "targets": "enemy", "range": { "most": 1 }, "takesPlace": true, "windUp": 0.4, "recovery": 0.4, "repeats": true,
           "do": [{ "strike": { "harm": [{ "kind": "steel", "least": 20, "most": 40 }] } }] }]
        """;

    // From the first corner to the second one, for the dungeon at 0.
    private static readonly (float X, float Z, float ToX, float ToZ)[] Walls =
    [
        (-Wall, -Wall, SecondRoomEnd + Wall, 0),
        (-Wall, Depth, SecondRoomEnd + Wall, Depth + Wall),
        (-Wall, 0, 0, Depth),
        (SecondRoomEnd, 0, SecondRoomEnd + Wall, Depth),
        (FirstRoomEnd, 0, SecondRoom, (Depth / 2) - CorridorHalfWidth),
        (FirstRoomEnd, (Depth / 2) + CorridorHalfWidth, SecondRoom, Depth),
        (CorridorEnd, (Depth / 2) - CorridorHalfWidth, SecondRoom, (Depth / 2) - DoorHalfWidth),
        (CorridorEnd, (Depth / 2) + DoorHalfWidth, SecondRoom, (Depth / 2) + CorridorHalfWidth),
    ];

    private static readonly Vector3 DoorSize = new(Wall, WallHeight, DoorHalfWidth * 2);
    private static readonly float[] Stays = [FirstRoomEnd / 2, (FirstRoomEnd + CorridorEnd) / 2, SecondRoom + 1.5f];

    private readonly BepuSpatialIndexProvider _indexes;
    private readonly BepuSolidGround _ground;
    private readonly Random _random;
    private readonly Life _life;
    private readonly FlagKind _isOfParty;
    private readonly Brains _brains;
    private readonly GameMoods _moods;
    private readonly GameStatuses _statuses;
    private readonly Mechanisms _mechanisms;
    private readonly KnownAbilities _blow;
    private readonly KnownAbilities _cleave;
    private readonly List<One> _dungeons = [];
    private readonly List<EntityId> _fallen = [];
    private int _steps;

    private Dungeon(World world, BepuSpatialIndexProvider indexes, BepuSolidGround ground, Life life, FlagKind isOfParty, Brains brains, GameMoods moods, GameStatuses statuses, Mechanisms mechanisms, Abilities abilities, int seed)
    {
        (World, _indexes, _ground, _life, _isOfParty, _brains, _moods, _statuses, _mechanisms, _random) = (world, indexes, ground, life, isOfParty, brains, moods, statuses, mechanisms, new Random(seed));
        _blow = new([new DefinitionReference<AbilityDefinition>(abilities.Find(new("blow"))!)]);
        _cleave = new([new DefinitionReference<AbilityDefinition>(abilities.Find(new("cleave"))!)]);
    }

    private sealed class One
    {
        public required float Z { get; init; }

        public required EntityId Door { get; init; }

        public required EntityId Group { get; init; }

        public List<EntityId> Party { get; } = [];

        public List<EntityId> Attackers { get; } = [];

        public int Stay { get; set; }
    }

    public World World { get; }

    /// <summary>How many of those who come at the party have fallen and were made anew.</summary>
    public int Replaced { get; private set; }

    public static Dungeon Create(int people, int seed = 1)
    {
        GameSetup setup = new(new MemoryContentFiles { ["abilities/all.json"] = Abilities, ["entities/all.json"] = "[]", ["moods/all.json"] = SceneParts.Moods, ["statuses/all.json"] = SceneParts.Statuses });
        RuleSchemaBuilder rules = setup.Rules;
        FlagKind isOfParty = rules.States.AddFlag("party");
        Life life = rules.AddLife(new StandardLife());
        rules.AddMovement(SceneParts.Movement);
        rules.AddVolumes(new VolumeOptions());
        Mechanisms mechanisms = setup.AddMechanisms();
        ActorOrders orders = rules.AddOrders(new OrderOptions { Line = new StackId("orders") { IsLine = true } });
        rules.AddGroups(new GroupOptions());
        bool Hostile(WorldView world, EntityId one, EntityId other) => world.Exists(one) && world.Exists(other) && world.Has(one, isOfParty) != world.Has(other, isOfParty);
        Abilities abilities = setup.AddAbilities(new AbilityOptions
        {
            Life = life,
            Orders = orders,
            Entities = setup.AddEntities(new EntityOptions { GetStates = _ => [] }),
            Actions = new StackId("actions") { IsLine = true },
            GetSpeed = static (_, _) => 4,
            TargetKinds = new Dictionary<string, Func<WorldView, EntityId, EntityId, bool>>
            {
                ["enemy"] = (world, one, other) => world.Has(other, life) && Hostile(world, one, other),
            },
        });
        Awareness awareness = rules.AddAwareness(new AwarenessOptions
        {
            Life = life,
            CanNotice = (world, one, other) => world.Has(other, life) && Hostile(world, one, other),
            Alarms = (world, one, other) => world.Has(other, life) && !Hostile(world, one, other),
        });
        Brains brains = setup.AddBrain(new BrainOptions
        {
            Life = life,
            Awareness = awareness,
            Orders = orders,
            IsHostile = Hostile,
            MakeAttack = static (_, _, _) => null,
            Abilities = abilities,
            GetLeash = static (_, _) => 4,
            IgnoreSeconds = 2,
        });
        GameStatuses statuses = setup.AddStatuses();
        GameMoods moods = setup.AddMoods(brains, statuses);
        if (!setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems) || schema is null)
        {
            throw new InvalidOperationException("The content of the dungeon has problems: " + string.Join(" ", problems));
        }
        int count = Math.Max(1, people / PeopleOfOne);
        NavigationGeometry geometry = CreateGeometry(count);
        BepuSolidGround ground = new();
        ground.Add(1, [.. geometry.Vertices], [.. geometry.Triangles], default, Quaternion.Identity);
        BepuSpatialIndexProvider indexes = new();
        World world = new(
            schema, SceneParts.TicksPerSecond, (ulong)seed, navigator: new DotRecastNavigator(NavigationMesh.Build(geometry, new NavigationMeshSettings())),
            avoidance: new DotRecastAvoidance(1f / SceneParts.TicksPerSecond),
            physics: new(new SolidObstacles(ground), indexes));
        Dungeon dungeon = new(world, indexes, ground, life, isOfParty, brains, moods, statuses, mechanisms, abilities, seed);
        world.Events.Listen<Died>(died => dungeon._fallen.Add(died.Event.Who));
        for (int index = 0; index < count; index++)
        {
            dungeon.Add(index * BetweenDungeons, (people / count) - PartySize);
        }
        world.Land();
        return dungeon;
    }

    public void Dispose()
    {
        _indexes.Dispose();
        _ground.Dispose();
    }

    public void Replenish()
    {
        World.Events.Deliver();
        foreach (EntityId who in _fallen)
        {
            foreach (One dungeon in _dungeons)
            {
                if (dungeon.Attackers.Remove(who))
                {
                    World.Remove(who);
                    AddAttacker(dungeon);
                    Replaced++;
                    break;
                }
            }
        }
        _fallen.Clear();
        World.Land();
        _steps++;
        foreach (One dungeon in _dungeons)
        {
            Direct(dungeon);
        }
    }

    private void Direct(One dungeon)
    {
        int ofDoor = _steps % (DoorOpenSteps + DoorClosedSteps);
        if (ofDoor is 0 or DoorOpenSteps)
        {
            World.Request(_mechanisms.Move, new MoveMechanism(dungeon.Door, ofDoor == 0 ? "open" : "closed"));
        }
        if (_steps % HealEverySteps == 0)
        {
            foreach (EntityId who in dungeon.Party)
            {
                if (World.View.IsDead(who))
                {
                    World.Request(_life.Revive, new Revive(who, 100));
                }
                else
                {
                    World.Request(_life.Heal, new Heal(who, 100));
                }
            }
        }
        if (_steps % StaySteps == 0)
        {
            dungeon.Stay = (dungeon.Stay + 1) % Stays.Length;
            World.PutBodies([.. dungeon.Party.Select((who, index) => new BodyPlacement(who, PlaceOf(dungeon, index)))], within: 3);
            for (int index = 0; index < dungeon.Party.Count; index++)
            {
                World.Attach(dungeon.Party[index], new Home(PlaceOf(dungeon, index)));
            }
        }
        if (_steps % SendEverySteps == 0)
        {
            foreach (EntityId who in dungeon.Attackers)
            {
                if (_brains.FindTarget(World.View, who) == default && World.View.FindParameters<Walk>(who) is null)
                {
                    Send(dungeon, who);
                }
            }
        }
        if (_steps % TauntEverySteps == 0)
        {
            World.Request(_moods.Change, SceneParts.Taunt(dungeon.Attackers[_random.Next(dungeon.Attackers.Count)], dungeon.Party[_random.Next(PartySize)], _statuses));
        }
    }

    private void Send(One dungeon, EntityId who) =>
        World.Attach(who, new Walk(new NavigationPlace(new Vector3(Stays[dungeon.Stay], 0, dungeon.Z + (Depth / 2))), speed: 4) { AllowsPartialPath = true });

    private void Add(float z, int attackers)
    {
        One dungeon = new()
        {
            Z = z,
            Door = World.Create(new NewEntity
            {
                Volume = new Volume(VolumeShape.Box(DoorSize), DoorAt(z)),
                Rules = [new Mechanism(["open", "closed"], seconds: 0.3f), new Blocks(["closed"])],
            }),
            Group = World.Create(new NewEntity { IsGroup = true, Rules = [new SharedAwareness(1) { Range = 20 }] }),
        };
        _dungeons.Add(dungeon);
        EntityId party = World.Create(new NewEntity { IsGroup = true, Rules = [new SharedAwareness(1) { Range = 20 }] });
        for (int index = 0; index < PartySize; index++)
        {
            NavigationPlace place = PlaceOf(dungeon, index);
            EntityId who = Create(place, [_isOfParty.AsValue()], [_cleave, new Brain([new KeepNear(6, 4), new UseAbilities()]) { ReactionSeconds = 0.2f }, new Home(place)]);
            World.Attach(who, new Member(party));
            dungeon.Party.Add(who);
        }
        World.SetLeader(new SetLeader(party, dungeon.Party[0]));
        for (int count = 0; count < attackers; count++)
        {
            AddAttacker(dungeon);
        }
    }

    private void AddAttacker(One dungeon)
    {
        bool isFirstRoom = dungeon.Stay == Stays.Length - 1 || (dungeon.Stay == 1 && _random.Next(2) == 0);
        float from = isFirstRoom ? 0 : SecondRoom;
        float to = isFirstRoom ? FirstRoomEnd : SecondRoomEnd;
        Vector3 at = new(from + 0.5f + (_random.NextSingle() * (to - from - 1)), 0, dungeon.Z + 0.5f + (_random.NextSingle() * (Depth - 1)));
        EntityId who = Create(new NavigationPlace(at), [], [_blow, new Brain([new UseAbilities()]) { ReactionSeconds = 0.2f }]);
        World.Attach(who, new Member(dungeon.Group));
        Send(dungeon, who);
        dungeon.Attackers.Add(who);
    }

    private EntityId Create(NavigationPlace place, StateValue[] states, RuleParameters[] rules) => World.Create(new NewEntity
    {
        States = [_life.WithFull(), .. states],
        Body = new CylinderShape(0.4f, 1.8f),
        Place = place,
        Rules = [new Sight(15) { Near = 3 }, SceneParts.AngerOf(_moods), .. rules],
    });

    private static NavigationPlace PlaceOf(One dungeon, int index) =>
        new(new Vector3(Stays[dungeon.Stay] + (index / 2 * 1.2f) - 0.6f, 0, dungeon.Z + (Depth / 2) + (index % 2 * 1.2f) - 0.6f));

    private static Vector3 DoorAt(float z) => new(CorridorEnd + (Wall / 2), WallHeight / 2, z + (Depth / 2));

    private static NavigationGeometry CreateGeometry(int dungeons)
    {
        List<Vector3> vertices = [];
        List<int> triangles = [];
        Dictionary<ulong, NavigationObstacle> doors = [];
        for (int index = 0; index < dungeons; index++)
        {
            float z = index * BetweenDungeons;
            AddQuad(new(0, 0, z), new(0, 0, z + Depth), new(SecondRoomEnd, 0, z + Depth), new(SecondRoomEnd, 0, z));
            foreach ((float x, float fromZ, float toX, float toZ) in Walls)
            {
                AddWall(new(x, 0, z + fromZ), new(toX, WallHeight, z + toZ));
            }
            doors.Add((ulong)index + 1, new NavigationObstacle(DoorAt(z), DoorSize, 0));
        }
        return new NavigationGeometry { Vertices = vertices, Triangles = triangles, TriangleLayers = [.. Enumerable.Repeat(1u, triangles.Count / 3)], PreparedObstacles = doors };

        // The top and the four sides.
        void AddWall(Vector3 low, Vector3 high)
        {
            AddQuad(new(low.X, high.Y, low.Z), new(low.X, high.Y, high.Z), high, new(high.X, high.Y, low.Z));
            AddQuad(low, new(low.X, high.Y, low.Z), new(high.X, high.Y, low.Z), new(high.X, 0, low.Z));
            AddQuad(new(low.X, 0, high.Z), new(high.X, 0, high.Z), high, new(low.X, high.Y, high.Z));
            AddQuad(low, new(low.X, 0, high.Z), new(low.X, high.Y, high.Z), new(low.X, high.Y, low.Z));
            AddQuad(new(high.X, 0, low.Z), new(high.X, high.Y, low.Z), high, new(high.X, 0, high.Z));
        }

        void AddQuad(Vector3 one, Vector3 two, Vector3 three, Vector3 four)
        {
            int first = vertices.Count;
            vertices.AddRange([one, two, three, four]);
            triangles.AddRange([first, first + 1, first + 2, first, first + 2, first + 3]);
        }
    }
}
