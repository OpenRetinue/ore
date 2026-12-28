# Smooth play in Godot

- **Models:** at most `WorldHost.MostBodiesMadePerStep` appear in a step. Set it lower for slow models, or set `MostTimeMakingBodiesPerStep`, after which no other is begun. That limit depends on the machine, so leave it out where a run has to repeat exactly.
- **Crowds:** `BodyModels.AnimatesOnThreads` animates the models on several threads. It gained time with several hundred bodies that only walk, and none in a fight of 100 to 200, so measure a scene of your own game. A script below a model, such as on what a body holds, then runs on a thread too, where Godot refuses calls to nodes elsewhere. A script elsewhere that reads a bone or a hand in `_Process` gets the pose of the frame before.
- **Small bodies:** `BodyModels.HalfRateBelowShareOfScreen` moves the clips of a body that is smaller on the screen than this only in every second frame, and it looks at nobody. 0.05 means a twentieth of the height of the screen. It is measured on the height of the body or its length from back to front, whichever is larger. It also helps with fewer bodies, and goes with the threads.
- **First models:** `BodyModels.Prepare` makes a body ready before the first model of it appears. Call it behind the loading screen. For bodies that come with a [region](godot-loading.md#large-levels), give `BodyModels.FindResources` to `FindResources` of the part, and prepare one body in each `AttachAhead`.
- **Shaders:** show one of everything in front of the camera for a frame, under the loading screen. Include outlines, overrides and effects, a point light with a shadow, and a reflection probe if the game has one. What is made and freed at once prepares nothing. Hold the materials afterwards, since Godot compiles again for a new material when the last like it is gone.
- **Compile ahead:** .NET compiles a method when it first runs, which makes the first fight stutter. Do it [at the export](godot-export.md#compiling-ahead).
- **Compile once:** `<TieredPGO>false</TieredPGO>` in the project file leaves out the measuring that .NET does before it compiles a method a second time. It helps in the editor most, where nothing is compiled ahead.
- **Play before the player does:** let a [hidden world](#a-hidden-world) fight behind the loading screen.
- **Collect the garbage of the load:** call `GC.Collect()` as the last thing behind the loading screen, or the first collection in play has to go through all that was loaded.
- **Garbage collector:** set `GCSettings.LatencyMode` to `SustainedLowLatency` when the game starts.

## A hidden world

What runs for the first time is slow, also in a game that is compiled ahead. Make a second world from the same schema, with a navigator and solid ground of its own, let it play and throw it away. Nothing of it reaches the world of the player.

```csharp
World hidden = new(schema, ticksPerSecond: 60, seed: 1, navigator: new DotRecastNavigator(mesh));
EntityId walker = hidden.Create(entities.Make(new DefinitionId("hero"), new NavigationPlace(new Vector3(-5, 0, 0))));
hidden.Attach(walker, new Walk(new NavigationPlace(new Vector3(5, 0, 0)), speed: 4));
for (int step = 0; step < 300; step++)
{
    hidden.Step();
    hidden.Events.Deliver();
}
```

- Put in it what the first minutes bring: a few people of each side who fight for five seconds with their abilities, a shot, a death with its ragdoll and a talk. Only what happens there is fast later.
- It can run in the same `Task.Run` as the load, after `TryBuild`. Make the world of the player when it has ended.
- The nodes run code of their own, such as for the first blow or ragdoll that is drawn. To prepare that too, `Show` a world like this in the `WorldHost` of the game under the loading screen, with the models and cues and without sound, and then show that of the player. `FastForward` prepares no cues, since it plays none.
