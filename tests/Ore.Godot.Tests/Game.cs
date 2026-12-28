// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using Godot;
using Ore.Content;
using Ore.Godot;
using Ore.Navigation;
using Ore.Navigation.DotRecast;
using Ore.Simulation;
using Ore.Simulation.Definitions;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using NavigationMesh = Ore.Navigation.DotRecast.NavigationMesh;

namespace Ore.Godot.Tests;

/// <summary>The first scene of docs/programming/godot.md.</summary>
public partial class Game : Node3D
{
    private readonly WorldHost _host = new();
    private readonly PlayerOrders _orders = new();
    private ActorOrders _actorOrders = null!;
    private EntityId _hero;

    public override void _Ready()
    {
        GameSetup setup = new(new GodotContentFiles());
        EntityDefinitions entities = setup.AddEntities();
        setup.Rules.AddMovement(MakeMovement());
        _actorOrders = setup.Rules.AddOrders(new OrderOptions { Line = new StackId("orders") { IsLine = true } });
        if (!setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems))
        {
            throw new InvalidOperationException(string.Join('\n', problems));
        }

        World world = new(schema, ticksPerSecond: Engine.PhysicsTicksPerSecond, seed: 1, navigator: new DotRecastNavigator(MakeMesh()));
        _hero = world.Create(entities.Make(new DefinitionId("hero"), new NavigationPlace(new(-5, 0, 0))));
        _orders.Begin(world);

        AddChild(_host);
        _host.Show(world, _ =>
        {
            Node3D body = new();
            body.AddChild(new MeshInstance3D { Mesh = new CapsuleMesh { Radius = 0.4f, Height = 1.8f }, Position = new Vector3(0, 0.9f, 0) });
            return body;
        });
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } click
            && GroundPicker.TryPick(GetViewport().GetCamera3D(), click.Position, ground: null, height: 0, out NavigationPlace place))
        {
            _orders.Give(_actorOrders.Walk, _hero, new WalkOrder(place, Speed: 4));
        }
    }

    private static MovementOptions MakeMovement() => new()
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
    };

    private static NavigationMesh MakeMesh() => NavigationMesh.Build(
        new NavigationGeometry
        {
            Vertices = [new(-10, 0, -10), new(-10, 0, 10), new(10, 0, 10), new(10, 0, -10)],
            Triangles = [0, 1, 2, 0, 2, 3],
            TriangleLayers = [1, 1],
        },
        new NavigationMeshSettings());
}
