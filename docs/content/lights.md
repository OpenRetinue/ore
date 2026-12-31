# Fade and light

A [scene](scenes.md) can lay a colour over the picture and change the light, at once or over some seconds. Both are steps, and entries of a [timeline](timelines.md). Write lights in the folder `lights`, which is optional.

`lights/outside.json`

```json
[
  { "id": "dusk", "exposure": 0.9,
    "sun": { "from": [-6, 1, 2], "color": "#ff9a5c", "strength": 0.6 },
    "ambient": { "color": "#5a6a9c", "strength": 0.3 },
    "background": { "color": "#2a2438" },
    "fog": { "color": "#6b5a70", "density": 0.01 } }
]
```

`timelines/evening.json`

```json
[
  { "id": "evening", "seconds": 12, "entries": [
    { "time": 0, "fade": { "to": "black", "seconds": 0 } },
    { "time": 0, "fade": { "to": "picture", "seconds": 1.5, "easing": "out" } },
    { "time": 5, "light": { "to": "dusk", "seconds": 4, "easing": "inOut" } },
    { "effectTime": 12, "fade": { "to": "black", "seconds": 1 } }
  ] }
]
```

The picture comes out of black, turns to dusk from second 5 to 9, and is black again at second 12.

## Fields

| Step | Type | Default | Meaning |
|---|---|---|---|
| `fade` | change | none | Lays a colour over the picture. |
| `light` | change | none | Changes the light. |
| `seconds` | number | the time of the change | Beside `fade` or `light`: after how long the next step follows. At 0 it follows at once. |

| Change | Type | Default | Meaning |
|---|---|---|---|
| `to` | see below | required | What it goes to. |
| `seconds` | number, 0 or more | required | How long it takes. 0 is a cut. |
| `easing` | `linear`, `in`, `out` or `inOut` | `linear` | Where it is slow, as in a [flight](camera-shots.md#fields). |

- A `fade` goes to a colour, or to `picture`, which takes it away.
- A `light` goes to the id of a light, or to `usual`, the light without a scene.
- A colour is `black`, `white` or `#rrggbb`.

| Light | Type | Meaning |
|---|---|---|
| `id` | id | Its name, required and not `usual`. |
| `sun` | `from`, `color`, `strength` | The light from one side. `from` is the direction from which it shines, such as `[0, 1, 0]` for straight above. It [turns with the scene](scene-actors.md#a-scene-that-is-played-elsewhere), and the usual light does not. |
| `ambient` | `color`, `strength` | The light from all sides. |
| `background` | `color`, `strength` | What is seen behind everything. A sky keeps its colours and has only `strength`. |
| `fog` | `color` and either `density`, or `begin` and `end` | The fog. A `density` of 0.01 is a haze, and 0.1 hides what is 30 metres away. With `end` it begins `begin` metres from the camera, or at the camera without it, and hides everything from `end` on. |
| `exposure` | number | How bright the whole picture is. 1 is as it is. |
| `hours` | list of `at` and `light` | In place of all else: [a light by the hour](#light-by-the-hour). |

What a light leaves out is as in the usual light. No number is below 0.

The game chooses the usual light, such as that of a cave, in [its code](../programming/godot-scenes.md#light-and-fade).

## Light by the hour

A light with `hours` goes through other lights in a day. The game chooses it as the usual light and says which hour it is, such as that of the [clock](clock.md).

`lights/outside.json`

```json
[
  { "id": "dawn", "sun": { "from": [6, 1, 2], "strength": 0 }, "ambient": { "color": "#5a6a9c", "strength": 0.2 } },
  { "id": "morning", "sun": { "from": [6, 2, 2], "color": "#ff9a5c", "strength": 0.6 }, "ambient": { "color": "#8a8ab0", "strength": 0.3 } },
  { "id": "noon", "sun": { "from": [0, 6, 3], "color": "white", "strength": 1.2 }, "ambient": { "color": "#c8d8ff", "strength": 0.5 } },
  { "id": "evening", "sun": { "from": [-6, 2, 2], "color": "#ff9a5c", "strength": 0.6 }, "ambient": { "color": "#8a8ab0", "strength": 0.3 } },
  { "id": "dusk", "sun": { "from": [-6, 1, 2], "strength": 0 }, "ambient": { "color": "#5a6a9c", "strength": 0.2 } },
  { "id": "outside", "hours": [
    { "at": 6, "light": "dawn" },
    { "at": 7, "light": "morning" },
    { "at": 12, "light": "noon" },
    { "at": 19, "light": "evening" },
    { "at": 20, "light": "dusk" }
  ] }
]
```

The sun rises at 6, is strongest at 12 and is gone at 20. From then until 6 only the light from all sides is left.

| Entry of `hours` | Type | Meaning |
|---|---|---|
| `at` | number from 0 to below 24, required | The hour, with a fraction: 6.5 is half past six. Each is later than the one before. |
| `light` | id of a light without `hours`, required | The light at that hour. |

- Between two entries the light changes evenly, also from the last one across midnight to the first. To keep it the same for a while, name one light at both ends. A single entry holds all day.
- **The sun** goes along an arc, the shorter way, and overhead between two opposite sides. So it stays above the ground between two directions that are above it. For a longer way, put an entry in between.
- **A strength of 0** has no colour of its own. On the way to or from it the colour is that of the other light.
- **Below the horizon** the sun keeps its strength and shines from below. Let its `strength` be 0 by the time it sets.
- **At night** the same light can be the moon. Let it change sides while its strength is 0, by two entries close together: with a light `moon`, the example has also `moon` at 1, `dusk` at 5.9 and `dawn` at 20.1. The moon then comes up where the sun does.
- **When the hour jumps**, such as after sleeping, the light goes from what is seen to that of the new hour in 2 seconds, or as long as the game says, and shows nothing of the hours between. A jump is more than 0.1 hours from one picture to the next.
- While the hour stands still, so does the light. Without an hour the light is what the game has made.
- A scene cannot go to a light with `hours`. It lays its own light over it, and `usual` goes back to what the hour then gives.

## How they behave

- The scene needs `takesCamera`, and the group of that role sees them. Without a `look` the view stays with the player.
- They stay until the next `fade` or `light`, a step `cameraReturns` or the end of the scene.
- One that begins during another starts from what is seen then.
- A fog with `density` and one with `end` cannot be blended: the first has gone at half of the time, and then the other comes. From no fog to either, and between two of the same kind, it changes evenly.
- What is left of a fade at the end goes within half a second, also after a skip or when the scene is broken off. A scene that begins right after with a fade goes on from it.
- The light goes back with the camera, over the seconds of `cameraReturns` or at once. If it should stay, set a [fact](facts.md) in `afterwards`, by which the game chooses the usual light.
- Subtitles, menus and the rest of the screen lie over a fade, and sound goes on.
