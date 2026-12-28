// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Physics.Bepu;
using Ore.Physics.Ragdolls;
using Ore.Simulation;
using Ore.Simulation.Actors;
using Ore.Simulation.Definitions;
using Ore.Simulation.Movement;
using Ore.Simulation.Ragdolls;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;

namespace Ore.Benchmarks.Scenes;

/// <summary>People who hang limp, are carried and thrown, are knocked down, and die on their feet or in the air, and who stand up again each time. At times more of them fall than the world lets
/// fall at once. <see cref="Outcomes"/> counts how often each came about.</summary>
public sealed class Tumblers : IScene
{
    private const int Kinds = 4;
    private const int StepsOfATurn = 8 * SceneParts.TicksPerSecond;
    private const int MostFalling = 8;

    private static readonly Ragdoll Limp = new() { Condition = "stunned", Bone = "spine" };
    private static readonly Ragdoll Fighting = Limp with { Bone = "head", Strength = Formula.FromNumber(1) };

    private readonly IDisposable[] _physics;
    private readonly Life _life;
    private readonly BodyMovement _movement;
    private readonly Random _random;
    private readonly List<EntityId> _people = [];
    private readonly bool[] _wasLimp;
    private readonly Dictionary<string, int> _outcomes = new()
    {
        ["held"] = 0,
        ["let go"] = 0,
        ["stood up"] = 0,
        ["moved stiff"] = 0,
        ["died limp"] = 0,
        ["dead fell"] = 0,
        ["dead lay without bones"] = 0,
    };

    private int _turn;

    private Tumblers(World world, IDisposable[] physics, Life life, BodyMovement movement, int seed, int people)
    {
        World = world;
        _physics = physics;
        _life = life;
        _movement = movement;
        _random = new Random(seed);
        _wasLimp = new bool[people];
    }

    public World World { get; }

    /// <summary>How often each came about that the scene is made for, counted in steps for what lasts. One that stays 0 is a fault.</summary>
    public IReadOnlyDictionary<string, int> Outcomes => _outcomes;

    public static Tumblers Create(int people, int seed = 1)
    {
        GameSetup setup = new(new MemoryContentFiles
        {
            ["entities/all.json"] = """[{ "id": "man", "body": { "radius": 0.4, "height": 1.8 }, "death": { "kind": "ragdoll", "skeleton": "man" } }]""",
            ["skeletons/all.json"] = """
                [{ "id": "man", "massKilograms": 70, "bones": [
                  { "name": "hips", "radiusMeters": 0.12, "lengthMeters": 0.2, "restPosition": [0, 1, 0] },
                  { "name": "spine", "parent": "hips", "radiusMeters": 0.15, "lengthMeters": 0.3, "restPosition": [0, 0.25, 0], "swingRadians": 0.4, "twistLeastRadians": -0.3, "twistMostRadians": 0.3 },
                  { "name": "head", "parent": "spine", "radiusMeters": 0.1, "lengthMeters": 0.05, "restPosition": [0, 0.55, 0], "swingRadians": 0.6 },
                  { "name": "left", "parent": "hips", "radiusMeters": 0.07, "lengthMeters": 0.7, "restPosition": [0.1, 0, 0], "restOrientation": [0, 0, 1, 0], "swingRadians": 1 },
                  { "name": "right", "parent": "hips", "radiusMeters": 0.07, "lengthMeters": 0.7, "restPosition": [-0.1, 0, 0], "restOrientation": [0, 0, 1, 0], "swingRadians": 1 }] }]
                """,
            ["poses/all.json"] = $$"""[{ "id": "man", "skeleton": "man", "stands": "stand", "clips": { "stand": "{{Standing()}}" } }]""",
        });
        Life life = setup.Rules.AddLife(new StandardLife());
        BodyMovement movement = setup.Rules.AddMovement(SceneParts.Movement);
        setup.Rules.AddClaim("stunned", new ClaimOptions { HoldsTarget = true });
        EntityDefinitions entities = setup.AddEntities(new EntityOptions { GetStates = _ => [life.WithFull()] });
        setup.AddRagdolls(mostFalling: MostFalling);
        if (!setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems) || schema is null)
        {
            throw new InvalidOperationException("The content of the tumblers has problems: " + string.Join(" ", problems));
        }
        const float Half = SceneParts.FloorHalfSizeMeters;
        BepuSolidGround ground = new();
        ground.Add(1, [new(-Half, 0, -Half), new(-Half, 0, Half), new(Half, 0, Half), new(Half, 0, -Half)], [0, 1, 2, 0, 2, 3], default, Quaternion.Identity);
        IRagdollWorld ragdolls = new BepuRagdollProvider().Create(ground);
        BepuSpatialIndexProvider indexes = new();
        World world = SceneParts.Open(schema, seed, new WorldPhysics(ground, indexes, ragdolls));
        Tumblers tumblers = new(world, [ragdolls, ground, indexes], life, movement, seed, people);
        for (int count = 0; count < people; count++)
        {
            tumblers._people.Add(world.Create(entities.Make(new DefinitionId("man"), new NavigationPlace(tumblers.Somewhere()))));
        }
        return tumblers;
    }

    public void Dispose()
    {
        foreach (IDisposable one in _physics)
        {
            one.Dispose();
        }
    }

    public void Replenish()
    {
        World.Land();
        _turn++;
        for (int index = 0; index < _people.Count; index++)
        {
            Count(index);
            GoOn(_people[index], index % Kinds, (_turn + (index * StepsOfATurn / _people.Count)) % StepsOfATurn);
        }
    }

    private void GoOn(EntityId who, int kind, int step)
    {
        switch (kind, step)
        {
            // Lifted, carried and thrown. The second kind fights it.
            case (0 or 1, 0):
                World.Attach(who, kind == 0 ? Limp : Fighting);
                World.Attach(who, new Lift { Height = 2, MoveSpeed = 6 });
                break;
            case (0, 20):
                World.Request(_movement.MoveLifted, new MoveLifted(who, new NavigationPlace(Somewhere())));
                break;
            case (0, 50):
                Vector3 here = World.View.GetPlace(who).Position;
                float turn = _random.NextSingle() * MathF.Tau;
                World.Attach(who, new Push(new NavigationPlace(here + new Vector3(MathF.Sin(turn), 0, MathF.Cos(turn))), 4, 4, 0.5f));
                break;
            // Killed as they hang.
            case (1, 40):
                World.Request(_life.Kill, new Kill(who));
                break;
            // Knocked down as they walk.
            case (2 or 3, 0):
                World.Attach(who, new Walk(new NavigationPlace(Somewhere()), speed: 3));
                break;
            case (2, 30):
                World.Attach(who, Limp);
                World.Attach(who, new Fling(_random.NextSingle() * MathF.Tau, 2, 0.5f));
                break;
            // Killed as they walk.
            case (3, 30):
                World.Request(_life.Kill, new Kill(who));
                break;
            case (1 or 3, StepsOfATurn - 10):
                World.Request(_life.Revive, new Revive(who, 100));
                break;
            default:
                break;
        }
    }

    private void Count(int index)
    {
        EntityId who = _people[index];
        bool isLimp = World.View.TryGetRagdoll(who, out CurrentRagdoll ragdoll);
        bool isDead = _life.GetCondition(World.View, who) == LifeCondition.Dead;
        string? outcome = isLimp ? !ragdoll.HasBones ? "moved stiff" : ragdoll.IsHeld ? "held" : "let go"
            : _wasLimp[index] ? isDead ? "died limp" : "stood up"
            : !isDead ? null
            : World.View.IsRagdoll(who) ? "dead fell" : "dead lay without bones";
        if (outcome is not null)
        {
            _outcomes[outcome]++;
        }
        _wasLimp[index] = isLimp;
    }

    private Vector3 Somewhere() => new((_random.NextSingle() - 0.5f) * 40, 0, (_random.NextSingle() - 0.5f) * 40);

    private static string Standing()
    {
        Quaternion down = new(0, 0, 1, 0);
        BonePose[] pose = [new(new(0, 1, 0), Quaternion.Identity), new(default, Quaternion.Identity), new(default, Quaternion.Identity), new(default, down), new(default, down)];
        return ClipPoses.ToText([.. pose, .. pose], pose.Length);
    }
}
