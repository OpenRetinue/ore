# Hitboxes by clip

A creature that rears up, ducks or lunges is struck where it is in the clip that it plays. Write the boxes of its clips in the folder `hitboxes`, or let a tool measure them from the model.

`hitboxes/hydra.json`

```json
[
  { "id": "hydra_neck", "clips": {
    "idle": { "seconds": 2.4, "boxes": [{ "size": [1, 3, 2], "offset": { "ahead": 1 } }] },
    "bite": { "seconds": 1.2, "boxes": [
      { "at": 0, "size": [1, 3, 2], "offset": { "ahead": 1 } },
      { "at": 0.5, "size": [1, 1.2, 4], "offset": { "ahead": 2.5, "up": 0.4 } },
      { "at": 1, "size": [1, 3, 2], "offset": { "ahead": 1 } }
    ] },
    "roar": { "seconds": 1.8 }
  } }
]
```

`entities/hydra.json`

```json
[
  { "id": "old_hydra_neck", "body": { "radius": 1, "height": 3 }, "hitbox": { "size": [1.3, 3.9, 3.9] },
    "clipHitboxes": { "what": "hydra_neck", "scale": 1.3 } }
]
```

The neck is long and low in the middle of its bite. This one is 1.3 times as large as the model that was measured.

## Fields

| Record | Type | Default | Meaning |
|---|---|---|---|
| `id` | id | required | Its name. |
| `clips` | object: clip to its boxes | required | All clips of the model, also those without boxes. If one is missing, the box of another clip can be taken for it. |
| `clips.*.seconds` | number above 0 | required | How long the clip is. |
| `clips.*.boxes` | list | none | The boxes in the order of their times. |

| Box | Type | Default | Meaning |
|---|---|---|---|
| `at` | number, 0 to 1 | 0 | The share of the clip that has been played. Each is later than the one before. |
| `size`, `offset` | as in a [hitbox](entity-bodies.md#hitbox) | `size` required | Where the creature is struck then. |

| `clipHitboxes` of an entity | Type | Default | Meaning |
|---|---|---|---|
| `what` | id | required | The record. The id alone is the short form. |
| `scale` | number above 0 | 1 | A factor on the sizes and offsets of the boxes. The `hitbox` stays as it is written. |

## Which box holds

- Between two boxes the size and the offset are blended. Before the first and after the last, that one holds. Give a clip that repeats the same box at 0 and at 1.
- While standing, walking or held in the air, the first box holds throughout. Let it cover the clip.
- The `hitbox` of the entity, which needs a `size`, holds in a clip without boxes, and for whoever is down, dead or limp.
- Shots, areas, sight, aim and the pointer all go by the box of the moment.
- A shot can miss a box that moves by more than its width in one step.
- Each part of a creature that is an entity of its own has its own clip and boxes.
