// Copyright (C) 2026 ORE team and contributors
// SPDX-License-Identifier: 0BSD

using Ore.AI;
using Ore.AI.Decisions;
using Ore.Content;
using Ore.Narrative.Triggers;
using Ore.Navigation;
using Ore.Navigation.DotRecast;
using Ore.Simulation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Attributes;
using Ore.Simulation.Combat;
using Ore.Simulation.Definitions;
using Ore.Simulation.Groups;
using Ore.Simulation.Items;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Statuses;
using Ore.Simulation.Things;
using Ore.Simulation.Volumes;

namespace DemoGame;

/// <summary>The parts of ORE that this game uses, and the start of its world. Nothing here needs Godot.</summary>
public sealed class GameRules
{
    public const float WalkSpeed = 4;

    private const float FloorHalf = 12;

    private readonly GameSetup _setup;
    private readonly Levels _levels;
    private readonly LevelTriggers _triggers;

    public GameRules(IContentFiles files)
    {
        _setup = new GameSetup(files);
        RuleSchemaBuilder rules = _setup.Rules;

        GameAttributes attributes = _setup.AddAttributes();
        Life = rules.AddLife(attributes.AsValue<FullLife>("max_life", question => question.Of));
        _setup.AddLifeEffects(Life);
        BodyMovement movement = rules.AddMovement(new MovementOptions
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
        Orders = rules.AddOrders(new OrderOptions { Line = new StackId("orders") { IsLine = true } });
        rules.AddGroups(new GroupOptions());
        rules.AddVolumes(new VolumeOptions());
        rules.AddItems(new ItemOptions());
        _setup.AddStatuses();

        Entities = _setup.AddEntities();
        _setup.AddBelonging(Entities);
        _levels = _setup.AddLevels(Entities);
        Usables = _setup.AddUsables(new UsableOptions { Mechanisms = _setup.AddMechanisms(), Movement = movement, Orders = Orders });

        Abilities = _setup.AddAbilities(new AbilityOptions
        {
            Life = Life,
            Orders = Orders,
            Entities = Entities,
            Actions = new StackId("actions") { IsLine = true },
            GetSpeed = (_, _) => WalkSpeed,
            TargetKinds = new Dictionary<string, Func<WorldView, EntityId, EntityId, bool>>
            {
                ["enemy"] = IsEnemy,
                ["friend"] = (world, user, target) => !IsEnemy(world, user, target),
            },
        });
        Awareness awareness = rules.AddAwareness(new AwarenessOptions { Life = Life, CanNotice = IsEnemy });
        _setup.AddBrain(new BrainOptions { Life = Life, Awareness = awareness, Orders = Orders, IsHostile = IsEnemy, Abilities = Abilities });

        _triggers = _setup.AddTriggers(new TriggerOptions
        {
            Levels = _levels,
            Kinds = new Dictionary<string, Func<WorldView, EntityId, bool>> { ["party"] = IsInParty },
        });
    }

    public Life Life { get; }

    public ActorOrders Orders { get; }

    public EntityDefinitions Entities { get; }

    public Usables Usables { get; }

    public Abilities Abilities { get; }

    /// <summary>Loads the content and makes a world with a level, or gives null and what is wrong with the content.</summary>
    public World? Start(string level, int ticksPerSecond, out IReadOnlyList<ContentProblem> problems)
    {
        if (!_setup.TryBuild(out RuleSchema? schema, out problems))
        {
            return null;
        }
        World world = new(schema, ticksPerSecond, seed: 1, navigator: new DotRecastNavigator(MakeFloor()));
        _levels.Create(world, level);
        _triggers.Begin(world);
        return world;
    }

    /// <summary>Whether two would fight: one of them belongs to the party and the other does not.</summary>
    public bool IsEnemy(WorldView world, EntityId one, EntityId other) =>
        world.Has(one, Life) && world.Has(other, Life) && IsInParty(world, one) != IsInParty(world, other);

    private static bool IsInParty(WorldView world, EntityId who) =>
        world.TryGetGroup(who, out EntityId group) && world.TryFind(new DefinitionId("party"), out EntityId party) && group == party;

    private static NavigationMesh MakeFloor() => NavigationMesh.Build(
        new NavigationGeometry
        {
            Vertices = [new(-FloorHalf, 0, -FloorHalf), new(-FloorHalf, 0, FloorHalf), new(FloorHalf, 0, FloorHalf), new(FloorHalf, 0, -FloorHalf)],
            Triangles = [0, 1, 2, 0, 2, 3],
            TriangleLayers = [1, 1],
        },
        new NavigationMeshSettings());
}
