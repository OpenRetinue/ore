// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Navigation;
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

namespace Ore.Benchmarks.Scenes;

/// <summary>People who walk to places, steer, are flung and jump, are put somewhere else, and leave the world and return to it, each of them
/// being given something new every few seconds.</summary>
public sealed class Movers : IScene
{
    private const int Round = 5;
    private const int ActionEverySteps = 30;

    private readonly BepuSpatialIndexProvider _indexes;
    private readonly Random _random;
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
    }

    public World World { get; }

    public IReadOnlyList<EntityId> People => _people;

    public static Movers Create(int people, int seed = 1)
    {
        GameSetup setup = new(new MemoryContentFiles());
        RuleSchemaBuilder rules = setup.Rules;
        rules.AddMovement(SceneParts.Movement);
        rules.AddOrders(new OrderOptions { Line = new StackId("orders") { IsLine = true } });
        if (!setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems) || schema is null)
        {
            throw new InvalidOperationException("The content of the movers has problems: " + string.Join(" ", problems));
        }
        World world = SceneParts.Open(schema, seed, out BepuSpatialIndexProvider indexes);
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

    private Vector3 Somewhere(float half) => new((_random.NextSingle() - 0.5f) * 2 * half, 0, (_random.NextSingle() - 0.5f) * 2 * half);

    private Vector3 Near(Vector3 from, float distance) => from + new Vector3((_random.NextSingle() - 0.5f) * 2 * distance, 0, (_random.NextSingle() - 0.5f) * 2 * distance);
}
