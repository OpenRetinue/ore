# Arrivals and exits

An arrival is a place where a party appears after a journey, such as the foot of a stair. Write arrivals in the folder `arrivals`. An exit is a thing of a [level](levels.md) with the rule `regions:exit`, which starts the journey.

`arrivals/cellar.json`

```json
[
  { "id": "cellar_foot", "at": [104, 0, 4], "facing": 1.5708 },
  { "id": "shrine", "at": [112, 0, 4], "opensWith": "shrine_found" }
]
```

`levels/west.json`

```json
[
  { "id": "stairs", "at": [12, 0, 4],
    "volume": { "shape": { "kind": "box", "size": [2, 2, 2], "facing": 0 }, "offset": [0, 1, 0] },
    "rules": { "exit": { "rule": "regions:exit", "to": "cellar_foot", "when": "enter" } } }
]
```

Whoever walks into the stairs goes to the cellar with their party. Nobody can travel to the shrine before the fact `shrine_found` is set.

The file or the first folder names the region: `arrivals/cellar.json` and all files in `arrivals/cellar/` are in the region `cellar`, which needs at least one [piece](pieces.md).

## Fields

| Arrival | Type | Default | Meaning |
|---|---|---|---|
| `id` | id | required | Its name. |
| `at` | `[x, y, z]` | required | Where the first one stands, in metres, at most 8192 from the origin on each axis. The others stand around. |
| `facing` | number | 0 | Where they face, in radians. 0 is +Z, and 1.5708 is +X. |
| `opensWith` | condition | always open | What has to hold before anybody can travel there. It reads facts of the world and functions, and no role. |

| `regions:exit` | Type | Default | Meaning |
|---|---|---|---|
| `to` | arrival id | required | Where it leads. |
| `when` | `use` or `enter` | `use` | What starts the journey. `use` needs the rule [`things:usable`](things.md#thingsusable) on the same thing. `enter` needs a volume. |

## How a journey goes

- The whole group of whoever starts it goes along, also those who are down or dead. Whoever sleeps, is away or has no body stays behind.
- They are out of the world until the other region is there. The game cannot be saved meanwhile.
- They stand within 4 metres of `at`, unless the game sets another distance.
- Their walks end as they leave.
- An exit with `enter` at the place of arrival does not send them back at once. Whoever has arrived has to move more than 1 metre first.
- Whoever walks into an exit with `enter` starts it, also an enemy, unless the game refuses them. One that was refused starts nothing while they stay inside: they have to walk in again.
- A party that comes from a save does not ask `opensWith`.

A journey is refused with one of these kinds:

| Kind | When |
|---|---|
| `regions:travelling` | Another journey is under way. |
| `regions:closed` | `opensWith` does not hold. |
| `regions:held` | Somebody who stays behind stands in a region that is [never there together](pieces.md#regions-over-each-other) with that of the arrival. |

A game can have more reasons, such as an enemy near.
