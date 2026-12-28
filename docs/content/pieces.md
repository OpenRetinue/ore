# Pieces

A piece is a box of the world that belongs to a region, such as a room, a cellar or a stretch of land. A region is what is loaded and let go as a whole. Write pieces in the folder `pieces`.

`pieces/west.json`

```json
[
  { "id": "hall", "min": [0, 0, 0], "max": [16, 6, 8],
    "links": [{ "to": "field", "at": [16, 0, 4] }] },
  { "id": "cellar", "min": [0, -4, 0], "max": [16, -0.5, 8] }
]
```

`pieces/east.json`

```json
[{ "id": "field", "min": [16, 0, 0], "max": [32, 6, 8] }]
```

The region `west` has two floors. When somebody of the party comes near the link, the region `east` is loaded.

The file or the first folder names the region: `pieces/west.json` and all files in `pieces/west/` are the region `west`. The [level](levels.md) and the [arrivals](arrivals.md) of a region have the same name.

## Fields

| Piece | Type | Default | Meaning |
|---|---|---|---|
| `id` | id | required | Its name. |
| `min` | `[x, y, z]` | required | The lowest corner of its box, in metres, at most 8192 from the origin on each axis. |
| `max` | `[x, y, z]` | required | The highest corner. No other piece has the same box. |
| `links` | list of links | none | Where it joins other pieces. |
| `apart` | list of region names | none | Regions that are never there together with this one. See [below](#regions-over-each-other). |
| `floor` | text | the floor without a name | Its floor, such as `"cave"` below a street, so that what is [explored](#explored-ground) of it is kept apart from the rest of the region. |

| Link | Type | Default | Meaning |
|---|---|---|---|
| `to` | piece id | required | The piece on the other side. |
| `at` | `[x, y, z]` | required | Where they meet. It lies in one of the two boxes. |

- A link joins both ways, so write it on one side only.
- A link between two pieces of one region changes nothing in what is loaded.
- A [platform](thing-platforms.md) with stops in two regions joins them without a link.
- Where boxes overlap, a place belongs to the piece with the highest floor below it.
- Things wake by straight distance. Walls do not count.

## In which region somebody is

The region of somebody decides what is loaded, and which light, music and map a game shows.

- In no piece, such as on a ledge, they stay in the region where they were.
- Where pieces of several regions hold them, it is the region where they were, then one that is linked to it, then the one with the higher floor.
- After a journey it is the region of the arrival, also where the box of another holds that place.
- Keep the box of a bridge above the heads of those who walk below, or they change region under it.
- Link the regions wherever one can walk from one into the other.

## Regions over each other

Where one region lies too little above another for both to have ground there, name one in the `apart` of a piece of the other: `"apart": ["terrace"]` in a piece of `cellar`. It holds both ways and for the whole regions. The two cannot be joined by a link or a platform. After a change, the ground has to be built again.

- The one in which somebody of the party stands is there. The leader counts first. If nobody stands in either, the one that is fewer links away is there. With as many links, the one that is there already stays.
- They change once somebody is 4 metres beyond the link, unless the game sets another distance, or nearer to the link that leads on. The one that goes is let go at once. Leave enough way between the two for the other to load.
- The ground under somebody of the party is never let go. While one of them stands in the cellar, the terrace does not come, and a journey there is refused with [`regions:held`](refusals.md).
- A platform belongs to every region whose boxes hold one of its stops, also where that region has no floor there. If one of these is apart from another, name the piece in [`stops.*.piece`](thing-platforms.md#thingsplatform).
- End the box of the lower region below the floor of the upper one.

## `regions:keeps-awake`

The world is loaded and awake around the party. This rule does the same around its owner, or around a place, for as long as it lasts.

```json
{ "id": "caravan", "body": { "radius": 0.4, "height": 1.8 }, "rules": { "travels": { "rule": "regions:keeps-awake" } } }
```

| Field | Type | Default | Meaning |
|---|---|---|---|
| `at` | `[x, y, z]` | where the owner is | The place. |

- The owner stays awake, however far away the party is. All that is near them costs time in each step, so give it to few.
- Whoever is removed while they are far away, or has not been made yet, keeps nothing awake.

## Explored ground

A game can remember which ground was seen, such as for a map. It is kept in squares for each floor of a region, also while the region is away, and lasts in a save.

- Pieces of a region with the same `floor` share their squares. Give a cave below a street and each storey of a tower a floor of its own.
- What stops sight hides what is behind it, unless the game says otherwise. A door that opens shows it.
- The command [`uncover`](command-list.md#regions) uncovers a region or one of its floors.
- The function [`explored`](formulas.md#functions) asks how far the ground at a thing or an arrival was seen: `"when": "explored(old_well) >= 0.5"`.
