# Steps beside the drawing

With `WorldHost.StepsWhileDrawing` a step runs on another thread while Godot draws the frame before its tick, and the tick shows it. A long step then makes a frame longer only by what is left of it when the drawing is over. It is off at first, and then a game need not follow the rules below.

## When it is worth it

- **Turn it on for large fights.** With 100 to 200 people who fight in the picture a frame became 12 to 15 % shorter: 18 instead of 21 ms with 100, and 39 instead of 45 ms with 200. The longest frames gained 10 to 14 % with 200 and almost nothing with 100.
- **Leave it off for small groups.** Their steps are short, so there is little to gain, and the rules still have to be kept.
- **Leave `BodyModels.AnimatesOnThreads` off with it.** Both use the same cores, and together a frame became 1 ms longer with 100 people and 4 to 7 ms with 200.

These are mean times on one desktop computer at 1920 x 1080 without a limit on the frame rate, drawn by its graphics card on a virtual display. A real window, a limited frame rate and other computers have not been measured, so try it in your own game.

## Trying it

Let the start of the game decide, so that both ways can be compared with the same build. This label also reads the world as the rules ask:

```csharp
public partial class PlaceLabel : Label
{
    public required WorldHost Host { get; init; }

    public required EntityId Who { get; init; }

    public override void _Ready() => Host.StepsWhileDrawing = OS.GetCmdlineUserArgs().Contains("--steps-while-drawing");

    public override void _Process(double delta)
    {
        if (Host.World is { } world && world.View.TryGetPlace(Who, out NavigationPlace place))
        {
            Text = $"{place.Position.X:0.0}";
        }
    }
}
```

1. Check your code against the rules below.
2. Play a debug build with `godot -- --steps-while-drawing` and look for the messages below.
3. Play the largest fight of the game in a release build, with and without the argument, from the same seed and with V-Sync off. Compare the mean and the longest frame, which a `HitchReporter` in the tree prints now and then.
4. Look at `WorldHost.LastDrawnStep`. It says how long the step took and how long the main thread waited for it. If `Waited` is nearly as long as `Taken`, something reads the world early in the drawing, or the drawing is short, and little is gained. It is zero when the tick took the step itself.

It can be switched at any time, also from a menu.

## The rules

| Rule | If it is broken | Instead | Who tells |
|---|---|---|---|
| Keep the `World`, never its `View` | The main thread reads a world that is half changed | Take `World.View` each time, which waits until the step has ended | ORE, in a debug build: an exception where the view is read |
| Rules, and functions that the game gives to the world, touch no node | A debug build refuses the change and reads a zero, and a release build changes the node in the middle of the drawing | Let the rule change a state or raise an event, and change the node when it is shown | Godot, in a debug build: an error with the function and the rule |
| They share no list or cache with the main thread | Wrong values or a crash, now and then | Ask the world for something before the main thread uses the list, or give each thread its own | Nobody |
| The logger of the world may be called from that thread | Lines are mixed or lost | Use a logger for several threads, as those of `Microsoft.Extensions.Logging` are | Nobody |
| The ground and the navigator belong to the step | A ray misses a door or a platform that moves | Ask the world for something, such as its `Tick`, before `GroundPicker`. `ScenePicker` waits by itself | Nobody |

ORE notices a kept view when it is asked whether somebody exists, for a state or for a value, which most questions begin with. It is noticed only if a step runs at that moment, so play for some minutes. ORE has to be built in debug too, as it is by a project reference.

## What else changes

- **An order lands one step later** if it is given after the step has begun, as from `_Input` and from `_PhysicsProcess` before the host. One given in `_Process` lands as before.
- **The tick takes the step itself** in a pause, in a fast-forward, from the second tick of a frame on, and while no window is drawn.
- **`HitchReporter`** counts the bytes of the main thread alone.
