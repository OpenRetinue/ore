# ORE in Godot

The add-on `addons/ore` runs an ORE world in Godot 4.8 .NET and shows it. It has nodes for bodies and shots, their clips and effects, the regions of a level, the camera and the pointer. It draws the ground of a map. It has no windows and no HUD, which a game draws from what the [world](world.md) answers.

The quickest way to a game is a copy of the [demo game](../../examples/DemoGame/README.md). This page makes a project from nothing, in which a hero walks to where you click.

## The project

You need Godot 4.8 .NET, the .NET SDK 10.0.4xx, and a clone of ORE in the folder `ore`. Make a folder `MyGame` beside it for the files of this page.

The add-on is the folder `src/Ore.Godot/addons/ore` of the clone. Link it into the project, or copy it:

```sh
mkdir -p MyGame/addons
ln -s ../../ore/src/Ore.Godot/addons/ore MyGame/addons/ore
```

`MyGame.csproj` references the modules and imports the targets of the add-on. The build then names a module that is missing. `EnableDynamicLoading` puts the packages that ORE uses where Godot finds them.

```xml
<Project Sdk="Godot.NET.Sdk/4.8.0">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <EnableDynamicLoading>true</EnableDynamicLoading>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>
  <ItemGroup>
    <ProjectReference Include="../ore/src/Ore.AI/Ore.AI.csproj" />
    <ProjectReference Include="../ore/src/Ore.Characters/Ore.Characters.csproj" />
    <ProjectReference Include="../ore/src/Ore.Content/Ore.Content.csproj" />
    <ProjectReference Include="../ore/src/Ore.Navigation/Ore.Navigation.csproj" />
    <ProjectReference Include="../ore/src/Ore.Navigation.DotRecast/Ore.Navigation.DotRecast.csproj" />
    <ProjectReference Include="../ore/src/Ore.Physics/Ore.Physics.csproj" />
    <ProjectReference Include="../ore/src/Ore.Presentation/Ore.Presentation.csproj" />
    <ProjectReference Include="../ore/src/Ore.Simulation/Ore.Simulation.csproj" />
  </ItemGroup>
  <Import Project="addons/ore/Ore.Godot.targets" />
</Project>
```

`project.godot` makes the folder a Godot project:

```ini
config_version=5

[application]

config/name="MyGame"
run/main_scene="res://main.tscn"
config/features=PackedStringArray("4.8", "C#")

[dotnet]

project/assembly_name="MyGame"

[physics]

common/physics_interpolation=true
```

The world takes one step in each physics tick, so the project setting `physics/common/physics_ticks_per_second` has to be the steps per second of the world. `physics_interpolation` draws what moves between two steps.

## The first scene

`entities/people.json` has the people, as in [getting started](getting-started.md#the-content):

```json
[
  { "id": "person", "body": { "radius": 0.4, "height": 1.8 } },
  { "id": "hero", "inherits": "person" }
]
```

`main.tscn` has a camera that looks down at the floor, a light and the script:

```text
[gd_scene format=3]

[ext_resource type="Script" path="res://Game.cs" id="1"]

[sub_resource type="PlaneMesh" id="floor"]
size = Vector2(20, 20)

[node name="Game" type="Node3D"]
script = ExtResource("1")

[node name="Camera" type="Camera3D" parent="."]
transform = Transform3D(1, 0, 0, 0, 0.6, 0.8, 0, -0.8, 0.6, 0, 16, 12)

[node name="Sun" type="DirectionalLight3D" parent="."]
transform = Transform3D(1, 0, 0, 0, 0.5, 0.866, 0, -0.866, 0.5, 0, 10, 0)

[node name="Floor" type="MeshInstance3D" parent="."]
mesh = SubResource("floor")
```

`Game.cs` makes the world and shows it. The options of the movement are explained in [the setup of a game](setup.md#movement).

```csharp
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
```

Godot has a `NavigationMesh` too, so the last `using` says which one is meant.

Build and start it, where `godot` is the program of Godot 4.8 .NET:

```sh
cd MyGame
dotnet build
godot
```

Build again after each change of the code, unless you start the game from the editor, which builds by itself.

## The host

- `GodotContentFiles` reads the content from the project and from an exported pack.
- Content that lies as loose files in the folder of the player, such as what a game downloads, is read by `new FolderContentFiles(ProjectSettings.GlobalizePath("user://content"))`. For both at once, write an `IContentFiles` that asks one after the other.
- `WorldHost` steps the world, places the nodes and delivers the events. Nothing else steps a world that it shows.
- What gives orders in `_PhysicsProcess` runs before the host, with a `ProcessPhysicsPriority` below `WorldHost.DefaultPriority`. What reads the world runs after it, or from `Stepped`.
- For a new or a loaded world call `Show` again.
- If a step throws, `WorldFaulted` says so once. Show another world then, such as the last save.

## More

- [The parts of the add-on](godot-parts.md)
- [A map](godot-maps.md)
- [Scenes](godot-scenes.md): the camera, the light and scripts on a body
- [Bodies that fall](godot-ragdolls.md)
- [Loading](godot-loading.md), also of large levels
- [Smooth play](godot-performance.md)
- [Steps beside the drawing](godot-threads.md)
- [Previewing and recording scenes](previewing-scenes.md)
- [Exporting a game](godot-export.md)
