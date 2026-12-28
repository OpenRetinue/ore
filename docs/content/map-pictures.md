# Pictures of a map

A map can show the ground that can be walked. A picture is an image made beforehand that lies over it, such as a drawn house or a whole street. Write pictures in the folder `maps`.

`maps/town.json`

```json
[
  { "id": "town_street", "pieces": ["street"], "image": "res://maps/street.png", "at": [20, 0, 10], "width": 40, "height": 20 },
  { "id": "town_well", "pieces": ["street"], "image": "res://maps/well.png", "at": [12, 0, 6], "width": 4, "height": 4, "facing": 0.6, "order": 1 }
]
```

The well lies over the street and is turned a little.

## Fields

| Field | Type | Default | Meaning |
|---|---|---|---|
| `id` | id | required | Its name. |
| `pieces` | list of [piece](pieces.md) ids | required | The pieces that it shows, at least one. |
| `image` | text | required | The path of the image in the project of the game. |
| `at` | `[x, y, z]` | required | Where its middle lies. The height does not count. |
| `width` | number, above 0 | required | How many metres of ground it shows from left to right. |
| `height` | number, above 0 | required | How many metres of ground it shows from top to bottom. |
| `facing` | number | 3.1416 | Which direction of the world is up in the image, in radians. 3.1416 is -Z, with +X on the right. |
| `order` | whole number | 0 | One with a higher order lies over one with a lower. With the same order the ids decide. |

- A picture is shown with the floors of its pieces, and only as far as they are [explored](pieces.md#explored-ground).
- It ends where the squares of those floors end. Where it goes on over another floor, name a piece of that floor too.
- To show pictures alone, a game switches the drawn ground off.
