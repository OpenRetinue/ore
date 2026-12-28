# Gaze, hands and scripts in a scene

Steps of a [scene](scenes.md) that change the pose of those who have a role in it.

## Who looks at whom

```json
{ "timeline": { "seconds": 8, "entries": [
  { "time": 0, "command": "walk", "who": "raider", "to": [6, 0, 0], "speed": 1.5 },
  { "time": 0.5, "gaze": { "who": ["captain", "guard", "cook"], "at": "raider" } },
  { "time": 4, "gaze": { "who": "guard" } }
] } }
```

The raider walks past, and the eyes of the other three follow. At second 4 the guard lets go, and the captain and the cook look on.

| `gaze` | Type | Default | Meaning |
|---|---|---|---|
| `who` | role, or a list of them | required | Who looks. The scene holds them, from the start or by `hold`. |
| `at` | role, thing, prop, `[x, y, z]`, a [place as for `look`](camera-shots.md#places-that-go-along), or one [between two](props.md#places-on-a-body) | none | At what. Of a person it is the head, and with a `bone` that bone. Without it they let go. |
| `chest` | number, 0 to 1 | as the body says | How much of the turn the chest takes, also in an action and in a clip of `animate`. It goes with `at`. |
| `seconds` | number, above 0 | until the next `gaze` of the same person | For how long they look. |

- Only a [body with `gaze`](bodies.md#gaze) shows it. The rest of the body goes on with what it does.
- With `chest`, somebody leans into it, and the arms turn with the chest. A `reachFor` to the same place has the hand there too. The chest still stops at the `yawRadians` and `pitchRadians` of the [body](bodies.md#gaze), which are 0.35 and 0.15 by default. Raise them there for more.
- Between two they look on while both move, and no more once one of the two is gone.
- The next step follows at once, or after the `seconds` beside `gaze`. An entry of a timeline has `time` and no `effectTime`.
- Somebody whom a `release` lets go, or whom another scene takes, looks there no more. After a `hold` their last `gaze` counts again.
- Nothing of it is left after the end of the scene, also if it is skipped.

## A hand that stays on something

```json
{ "timeline": { "seconds": 8, "entries": [
  { "time": 0, "reachFor": { "who": "mage", "hand": "left", "at": "ball", "distance": 0.15, "turnsPalm": true } },
  { "time": 1, "command": "walk", "who": "mage", "to": [6, 0, 0], "speed": 1 },
  { "time": 6, "reachFor": { "who": "mage" } }
] } }
```

The mage holds an open hand to the ball, also while they walk. At second 6 the arm sinks.

| `reachFor` | Type | Default | Meaning |
|---|---|---|---|
| `who` | role, or a list of them | required | Who reaches. The scene holds them, from the start or by `hold`. |
| `hand` | `right`, `left` or `both` | `right`, or `both` without `at` | Which hand. |
| `at` | role, thing, prop, `[x, y, z]`, a [place as for `look`](camera-shots.md#places-that-go-along), or one [between two](props.md#places-on-a-body) | none | To what. Of a person it is the middle of the body, and with a `bone` that bone. Without it the hand lets go. |
| `distance` | metres, 0 or more | 0 | How far the palm stays away from it. |
| `turnsPalm` | boolean | false | Whether the palm turns to it. Otherwise the hand is bent as in the clip. |
| `seconds` | number, above 0 | until the next `reachFor` of the same hand | For how long. |

- Only a [body with `arms`](bodies.md#arms) shows it. The rest of the body goes on with what it does, also with a clip of `animate`.
- A hand does not reach for what hangs on its own arm, or for a prop on its way there or from there. The other hand does.
- If two hands reach for each other, they meet in the middle.
- For the next step, a `release`, a `hold` and the end of the scene, it is as with [`gaze`](#who-looks-at-whom).

## A script of the game

```json
{ "timeline": { "seconds": 10, "entries": [
  { "time": 0, "script": { "who": "hero", "name": "slide", "parameters": { "depth": 0.3 }, "seconds": 0.4 } },
  { "time": 3.2, "script": { "who": "hero", "name": "slide", "parameters": { "act": "throw" }, "places": { "target": { "of": "brute", "bone": "chest" } } } },
  { "time": 9, "script": { "who": "hero", "name": "slide", "weight": 0, "seconds": 0.5 } }
] } }
```

The hero slides on their knees, by code that the game has under the name `slide`. At 3.2 it is told to throw something at the brute, and at 9 the hero comes back to the clip.

| `script` | Type | Default | Meaning |
|---|---|---|---|
| `who` | role | required | On whom it is. The scene holds them, from the start or by `hold`. |
| `name` | text | required | Which script of the game. A step with the same name for the same person goes on with the one that is there. |
| `parameters` | table | none | What the script is told. The game says what it understands. |
| `places` | table of places | none | Places by names that the script knows, each written as the `at` of a [`gaze`](#who-looks-at-whom). |
| `weight` | number, 0 to 1 | 1 | How much of it is seen. Once it has come to 0, the script is over. |
| `seconds` | number, 0 or more | 0 | How long the weight takes to get there. |

- It changes the pose that the clip gives. A `gaze` and a `reachFor` go on from what it leaves.
- Nobody has two scripts with different names in one scene.
- Each place goes along with what moves. One [with `when`](timelines.md#where-somebody-was) is found once, and no other of those that a camera [finds once](camera-shots.md#places-that-are-found-once) can be used.
- The script knows the last 16 steps with its name. One that begins after its weight has come to 0 knows only its own.
- When the scene ends or is skipped, and for whoever a `release` lets go, the weight goes to 0 within half a second.
- A name that the game does not know is in the log once, and the body plays on without it.
