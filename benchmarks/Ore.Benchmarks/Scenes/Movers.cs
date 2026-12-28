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
using Ore.Simulation.Actors;
using Ore.Simulation.Groups;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Volumes;

namespace Ore.Benchmarks.Scenes;

/// <summary>People who walk to places, steer, are flung and jump, are put somewhere else, and leave the world and return to it, each of them
/// being given something new every few seconds. A few more walk about on the deck of a ferry, which goes back and forth beside the floor and turns by a quarter each time.</summary>
public sealed class Movers : IScene
{
    private const int Round = 5;
    private const int ActionEverySteps = 30;

    private const int Riders = 3;
    private const float HalfDeck = 3;
    private const float HalfHole = 1;
    private const float FromMiddle = 2;

    // Up to the edge of the floor, far from where the others are.
    private static readonly Vector3 Here = new(SceneParts.FloorHalfSizeMeters + HalfDeck, 0, -10);
    private static readonly Vector3 There = Here with { Z = 10 };
    private static readonly NavigationMesh Floor = NavigationMesh.Build(
        SceneParts.FloorGeometry with { Stops = new Dictionary<ulong, NavigationStop> { [1] = CreateStop("here", Here, 0), [2] = CreateStop("there", There, MathF.PI / 2) } },
        new NavigationMeshSettings());

    private readonly BepuSpatialIndexProvider _indexes;
    private readonly Random _random;
    private readonly EntityId _ferry;
    private readonly (EntityId Who, EntityId Order)[] _riders = new (EntityId, EntityId)[Riders];
    private readonly List<EntityId> _people = [];
    private readonly EntityId[] _last;
    private readonly bool[] _away;
    private int _turn;

    private Movers(World world, BepuSpatialIndexProvider indexes, int seed, int people)
    {
        World = world;
        _indexes = indexes;
        _random = new Random(seed);
        _last = new EntityId[people];
        _away = new bool[people];
        Volume deck = new(VolumeShape.Box(new Vector3(2 * HalfDeck, 2.2f, 2 * HalfDeck)), Here + FerryRule.Middle);
        _ferry = world.Create(new NewEntity { Volume = deck, Rules = [new Ferry()] });
        for (int index = 0; index < Riders; index++)
        {
            _riders[index].Who = world.Create(new NewEntity { Body = new CylinderShape(0.4f, 1.8f), Place = new(Here + CornerOf(index)) });
        }
    }

    public World World { get; }

    public IReadOnlyList<EntityId> People => _people;

    /// <summary>How many walk on the deck now while it is on the way.</summary>
    public int WalkersOnTheWay => _riders.Count(rider => World.View.TryGetPlatform(rider.Who, out _) && World.View.GetVelocity(rider.Who) != Vector3.Zero);

    public static Movers Create(int people, int seed = 1)
    {
        GameSetup setup = new(new MemoryContentFiles());
        RuleSchemaBuilder rules = setup.Rules;
        rules.AddMovement(SceneParts.Movement);
        rules.AddVolumes(new VolumeOptions());
        rules.AddRule(FerryRule.Name, 1, new FerryRule());
        rules.AddOrders(new OrderOptions { Line = new StackId("orders") { IsLine = true } });
        if (!setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems) || schema is null)
        {
            throw new InvalidOperationException("The content of the movers has problems: " + string.Join(" ", problems));
        }
        World world = SceneParts.Open(schema, seed, out BepuSpatialIndexProvider indexes, Floor);
        Movers movers = new(world, indexes, seed, people);
        for (int count = 0; count < people; count++)
        {
            movers._people.Add(world.Create(new NewEntity { Body = new CylinderShape(0.4f, 1.8f), Place = new(movers.Somewhere(30)) }));
        }
        return movers;
    }

    public void Dispose() => _indexes.Dispose();

    public void Replenish()
    {
        World.Land();
        _turn++;
        if (_turn % ActionEverySteps != 0)
        {
            return;
        }
        int round = _turn / ActionEverySteps;
        SendRiders(round);
        for (int index = 0; index < _people.Count; index++)
        {
            EntityId who = _people[index];
            if (_away[index])
            {
                World.Return(who, 2);
                _away[index] = false;
                continue;
            }
            Vector3 here = World.View.GetPlace(who).Position;
            if (_last[index] != default)
            {
                World.End(_last[index]);
            }
            switch ((index + round) % Round)
            {
                case 0:
                    _last[index] = World.Attach(who, new Steer(_random.NextSingle() * MathF.Tau, 3) { IgnoresOthers = true });
                    break;
                case 1:
                    _last[index] = World.Attach(who, new Fling(_random.NextSingle() * MathF.Tau, 2, 0.5f));
                    break;
                case 2:
                    _last[index] = World.Attach(who, new Jump(new NavigationPlace(Near(here, 3)), 0.6f, 1));
                    break;
                case 3:
                    _last[index] = World.Attach(who, new MoveTo(new Walk(new NavigationPlace(Somewhere(30)), 4)));
                    break;
                default:
                    World.PutBodies([new BodyPlacement(who, new NavigationPlace(Somewhere(30)))], 2);
                    if (index % 2 == 0)
                    {
                        World.Leave(who);
                        _away[index] = true;
                    }
                    break;
            }
        }
    }

    // Each to the opposite corner, around the hole and past the others, or to the next one.
    private void SendRiders(int round)
    {
        for (int index = 0; index < Riders; index++)
        {
            (EntityId who, EntityId order) = _riders[index];
            if (order != default)
            {
                World.End(order);
            }
            World.View.TryGetKeptPlace(new KeptPlace(_ferry, CornerOf(index + (round * (index == 0 ? 1 : 2))) - FerryRule.Middle), out NavigationPlace corner);
            _riders[index].Order = World.Attach(who, new MoveTo(new Walk(corner, 4)));
        }
    }

    private static Vector3 CornerOf(int number) => new((number & 3) is 0 or 1 ? FromMiddle : -FromMiddle, 0, (number & 3) is 1 or 2 ? FromMiddle : -FromMiddle);

    private static NavigationStop CreateStop(string name, Vector3 at, float yaw)
    {
        List<Vector3> vertices = [];
        List<int> triangles = [];
        Add(-HalfDeck, -HalfDeck, HalfDeck, -HalfHole);
        Add(-HalfDeck, -HalfHole, -HalfHole, HalfHole);
        Add(HalfHole, -HalfHole, HalfDeck, HalfHole);
        Add(-HalfDeck, HalfHole, HalfDeck, HalfDeck);
        return new() { Name = name, Vertices = vertices, Triangles = triangles, Position = at, YawRadians = yaw };

        void Add(float x, float z, float toX, float toZ)
        {
            int first = vertices.Count;
            vertices.AddRange([new(x, 0, z), new(x, 0, toZ), new(toX, 0, toZ), new(toX, 0, z)]);
            triangles.AddRange([first, first + 1, first + 2, first, first + 2, first + 3]);
        }
    }

    private Vector3 Somewhere(float half) => new((_random.NextSingle() - 0.5f) * 2 * half, 0, (_random.NextSingle() - 0.5f) * 2 * half);

    private Vector3 Near(Vector3 from, float distance) => from + new Vector3((_random.NextSingle() - 0.5f) * 2 * distance, 0, (_random.NextSingle() - 0.5f) * 2 * distance);

    private sealed record Ferry : RuleParameters;

    private sealed class FerryRule : Rule<Ferry>, IRunEachStep, IOpenGround
    {
        public const string Name = "movers:ferry";

        private const int RideSteps = 60;
        private const int LegSteps = 80;

        // Of the space on the deck, above its floor.
        public static readonly Vector3 Middle = Vector3.UnitY;

        public StepPhase Phase => StepPhase.RunningOrders;

        public void Run(RuleContext rule)
        {
            (long leg, long step) = Math.DivRem(rule.World.Tick, LegSteps);
            if (step is > 0 and <= RideSteps)
            {
                float share = step / (float)RideSteps;
                share = leg % 2 == 0 ? share : 1 - share;
                rule.MovePlatform(new(rule.Owner, Vector3.Lerp(Here, There, share) + Middle, MathF.PI / 2 * share) { HasArrived = step == RideSteps });
            }
        }

        public ulong? GetOpenGround(RuleAnswer rule) => rule.World.IsOnTheWay(rule.Owner) ? null : rule.World.GetVolume(rule.Owner).Position.Z < 0 ? 1UL : 2UL;
    }
}
