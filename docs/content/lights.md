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

What a light leaves out is as in the usual light. No number is below 0.

The game chooses the usual light, such as that of a cave, in [its code](../programming/godot-scenes.md#light-and-fade).

## How they behave

- The scene needs `takesCamera`, and the group of that role sees them. Without a `look` the view stays with the player.
- They stay until the next `fade` or `light`, a step `cameraReturns` or the end of the scene.
- One that begins during another starts from what is seen then.
- A fog with `density` and one with `end` cannot be blended: the first has gone at half of the time, and then the other comes. From no fog to either, and between two of the same kind, it changes evenly.
- What is left of a fade at the end goes within half a second, also after a skip or when the scene is broken off. A scene that begins right after with a fade goes on from it.
- The light goes back with the camera, over the seconds of `cameraReturns` or at once. If it should stay, set a [fact](facts.md) in `afterwards`, by which the game chooses the usual light.
- Subtitles, menus and the rest of the screen lie over a fade, and sound goes on.
