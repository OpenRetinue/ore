# Terrains

A terrain says how fast people are on a kind of ground, and what it costs their paths. Write terrains in the folder `terrains`. The folder is optional.

```json
[
  { "id": "swamp", "speed": 0.5, "pathCost": 3 },
  { "id": "road", "speed": 1.2 }
]
```

In the swamp people walk at half their speed, and they go round it if the way round is less than three times as long.

The ground names the terrain by its `id`, usually by its material. How is up to the game. The deck of a [platform](thing-platforms.md#thingsplatform) and a [piece of ground](thing-platforms.md#thingsground) that comes and goes name it in their `terrain`. Ground without a terrain is plain.

## Fields

| Terrain | Type | Default | Meaning |
|---|---|---|---|
| `id` | id | required | The name that the ground uses. A name in the ground that no terrain has is an error. |
| `speed` | number, above 0 | 1 | A factor on how fast somebody walks there. |
| `pathCost` | number, at least 1 | 1 / `speed`, at least 1 | What a metre there costs a path. A metre of plain ground costs 1. |

- With a `pathCost` of 1, paths take no notice of the terrain.
- Where two terrains lie on each other, the one with the later name in the alphabet counts. Cut the swamp out under a road that leads through it.
- The cost is the same for everybody, also for somebody whom a rule makes quick in the swamp.
- Whoever [hovers](movement.md#orehover) is not slowed, but their paths count the cost.
- A straight way is taken if it costs at most 2 metres more than its length, unless the game sets another limit.
- Ranges and limits of abilities and orders stay in metres, whatever the ground costs.
- To slow people for a time, or in a place that changes, use a volume with a rule that changes the [attribute](attributes.md) of their speed.
