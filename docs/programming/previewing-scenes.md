# Previewing and recording scenes

With `ScenePreview` a [scene](../content/scenes.md) is played from the command line: from any second on and again with each change of its files, by hand in its window, by orders from a terminal or a program, as chosen seconds in one picture, as a film, or as a list of what happens. It works in a project folder and needs the .NET build of Godot. A game that is started without `--play` is not changed by it.

## What a game has to do

1. **Bear a second `_Ready`.** After a change of the content the preview calls `ReloadCurrentScene`, so the main scene of the game starts again in the same process. A game can spare itself [the load](#restart). What outlives a scene is then there already: call `InputMap.AddAction` only without `InputMap.HasAction`, and undo in `_ExitTree` what was done to the root, to static events and to `Engine`.
2. **Stay open on a fault.** When the content does not load, write the fault to the log with `GD.PushError` and return, without `Quit`. The preview shows it and waits for the next change. A look, a film and a list end by themselves.

Then add two calls. The first comes before anything is loaded, so that faults of the load are found too:

```csharp
_preview = ScenePreview.TryStart(GetTree());
```

It gives null without `--play`. If content lies outside of the project folder too, name those folders, so that the preview watches them: `ScenePreview.TryStart(GetTree(), ["../films"])`. A path that is not absolute counts from the project folder. The second comes after the world is shown:

```csharp
_preview?.Play(new ScenePreviewOptions(_host, scenes)
{
    Activator = hero,
    Talks = talks,
    Entities = entities,
    IsReady = _ => !isLoading(),
    Prepare = (_, _) => _hud.Visible = false,
    Restart = Restart,
});
```

| Option | What it is for |
|---|---|
| `Activator` | Who sets the scene off |
| `Talks` | The talks of the player, which go on by themselves. The first open answer is taken |
| `IsReady` | The scene begins once this is true. Leave it false while anything loads |
| `Prepare` | Gets the world and the name of the scene before it begins. Hide the HUD here and put everybody where the scene needs them |
| `Restart` | Begins the scene anew without a new load, see [Restart](#restart) |
| `Describe` | Says what somebody does, for the lines below a picture. Without it they name the steps that run |
| `Models` | The `BodyModels` of the game, for the steps in the list |
| `Entities` | Names somebody in the list by kind, who has neither a role nor a name in the level |

If the level is in [regions](godot-loading.md#large-levels), set `RegionLoader.JoinsAfterUpdates` when `_preview` is not null. Otherwise a region joins as soon as its load has ended, which differs from run to run, and so does what happens after it.

## Restart

Without `Restart`, all is loaded again for each change and for each second that lies before the one shown. With it the game keeps what has not changed, such as models, regions and converted content:

```csharp
private bool Restart(ContentChanges changes)
{
    if (Take?.Invoke(changes) is not { } taken)
    {
        return false;
    }
    Begin(taken.World, taken.Hero);
    return true;
}
```

Here `Take` reads the changed files and makes a new world, and `Begin` shows it and calls `Play`, as at the start. `ContentChanges` has the whole paths of the files that were `Changed`, `Added` and `Removed` since the game took them last. It is empty for an earlier second and mostly for `play`, where only a fresh world is needed.

| What the function does | What comes of it |
|---|---|
| Shows a new world, calls `Play` and returns true | The scene begins in it |
| Returns false | The scene of the game is loaded again |
| Throws, or writes an error to the log and returns true without `Play` | A fault. The world before stays in the picture with the fault over it, and the function is asked again after the next change, with all files that differ by then |
| The same after it has shown the new world | A fault too. All is loaded after the next change |

So read and check all content before the first part of the old world is taken away. The changed files may also be scripts, scenes and shaders of Godot (`.gd`, `.tscn`, `.gdshader`, `.gdshaderinc`), in the project and in the folders given to `TryStart`. Godot keeps the old ones in its cache, also through `ReloadCurrentScene`, so the function is where a game exchanges them. The function gets them again until it has begun the scene. Without `Restart`, a change of such a file does nothing.

The world before takes no step while the function runs. It can be called at any moment of a scene, also while a region loads.

`WorldHost.Show` removes the nodes of the world before, and the preview lets go of it. The game has to do the rest, as when it loads a save: give the new world to its `RegionLoader`, end its pauses, holds of the speed and open talks, dispose of what listens to the old world, and take back its handlers if it makes a new `WorldHost`. What is forgotten there adds up with each restart.

## Preview

```sh
godot --path game -- --play road --from 12 --to 20
```

What comes before second 12 is played without pictures, and the last 2 seconds of it are drawn under a black cover, so that clips, effects and the camera are under way. At second 20 the picture stands still. When a `.json` or `.yarn` file changes in the project or in a folder given to `TryStart`, the scene begins again at second 12 with the new content, or [where somebody has gone by hand](#keys). With [`Restart`](#restart), `.gd`, `.tscn`, `.gdshader` and `.gdshaderinc` files count too.

Second 0 is the first step of the scene, after its [actors](../content/scene-actors.md#actors-of-a-scene) are made and its stage is empty.

## Keys

A preview that stays open has a strip at the bottom of its window with the second of the scene, what it does, its speed and the loop. The second is that of the picture that [`picture`](#orders) would write for it. In pictures, sheets, looks and films there is neither the strip nor the list of the keys.

| Key | What it does |
|---|---|
| Space | Pauses and goes on. At the end it begins again at `--from` |
| `.` `,` | One picture on or back, which is one step of the world, and pauses |
| Right, Left | 5 s on or back, with Shift 1 s |
| `[` `]` | Half or twice the speed, down to a quarter. Backspace gives the full one |
| `l` | Sets the first end of a loop, then the second, then ends the loop |
| Shift+L | Loops from `--from` to `--to`, or what the last `play` showed, and ends that |
| `f` | A free camera at the place of the one of the scene, and back to that |
| Right mouse button | While it is held, the mouse turns the free camera, W A S D move it, E and Q lift and lower it, with Shift faster, and the wheel sets how fast |
| `?` | Shows and hides the list of the keys |

- What lies back begins the scene anew, so with [`Restart`](#restart) one picture back and each round of a loop come much sooner.
- At half speed all that happens is the same, also where the scene has slow motion of its own. Sounds keep their length.
- The free camera stays while the scene goes on.
- After a change of a file the scene comes back to the second that was looked at, paused if it was, with the same speed, loop and free camera. If no key has sent it to a second, it begins at `--from` again.
- An order is done at full speed with the camera of the scene, and until its answer the keys for the time and the camera do nothing. Then the scene stands still at the last second of the order. The speed and the loop hold again once it goes on by hand.

These keys do not reach `_Input`, `_UnhandledInput` or a control of the game. A game that asks `Input` itself, such as with `Input.IsActionPressed`, still sees them.

## Orders

With `--orders` the preview reads from the standard input what to do, one order in each line. It loads the scene, stands still before its beginning and waits, or first plays from `--from` to `--to` if one of them is given, until the first order comes.

| Order | What it does |
|---|---|
| `play` | Begins anew with the files as they are now, and stands still before the scene begins, once all is loaded |
| `play 3 5.5` | Plays from second 3 to 5.5 and stands still there. Without the second number it plays to the end of the scene |
| `picture 4.3 arm.png` | Writes the picture of that second in full size |
| `sheet 3 5.5 0.1 arm.png` | Writes a picture for every 0.1 s into one, as a [look](#look) does |
| `quit` | Ends the game |

The file is the rest of the line. Orders are done one after the other. Each gets one line on the output, `ANSWER` and an object in JSON:

```text
ANSWER {"order":"picture 4.3 /tmp/arm.png","ok":true,"from":4.3,"to":4.3,"pictures":1,"file":"/tmp/arm.png","faults":[]}
ANSWER {"order":"play","ok":false,"faults":["scenes/road.json(12,5): there is no clip 'wave'"]}
```

| Field | Meaning |
|---|---|
| `ok` | Whether there are no faults |
| `from`, `to` | The first and the last second that were shown |
| `pictures`, `file` | How many pictures there are in the file, only if it was written |
| `lateScripts` | [Scripts](godot-scenes.md#a-script-on-a-body) that began after a jump in time and not at their own beginning, so one that remembers what was before looks different |
| `faults` | Those since the answer before |

A second that is still to come goes on from where the scene is, and an earlier one begins the scene anew. An order always counts with the files as they were when it came, and one that is at work when a file changes begins again. While the content does not load, each order gets the fault as its answer.

`--fixed-fps` is not needed for exact seconds. With it, pictures are made as fast as the machine can, but `play` does not keep to the clock. So give it to a preview that nobody watches:

```sh
mkfifo orders
xvfb-run -a godot --path game --audio-driver Dummy --fixed-fps 60 -- --play road --orders 0<>orders > preview.log 2>&1 &
echo "sheet 3 5.5 0.1 /tmp/arm.png" > orders
grep ^ANSWER preview.log
```

`0<>` keeps the pipe open between two orders. If the standard input ends, the preview stays open and takes no more orders. With `--headless` there is only `play`.

## Look

```sh
godot --path game --audio-driver Dummy --fixed-fps 60 -- --play road --look look.png --every 1
godot --path game --audio-driver Dummy --fixed-fps 60 -- --play road --look look.png --seconds 1,3.8,4,4.2
```

`look.png` has small pictures side by side. Below each stand its second and what everybody with a role does, with the place of the step in the scene, such as `steps[2]`, or for an entry of a [timeline](../content/timelines.md) its file and line, such as `timelines/ambush.json(4)`. An entry with `effectTime` stands there once it has begun. The same lines go to the output. Give `--fixed-fps` the steps per second of the world, so that no second falls between two pictures.

## Record

```sh
godot --path game --write-movie /tmp/road.avi --fixed-fps 60 -- --play road --from 12 --to 20
```

Godot's movie maker writes the film, with sound, however long a picture takes. It begins with the start of the game, so the last line of the output is an `ffmpeg` command that cuts the film to the seconds that were asked for:

```text
CUT ffmpeg -ss 2.9 -i "/tmp/road.avi" -t 8 -c copy "/tmp/road-cut.avi"
```

The film has the size that the project settings give the window, and `--resolution` only scales the picture to that. For films of another size, set it for the feature tag `movie`, either in `project.godot` for everybody or in a file `override.cfg` beside it for yourself. The game itself keeps its size.

```ini
[display]
window/size/viewport_width.movie=1920
window/size/viewport_height.movie=1080
```

With a name that ends in `.png` the movie maker writes one picture for each frame and a `.wav`. The pictures from before the first second are deleted while it records, one or two after the last second stay, and the command makes an `.mp4` of the rest. That of an `.ogv` makes an `.mp4` too.

## List

A film has a list beside it, here `/tmp/road.jsonl`. `--list` writes one with a look, or alone and without a screen:

```sh
godot --path game --headless --fixed-fps 60 -- --play road --list road.jsonl
```

Each line is an event:

```text
{"second":13.25,"film":1.25,"what":"hit","who":"captain","by":"raider_1","with":"piercing","at":[8.9,0.05,12]}
```

| Field | Meaning |
|---|---|
| `second` | Of the scene, which is time of the world |
| `film` | Of the cut film, only with one. In slow motion it runs ahead of `second` |
| `what` | `cast`, `shot`, `hit`, `harm`, `miss`, `blocked`, `deflected`, `bounced`, `rest` (a [prop](../content/props.md#a-prop-that-falls-as-a-body) lies still), `fall`, `death`, `sound` (also when one [with a name](../content/sounds.md) begins) or `step` |
| `who` | Whom it happens to, and who casts or shoots: the role, else the name in the level, else the kind |
| `by` | Who did it |
| `with` | The ability, the kind of damage or the sound |
| `at` | Where, in metres |

A `step` is a foot that comes down, and needs [`stepsAt`](../content/bodies.md) in the clip and a body that is drawn. So a list without a screen has none, and one beside a look lacks those of the seconds that it skips.

## Arguments

They stand after `--`. A path that is not absolute counts from the project folder.

| Argument | Meaning | Default |
|---|---|---|
| `--play` | The scene | |
| `--from`, `--to` | The first and the last second, counted from the beginning of the scene | 0, the end of the scene |
| `--lead` | Seconds before the first one that are drawn unseen | 2 |
| `--origin` | Where the scene is [played](../content/scene-actors.md#a-scene-that-is-played-elsewhere): `x,y,z,facing` or the name of a thing | where it was written |
| `--orders` | Reads [orders](#orders) from the standard input. It has no value | |
| `--idle-timeout` | Seconds without use after which a preview that stays open ends, with exit code 0 and a line `SCENE IDLE`. An order, a key, the mouse, a change of a file and a scene that plays count as use, but not a loop | never |
| `--look` | A `.png` file for the pictures | |
| `--every` | Seconds between two pictures | 1 |
| `--seconds` | The seconds of the pictures, in place of `--from`, `--to` and `--every` | |
| `--columns` | Pictures side by side | 4 |
| `--list` | A file for the list | |

## Faults

Each fault is one line, and any error in the log of Godot counts as one:

```text
SCENE FAULT road at 4.20 s: broken off: the captain is gone
SCENE FAILED road 0.00-4.20 s, 5 pictures, /tmp/look.png
```

A run without a fault ends with `SCENE OK`. A look, a film and a list end with exit code 0 if there was no fault, 1 if there was one and 2 for a wrong argument.
