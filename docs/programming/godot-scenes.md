# Scenes in Godot

These parts show what a [scene](../content/scenes.md) says of the camera, the light and the bodies.

## The camera

`ScenesView` finds what the [shots](../content/camera-shots.md) of a scene show, `ShotCamera` makes one view of it, and `OrbitCamera3D.Shot` shows that. Do all three in each frame.

- **`positionOf`** of `ScenesView` gives where the last step of the world has somebody, with the height at which a camera sees them. Take it from `WorldView.TryGetPlace` and not from the node: what lies between two steps is found by `ScenesView`.
- **`bonePositionOf`** is `BodyModel.FindBone`, which gives a bone as it is drawn.
- **`fraction`** of `FindShots` says how far the frame is between two steps. Keep a `FrameFraction` and give what its `Follow` returns, or a camera that goes along with somebody jumps from step to step.
- **The focus** is drawn with a `CameraAttributesPractical`, which the camera has only while something is blurred. It takes over the exposure of the attributes that the camera or the world has. Those of the camera are back afterwards.
- **What it needs:** the renderer Forward+ or Mobile, and a viewport without a transparent background. Elsewhere everything is sharp. How fine the blur is, the project setting `rendering/camera/depth_of_field/depth_of_field_bokeh_quality` says.

## Light and fade

`SceneFade` draws the fades of [scenes](../content/lights.md), and `WorldLight` writes their light, and the usual one, to the sun and the environment of the game. Without them a scene goes on and neither is seen.

```csharp
AddChild(new SceneFade(_host, scenes, findParty));
AddChild(new WorldLight(_host, scenes, findParty) { Sun = sun, Environment = environment, Usual = world => isInCave(world) ? cave : outside, Hour = findHour });
```

- `scenes` is the `ScenesView` of the game, and `findParty` finds whose camera the picture is that of.
- **The usual light** is what `Usual` gives: the id of a light of the content, or null for what the game has made itself. When the answer changes, the light goes over in 2 seconds, or in `usualSeconds`. It is asked for in each frame.
- **The hour** for a [light by the hour](../content/lights.md#light-by-the-hour) is what `Hour` gives, a `Func<World, double?>`: from 0 to below 24, or null for none, in which case such a light is what the game has made. With the [clock](world.md#the-hour-and-the-day) of the engine that is `world => clock.Read(world.View).Hour`. It can also come from the game itself, and be a fixed number while the party is in a certain area. It is asked for in each frame and needs no event when it changes.
- **After a jump of the hour**, by more than 0.1 from one frame to the next, the light goes over in `usualSeconds` too. With 0 it is a cut. To hide it, let the hour jump while the picture is black, and wait that long before it comes back.
- **A sky that follows the sun**, such as a `ProceduralSkyMaterial`, is worked out anew while the sun changes, so in each frame while the hour runs. If that takes too long, set the `ProcessMode` of the `Sky` to `Realtime` and its `RadianceSize` to `Size256`.
- **What a light can change** is read in the first frame, and given back when the node leaves the tree. Do not change it in code meanwhile. Shadows, tone mapping and the kind of background stay as the game sets them.
- **Fog** is switched on from the first frame, at a density of 0, if a light of the content has some, since Godot then compiles its shaders anew. If lights have the other kind of fog than the game, the first picture has that kind, also at a density of 0. So add the node before the loading screen goes.
- **The ambient colour** counts only as far as `AmbientLightSkyContribution` is below 1 or there is no sky.
- **The fade** lies over the world and below the screen of the game, since its `Layer` is -1. Hide the HUD while a scene plays, or its bars and names lie over black.
- **Sound** goes on. To let it go along, set the volume of a bus by `SceneFade.Strength`.

## A script on a body

A [`script`](../content/scene-bodies.md#a-script-of-the-game) of a scene is a [`SkeletonModifier3D`](https://docs.godotengine.org/en/stable/classes/class_skeletonmodifier3d.html) of the game, in C# or in GDScript. `SceneScripts` hangs it under the skeleton, sets its `influence` to the weight, and frees it.

```csharp
AddChild(new SceneScripts(host, scenes, models, (name, body) => name switch
{
    "sink" => new Sink { Body = body },
    _ => null,
}));
```

```csharp
public sealed partial class Sink : SkeletonModifier3D
{
    public required ScriptedBody Body { get; init; }

    public override void _ProcessModificationWithDelta(double delta)
    {
        Skeleton3D skeleton = GetSkeleton();
        int hips = skeleton.FindBone("hips");
        float depth = Body.Steps[^1].Parameters["depth"].AsSingle() * Math.Min(Body.Seconds, 1);
        skeleton.SetBonePosePosition(hips, skeleton.GetBonePosePosition(hips) + (Vector3.Down * depth));
    }
}
```

The same in GDScript, which the function makes with `GD.Load<GDScript>(path).New()` and gives its `body` with `Set("body", body)`:

```gdscript
extends SkeletonModifier3D

var body


func _process_modification_with_delta(_delta: float) -> void:
	var skeleton := get_skeleton()
	var hips := skeleton.find_bone("hips")
	var depth: float = body.Steps[-1].Parameters["depth"] * minf(body.Seconds, 1.0)
	skeleton.set_bone_pose_position(hips, skeleton.get_bone_pose_position(hips) + Vector3.DOWN * depth)
```

A script that needs nothing of the scene leaves `body` out. What it can ask:

| `ScriptedBody` | Meaning |
|---|---|
| `Seconds` | Since the script began, in the time of the scene. It runs on from picture to picture, slower in slow motion, and stands still in a pause. Take the difference to the last picture in place of `delta` |
| `Steps` | The steps with its name, the oldest first and at most 16: `Number`, `SecondsAgo`, `Seconds`, `Weight`, `Parameters` |
| `FindPlace(name)` | A place of the last step that names it, in the world, or null |
| `Velocity`, `IsPushed` | How the person walks, and whether a push or a fall moves them |
| `Clip`, `ClipSeconds` | The clip that content has them play, as by `animate`, and how far it is. The clips for standing and walking are not told |

- **A number** of `parameters` is always a float, also `3`. Where a whole number is needed, write `int(...)` in GDScript or `AsInt32()` in C#.
- **Something new:** keep the last `Number` that the script has seen. After a load the node is a new one, and finds all steps in `Steps`, with how long ago each began.
- **It rests,** with `active` off, while the body is limp or too small on the screen for a gaze. Then it goes on with what it remembers. For a body that is made anew the function is asked again.
- **The order** is clip, `strafe`, script, gaze, hands. `BodyModel.FindBone`, props, lamps and cameras at a bone see what the script leaves.
- **A prop that moves by itself** is where `FindPlace` says in the same picture. What hangs on a bone that a script moves, on this body or on another, is there one picture late, since props are placed before the skeletons run. For a bone of its own body, let the script read the bone.
- **Bodies that the game draws itself:** in place of the models give two functions. The first finds the point of a target, as for `SceneLamps`. The second gives for a person the child of the skeleton after which the script runs, or the skeleton for one that runs last, or null while the script rests, such as for a limp body. `body` tells the same as with the models. For something other than a skeleton, use the `ScriptsView` below it.
- **An error** in the script stops it for that picture, and what it has set until then stays set. All else goes on, and the script runs again in the next picture. Godot logs the error each time, about 1 kB, and nothing else tells of it, so let a script that can fail count at its end how often it got there.
- **Threads:** with `BodyModels.AnimatesOnThreads` a script runs on a thread of Godot, and then touches only its skeleton and `body`.
- **Names in use:** `ScenesView.Scripts` gives what the content says, so that the game can check it when it starts.

ORE never loads code that content names: the function of the game decides what a name stands for. Do not make a path of a name that comes from content of others, since a script of Godot can do on the computer whatever the game can.
