# The parts of the add-on

Make the models and the cues before you show the world, or the first one goes without them.

| For | Use | Note |
|---|---|---|
| Models and their clips | `BodyModels`, with a `WorldBodyReader` | Put the model into the node of the body. `FindMissing` lists the models and clips that the project lacks |
| Who [looks at whom](../content/bodies.md#gaze) | `gazes` of the `WorldBodyReader`, a list of `IGazeSource` | The first source that has an answer counts. `SceneGaze` goes first, and lets the people of a [scene](../content/scene-bodies.md#who-looks-at-whom) look where it says. Set `BodyModels.Props` to the `SceneProps`, or nobody looks at a prop. Who looks at whom in a talk is a rule of the game, written as an `IGazeSource`. `Chest` of a `GazeTarget` says how much of the turn the chest takes, also in a clip. For a body without a reader call `BodyModel.GazeAt` |
| Whose [hand stays on what](../content/bodies.md#arms) | `reaches` of the `WorldBodyReader`, a list of `IReachSource` | As for `gazes`. `SceneReach` goes first, for the [scenes](../content/scene-bodies.md#a-hand-that-stays-on-something). A hand reaches for a prop only with `BodyModels.Props` too. For a body without a reader call `BodyModel.ReachFor` |
| Limp bodies that `BodyModels` does not draw | `LimpBones` | One for each skeleton. See [bodies that fall](godot-ragdolls.md) |
| Sounds and effects | `CuePlayer`, with `BodyClipPart` and your own `ICuePart` | Plays the [cues](../content/cues.md) |
| Shots | `createProjectile` of `Show` | Without it no shot is seen |
| Shots whose [end a scene decides](../content/staged-blows.md) | `StagedProjectiles` | Makes a node by the id of what flies. Add it below a node that stands at the origin. For a burst where one strikes, listen for `StagedEnd` with `IsShot` |
| [Props of scenes](../content/props.md) | `SceneProps`, with what `AddStaging` gives | Add it as `StagedProjectiles`. Makes a node by the id of the prop. Give it the bones with `BodyModel.FindDrawnBone`, or a prop is at the middle or the shoulder of a body. For one that stands for a weapon, make the same node as for `makeHeld` of `BodyModels`, and give `BodyModel.FindHold` |
| Camera | `OrbitCamera3D` | `Follow` somebody. `ShotCamera` gives it the views of a scene, see [the camera](godot-scenes.md#the-camera), and `CameraShakes` shakes it |
| Fades and light of scenes | `SceneFade`, `WorldLight` | See [light and fade](godot-scenes.md#light-and-fade) |
| [Lamps of scenes](../content/lamps.md) | `SceneLamps`, with the `BodyModels` | Add it before the loading screen goes, since it prepares the first lamp in the first pictures. A lamp hangs on a prop only with `BodyModels.Props`. For bodies that the game draws itself, give it a function that finds the point of a target instead |
| [Scripts of scenes](../content/scene-bodies.md#a-script-of-the-game) | `SceneScripts`, with the `BodyModels` and a function | Puts code of the game on a body for as long as a scene says, see [a script on a body](godot-scenes.md#a-script-on-a-body) |
| [Sounds of scenes](../content/sounds.md) | `SceneSounds`, with the `BodyModels` and a function | The function gives a `SceneSound` for a name: the loaded stream, bus, volume, pitch, how it falls off with the distance, and whether it loops. It is asked each time a sound begins, so it can draw one of several files. Load those of `ScenesView.SoundNames` before. What only `play_sound` asks for goes to the `ICuePart` instead, with the `Volume` and `Pitch` of its `CueChannel`. For players of your own, use the `SoundsView` below it |
| [Levels of kinds of sounds](../content/sounds.md#levels-of-kinds) | `SceneAudioLevels`, with a function | The function gives the bus of a kind. While the node is in the tree, each such bus has one more effect, and its volume stays yours. Add the node once the buses are there |
| The pointer | `ScenePicker` | One answer for a frame: a body, another thing that is drawn, or the ground, and the ground behind it. `BodyPicker`, `DrawnPicker` and `GroundPicker` find one kind alone |
| A box to select several | `PressTracker`, `BodyPicker.FindInBox` | The first tells a drag from a click or a hold, the second finds the bodies in the box. The game draws the box |
| Points and rotations | `ToGodot`, `ToNumerics` | From the vectors and quaternions of ORE to those of Godot, and back |
| Bars over heads | `WorldHost.TryGetTop` | The point over a body, limp or not |
| A stick or keys | `StickDirection` | Gives the direction for `ore:steer` |
| A map | `MapGround`, `MapView` | See [a map](godot-maps.md) |
| Pause | `GamePause` | Each window takes a `Hold` and disposes of it |
| Slow motion and speed | `GameSpeed` | The slowest hold counts. Never set `Engine.TimeScale` yourself |
| Skipping a scene | `WorldHost.FastForward`, with a `SceneFastForward` | Takes many steps in a frame, so nothing is left out |
| Looking at a scene while it is made, and recording it | `ScenePreview` | Works from the command line, see [previewing and recording scenes](previewing-scenes.md) |
| Files of a save | `SaveFolder` | A crash leaves the save before it whole. If the last one is damaged later, `ReadPrevious` reads the one before |

- Call `Clear` of the pause and the speed when the game is left, since both outlive a scene.
- Sound keeps its pitch and length at any speed. To slow it too, set `AudioServer.PlaybackSpeedScale`.
- With `physics` in the world, give the same solid ground to `Show` and the pickers. Bodies then stand on it, and nobody is picked through a wall.

## Finding out what is wrong

| Question | Node |
|---|---|
| What do they think, see and want? | `DebugView`, with a layer for each subject. It draws paths, volumes, places and choices |
| Which part of a step takes the time? | `StepMonitors`, in the Monitors tab of the debugger, category `Ore Step` |
| Which frame was too long, and why? | `HitchReporter`, a line in the log for each frame over 25 ms |
| Did something throw unseen? | `LoggedExceptions`, which can end an automatic run with a failure |

Add them in debug builds. `StepMonitors` has to be there before the game runs, or the debugger does not know its names.

## What to hold and what to free

- **Keep the parts** as long as the scene, and dispose of them when it leaves the tree: the `CuePlayer` before the host is freed.
- **Hold what you make for a call of Godot until it is over,** such as an array for `AddSurfaceFromArrays`, a `NodePath` or an image, with `using` or a `GC.KeepAlive` after it, and pass its optional collections too. In a Release build the garbage collector can otherwise free it while the engine reads it ([issue 125198](https://github.com/godotengine/godot/issues/125198)).
- **Hold resources that are loaded again and again,** in a field or a `ResourcePreloader`. Godot can lose one whose only holder the garbage collector took.
- **Make a `StyleBox` or material once,** not in each frame.
- **To quit,** stop the sounds, free the running scene, call `Finalizers.RunBeforeQuitting` and then `SceneTree.Quit`. Without it Godot can crash at the end.
