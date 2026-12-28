# Lamps of a scene

A [scene](scenes.md) can light lamps at places, on people and on props: a torch, a spell that glows in a hand, a window. A lamp is light alone, without a flame or a thing that is seen.

```json
{ "timeline": { "seconds": 10, "entries": [
  { "time": 2, "lamp": { "name": "glow", "at": { "of": "mage", "bone": "hand_r" }, "color": "#ff9a5c", "strength": 2, "range": 5, "seconds": 1 } },
  { "time": 6, "lamp": { "name": "glow", "at": [8, 2, 0], "color": "#9ac8ff", "strength": 4, "range": 9, "seconds": 0.5 } },
  { "effectTime": 9, "lamp": { "name": "glow", "seconds": 2 } }
] } }
```

A light comes on in the hand of the mage and goes along with it. At second 6 it flies off to a place, larger and blue, and from second 7 to 9 it goes out there.

| `lamp` | Type | Default | Meaning |
|---|---|---|---|
| `name` | text | required | Which lamp of the scene. |
| `at` | role, thing, prop, `[x, y, z]`, a [place as for `look`](camera-shots.md#places-that-go-along), or one [between two](props.md#places-on-a-body) | none | Where it is. On a person it is in the middle of the body, and with a `bone` at that bone. Without it the lamp goes out where it is, and has only `name` and `seconds`. |
| `color` | `black`, `white` or `#rrggbb` | `white` | Its colour. |
| `strength` | number, 0 or more | 1 | How strong it is. |
| `range` | metres, above 0 | 5 | How far it reaches. |
| `castsShadows` | boolean | false | Whether what stands in its light throws a shadow. Without it the lamp shines through walls. |
| `seconds` | number, 0 or more | 0 | How long it takes to be so. |

- The next `lamp` with the same name changes it and says all of it anew: what it leaves out has its default. The lamp goes there from what is seen then. One that was out begins at its new place.
- Names are those of one run of a scene, with its timelines. Two scenes can each have a `glow`.
- The step after it follows once the lamp is as it says, or after the `seconds` beside `lamp`.
- Everybody near sees it, so the scene needs no `takesCamera`.
- If whoever carries it is gone or away, or one of the two between whom it is, it goes out within half a second, and so does each lamp that is lit when the scene ends or is skipped. For one that stays, use a [cue of a place](cues.md#cues-of-a-place).
- With `castsShadows` a lamp at a bone is inside the body, which hides much of its light. Put it beside the body, such as at `{ "of": "mage", "forward": 0.6, "up": 1.3 }`.
- A lamp with shadows costs far more than one without, since all around it is drawn up to 6 times more. Have few at once.
- The Compatibility renderer of Godot shows at most 8 lights on one mesh, such as a large floor.
