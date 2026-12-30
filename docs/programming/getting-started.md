# Getting started in code

This page makes a console program in which a hero walks across a floor. It needs the .NET SDK 10.0.4xx and a clone of ORE, here in the folder `ore` beside the project. [ORE in Godot](godot.md) shows the same world in a window, and the [demo game](../../examples/DemoGame/README.md) has a fight to begin with.

## The project

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>
  <ItemGroup>
    <ProjectReference Include="../ore/src/Ore.Simulation/Ore.Simulation.csproj" />
    <ProjectReference Include="../ore/src/Ore.Navigation.DotRecast/Ore.Navigation.DotRecast.csproj" />
    <None Update="data/**" CopyToOutputDirectory="PreserveNewest" />
  </ItemGroup>
</Project>
```

`Ore.Simulation` is the world and its rules, and `Ore.Navigation.DotRecast` finds ways on the ground. Add the other [modules](../../README.md#modules) when you use them.

## A version of ORE

Each [release](https://github.com/OpenRetinue/ore/releases) has a tag, such as `v0.5.0`. If your game is a Git repository, add ORE to it as a submodule in place of the clone, and choose the tag there. Git then keeps your game on that version:

```sh
git submodule add https://github.com/OpenRetinue/ore.git ore
git -C ore checkout v0.5.0
git add ore
```

Whoever clones the game adds `--recurse-submodules`.

For a newer version, read its upgrade notes in the [changelog](../../CHANGELOG.md), then run `git -C ore fetch --tags`, check out its tag and add `ore` again. Before 1.0.0 the second number goes up when something breaks. `main` is what comes after the last release.

## The content

People, items, abilities and levels are [content](../content/index.md): JSON files that are checked when the game starts. This is `data/entities/people.json`:

```json
[
  { "id": "person", "body": { "radius": 0.4, "height": 1.8 } },
  { "id": "hero", "inherits": "person" }
]
```

`FolderContentFiles` reads the content from a folder. For files that lie elsewhere, such as in an archive, implement `IContentFiles`.

## The program

All of the following goes into `Program.cs`.

```csharp
using System.Numerics;
using Ore.Content;
using Ore.Navigation;
using Ore.Navigation.DotRecast;
using Ore.Simulation;
using Ore.Simulation.Definitions;
using Ore.Simulation.Movement;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
```

A `GameSetup` collects the parts of the game. Each part is a call, and what you do not add is not there: without `AddMovement` nobody can walk.

```csharp
GameSetup setup = new(new FolderContentFiles(Path.Combine(AppContext.BaseDirectory, "data")));
EntityDefinitions entities = setup.AddEntities();
setup.Rules.AddMovement(new MovementOptions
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
```

A walker of this kind stands and walks on ground of the layer 1. [Movement](setup.md#movement) explains the layers and the numbers.

`TryBuild` loads and checks all content. Every problem names its file and line. After it, nothing can be added to the setup, and to try again you make a new one.

```csharp
if (!setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems))
{
    throw new InvalidOperationException(string.Join('\n', problems));
}
```

Walkers need ground. A game makes the triangles from its levels, with a layer for each: nobody walks on a triangle whose layers are 0. The unit is the metre, and Y points up.

```csharp
NavigationGeometry floor = new()
{
    Vertices = [new(-10, 0, -10), new(-10, 0, 10), new(10, 0, 10), new(10, 0, -10)],
    Triangles = [0, 1, 2, 0, 2, 3],
    TriangleLayers = [1, 1],
};
NavigationMesh mesh = NavigationMesh.Build(floor, new NavigationMeshSettings());
```

Now the world. `Create` and `Attach` ask for something that happens at the start of the next step. The walk is a **rule** that is attached to the hero, as everything is that somebody does, has or suffers.

```csharp
World world = new(schema, ticksPerSecond: 60, seed: 1, navigator: new DotRecastNavigator(mesh));
EntityId hero = world.Create(entities.Make(new DefinitionId("hero"), new NavigationPlace(new Vector3(-5, 0, 0))));
world.Attach(hero, new Walk(new NavigationPlace(new Vector3(5, 0, 0)), speed: 4));
```

A world advances in steps of equal length, here 60 in a second. It has no clock, so the program decides when the next step comes. Events wait until `Deliver` calls the handlers.

```csharp
bool isThere = false;
world.Events.Listen<WalkEnded>(told => isThere = told.Event.Result == WalkResult.Arrived);
while (!isThere && world.Tick < 600)
{
    world.Step();
    world.Events.Deliver();
}
Console.WriteLine($"{world.View.GetPlace(hero).Position} after {world.Tick / 60.0:0.0} s");
```

`dotnet run` prints `<4.9999957, 0.05, 0> after 2.5 s`. The hero stands 5 cm above the floor, since the navigation mesh is only as exact as its cells.

## What to add next

| For | Add | Page |
|---|---|---|
| Life and harm | `AddAttributes`, `Rules.AddLife` | [Writing a rule](rules.md) |
| A rule of your own | `Rules.AddRule` | [Writing a rule](rules.md) |
| Orders of a player | `Rules.AddOrders`, `PlayerOrders` | [Orders of a player](orders.md) |
| Levels, regions, saves | `AddLevels`, `AddPieces`, `AddArrivals` | [The world and its saves](world.md) |
| Walls that stop sight and shots | the parameter `physics` of `World`, with `BepuSolidGround` | |
| Walkers who step aside for each other | the parameter `avoidance` of `World`, with `DotRecastAvoidance` | |
| Blows whose end a scene decides, and props | `AddStaging`, after `AddAbilities` | [Staged blows](../content/staged-blows.md), [props](../content/props.md) |
| Scenes that knock somebody down | `AddKnockDown`, after `AddRagdolls` | [Staged blows](../content/staged-blows.md#knocking-somebody-down) |
| Abilities, items, triggers, talks, quests | `AddAbilities`, `AddItems`, `AddTriggers`, `AddConversations`, `AddQuests` | [Content](../content/index.md) |

[The setup of a game](setup.md) lists every call with the content that needs it.
