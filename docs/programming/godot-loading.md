# Loading in Godot

## Behind a loading screen

`TryBuild` can run in `Task.Run` while the main thread draws. Until the task has ended, nothing else touches the setup, and what the game does in it touches no node. A `Progress<LoadProgress>` made on the main thread calls back there with the stage and how much of it is done. `Part` and `PartTook` say which folder or step was done last and how long it took, so you can see which kind of definition is slow.

`WithoutCollections.Run` holds the garbage collector off meanwhile, which makes the load shorter and keeps the screen from hitching. It needs the memory that the load allocates. Call `GC.Collect()` behind the screen afterwards.

Take a [save](world.md#saving) there once and throw it away, since the first one is slow.

## Large levels

A level in [pieces](../content/pieces.md) comes and goes by regions. `WorldRegions` says which are wanted, and `RegionLoader` loads their scenes and frees them over several frames, one region an update. A large scene that was let go is hidden at once, but for some frames its scripts go on and a ray can still hit its bodies.

1. Call `Begin` after the world is shown, with the regions in which it starts.
2. In `Stepped`, call `WorldRegions.Update`, then `RegionLoader.Update`, then `Journeys.Update`.
3. Look at `Failed` while a loading screen waits. A region that could not be loaded is there, and `Retry` tries it again.

The event `RegionLoaded` tells a rule that watches the world, and whoever listens, that the ground of a region is there.

What comes with a region, such as its ground, is an `IRegionPart`:

| Method | Runs on | Do there |
|---|---|---|
| `FindResources` | a worker | Name the files that `Prepare` and `PrepareScene` need. Load nothing and touch no node |
| `Prepare` | the same worker | Make what is large, such as a `BepuGroundPiece` or `NavigationMesh.MakeReady`. Load nothing and touch no node |
| `PrepareScene` | the same worker | Look up nodes of the scene and set values on them, such as for each mesh. It is not in the tree yet. Load nothing, touch no other node and change no resource that another region may share |
| `AttachAhead` | main thread, over some frames | Place some of the tiles with `DotRecastNavigator.AddAhead`, 128 in a frame |
| `Attach` | main thread | Add what was prepared |
| `Detach` | main thread | Take it away. Dispose of a large piece with `Task.Run` |
| `Discard` | main thread | Dispose of what was prepared and is not used |

A load in `Prepare` or `PrepareScene` can wait for the main thread while that waits for the worker, and then the game stands still. For the same reason name the script of a node or resource of your own that they make.
