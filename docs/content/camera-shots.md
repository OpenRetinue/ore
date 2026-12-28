# Camera shots

A shot is a place from which a [scene](scenes.md) shows something. Write shots in the folder `shots`, which is optional, and show them with the step `look`.

`shots/hall.json`

```json
[
  { "id": "door_view", "from": [0, 3, 8], "look": [0, 1, 0] },
  { "id": "table_view", "from": [4, 2, 4], "look": [2, 1, 0], "fieldOfView": 40 }
]
```

`scenes/hall.json`

```json
[
  { "id": "show_hall", "roles": { "activator": {} }, "takesCamera": "activator",
    "cameraReturns": { "seconds": 1, "easing": "inOut" },
    "steps": [
      { "look": "door_view", "seconds": 0 },
      { "look": "table_view", "flight": { "seconds": 2, "easing": "inOut" } }
    ] }
]
```

The camera cuts to the door, flies to the table in 2 seconds, and returns to the player in one.

## Fields

| Shot | Type | Default | Meaning |
|---|---|---|---|
| `id` | id | required | Its name. No role and no thing of a level has it. |
| `from` | `[x, y, z]` | required | Where the camera is. |
| `look` | `[x, y, z]` | required | The point it looks at, not the same as `from`. |
| `fieldOfView` | 1 to 179 | that of the player | How wide it sees from side to side, in degrees. |
| `roll` | -180 to 180 | 0 | How far the camera leans, in degrees. Above 0 it leans to its right. |
| `focus` | [focus](#focus) | everything is sharp | What is sharp, while the rest is soft. |

| Step `look` | Type | Default | Meaning |
|---|---|---|---|
| `look` | shot, role, thing, `[x, y, z]`, a [place that goes along](#places-that-go-along) or one that is [found once](#places-that-are-found-once) | required | What to show. The scene needs `takesCamera`. |
| `seconds` | number | the time of the `flight` | After how long the next step follows. At 0 it follows at once. Without `flight` it is required. |
| `from` | the same, but no shot | the side from which the player looks | Where the camera is. Not with a shot. |
| `fieldOfView` | 1 to 179 | that of the shot, or of the player | As in a shot. |
| `roll` | -180 to 180 | 0 | As in a shot. Only with `from`. |
| `focus` | focus | that of the shot, or everything is sharp | As in a shot. |
| `flight` | flight | a cut | How the camera gets there. |

| Flight | Type | Default | Meaning |
|---|---|---|---|
| `seconds` | number, above 0 | required | How long it takes. |
| `easing` | `linear`, `in`, `out` or `inOut` | `linear` | Where it is slow: nowhere, at the start, at the end, or at both. With an `at` in `through` it says only where the camera begins or ends at rest. |
| `through` | list of points | none | What it passes on the way, on one smooth curve. |
| `start` | shot, or a point with `from` and `look` | where the camera is | Where it begins, after a cut to there. |
| `zoom` | zoom | along with the movement | When `fieldOfView` changes. |

| Point of `through` | Type | Default | Meaning |
|---|---|---|---|
| `shot` | shot | none | The shot that it passes. A shot without `at` can be written as its name alone. |
| `from`, `look` | as in a step, but no place that is found once | none | The same written in place. Both, and without `shot`. |
| `fieldOfView`, `roll` | as in a step | as in a step | Only with `from` and `look`. |
| `at` | above 0, below 1 | by the length of the way | After which share of the time the camera is there. It rises from point to point. Points without it share the time between their neighbours. |

A `start` that is written in place has the same fields, with `focus` and without `at`.

| Zoom | Type | Default | Meaning |
|---|---|---|---|
| `after` | number | 0 | How many seconds after the flight it begins. |
| `seconds` | number, above 0 | required | How long it takes. It ends with the flight at the latest. |
| `easing` | as in a flight | `linear` | Where it is slow. |

With a `zoom`, the `fieldOfView` of the points of `through` does not count.

`cameraReturns` of a scene, and the step `cameraReturns`, take a flight without `through` and `start`. The step can have `seconds` of 0 for a cut.

## Focus

```json
{ "look": "table_view", "focus": { "on": "captain", "blur": 0.6 }, "seconds": 3 },
{ "look": "table_view", "focus": { "on": "guard", "blur": 0.6 }, "flight": { "seconds": 1, "easing": "inOut" } }
```

The captain is sharp, and then the focus goes over to the guard.

| Focus | Type | Default | Meaning |
|---|---|---|---|
| `on` | role, thing, `[x, y, z]` or a [place that goes along](#places-that-go-along) | none | What is sharp. The focus stays on somebody who moves. |
| `meters` | number, above 0 | none | In place of `on`: how far from the camera all is sharp. |
| `blur` | 0 to 1 | 0.5 | How soft what lies far behind the focus is. What is near the camera gets softer than that. |

- A flight moves the focus to that of its end, with its `easing`. If one end has none, the blur comes or goes on the way. The focus of a shot in `through` does not count.
- A name in the focus of a shot is one of the scene, or of the timeline, that shows it.

## Places that go along

```json
{ "look": { "of": "captain", "forward": 2 }, "from": { "of": "captain", "forward": -3, "right": 1, "up": 0.5 }, "seconds": 4 },
{ "look": { "of": "captain", "forward": 2 }, "from": { "of": "captain", "forward": -3, "right": -1, "up": 1.5 }, "flight": { "seconds": 3 } }
```

The camera follows the captain, and changes sides while they walk.

- `{ "of": "captain", "forward": -3, "right": 1, "up": 0.5 }` is so many metres from the point at which the camera sees them, by the way they face. Below 0 it is behind them, to their left or below. One of the three is enough.
- When they turn, such a place goes round them softly, and is there after about two seconds. A step without `flight` begins at the right place at once.
- A flight goes on a straight line, so from behind somebody to before them give it a point at their side in `through`.
- `{ "of": "captain", "bone": "hand-r" }` is a part of the body, by the name of the bone in the model. If the model has no such bone, it is the body.
- A `gaze`, a `reachFor`, a `lamp`, an `audio` and a `script` take a place [between two](props.md#places-on-a-body) that goes along with both. For a camera it is [found once](#places-that-are-found-once), and only between two names.

## Places that are found once

```json
{ "look": "captain", "from": { "before": "captain", "meters": 2 }, "seconds": 3 }
```

They are found as the step begins. `through`, `start` and `focus` take none of them.

- `{ "before": "captain", "meters": 2 }` and `{ "between": ["captain", "guard"], "share": 0.5 }` are as in [commands](commands.md#places-before-somebody-or-between-two), at the height at which the camera sees the first of them.
- `{ "of": "captain", "when": "hit" }` is where somebody was at a moment of a [timeline](timelines.md#where-somebody-was).

## How the camera behaves

- It stays where it is until the next `look`, a step `cameraReturns` or the end of the scene.
- A zoom is a flight to the same place with another `fieldOfView`.
- A flight that begins during another starts where the camera is then.
- If somebody whom the camera shows, follows or has in focus is gone, it stays as it was.
- If what a flight starts from never was there, it is a cut. A point of `through` that never was there is passed over.
- After a load a flight goes on where it was, but the way back to the player is a cut.
- Shots do not depend on a region being there.
- In a shot straight down, the top of the picture is toward +Z, and straight up toward -Z.
- The command [`shake_camera`](command-list.md#sounds-and-shakes) shakes shots too.
