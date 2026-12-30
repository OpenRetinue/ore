# Spawners

A spawner creates entities one after the other: goblins from a hole, or the helpers of a boss. It is the rule `entities:spawner`, once in the `rules` of a thing of a [level](levels.md) or of an entity.

```json
[
  { "id": "hole", "at": [0, 0, 0],
    "volume": { "shape": { "kind": "box", "size": [3, 2, 3], "facing": 0 }, "offset": [0, 1, 0] },
    "rules": { "spawner": { "rule": "entities:spawner", "what": "goblin", "alive": 2, "inAll": 4, "every": 1 } } }
]
```

It creates four goblins, one each second, and never has more than two alive.

## Fields

| Spawner | Type | Default | Meaning |
|---|---|---|---|
| `at` | thing id, or a list | the spawner | The things of the level where they appear, used in turn. Each has a body or a volume. |
| `within` | number | 5, unless the game sets another | How far from the place they may appear if it is taken, in metres. |
| `startsOff` | boolean | false | Whether it waits for a command. |
| `waitsWhileNear` | number | 0 | Nobody appears at a place while somebody of the party is within so many metres of it. The game says who counts. |
| `firstAtOnce` | boolean | false | Whether `waitsWhileNear` counts only once it has lost one of its own. The first ones then come also while somebody is near. |
| `childrenDie` | boolean | false | Whether its own die when it dies or is removed. What cannot die is removed. |
| `respawnsAfter` | number, above 0 | none | So many seconds after its last loss it begins anew. The last wave needs `inAll`. |
| `waves` | list of waves | none | Several waves, one after the other. |

Write the fields of a single wave beside these. With `waves`, write them only in the waves.

| Wave | Type | Default | Meaning |
|---|---|---|---|
| `what` | entity id | none | What it creates. Exactly one of `what` and `table`. |
| `table` | [loot table](loot.md) id | none | Draws what each one is. Its formulas read the spawner as its holder. Only the first thing drawn counts, so put a rare one with a `chance` in a pool before the others. |
| `alive` | whole number, 1 or more | no limit | How many of the spawner's own there can be at once, from all waves together. |
| `inAll` | whole number, 1 or more | no limit | How many this wave creates. |
| `atOnce` | whole number, 1 or more | 1 with `every`, else as many as fit | How many come in one turn. |
| `every` | number | 0 | The seconds between two turns. |
| `startsAfter` | number | 0 | The seconds before the first turn. |
| `replacesAfter` | number | `every` | How many seconds after a loss its place in `alive` is free again. |
| `keepsBeat` | boolean | false | Whether losses wait for the next turn. Only with `every`, and without `replacesAfter`. |
| `gives` | list of rules | none | Rules that each one gets besides its own, such as `[{ "rule": "things:cycle", "every": 4 }]`. |
| `nextAtLeft` | whole number | 0 | Only in `waves`: the next wave begins when all of this one were created and at most so many of the spawner's own are left, from all waves. |
| `nextAfter` | number | none | Only in `waves`: the next wave begins at the latest so many seconds after this one began. Who is missing by then does not come. |

- A wave needs `alive`, `inAll` or both. Each wave but the last needs `inAll` or `nextAfter`.

## Three ways to fill up again

Without one of these, what was killed stays killed.

| Way | Fields |
|---|---|
| Each loss is replaced after 30 seconds. It is never cleared. | `"alive": 3, "replacesAfter": 30` |
| All who are missing come together each 60 seconds. It is never cleared. | `"alive": 3, "atOnce": 3, "every": 60, "keepsBeat": true` |
| It can be cleared, and is whole again 10 minutes after its last loss, once nobody is within 25 metres. | `"inAll": 3, "respawnsAfter": 600, "waitsWhileNear": 25` |

## Waves

```json
{ "rule": "entities:spawner", "at": ["near", "far"], "waves": [
  { "what": "goblin", "inAll": 4, "atOnce": 2, "every": 1, "nextAtLeft": 1 },
  { "what": "goblin", "inAll": 3, "every": 1, "nextAfter": 1.5 },
  { "what": "troll", "inAll": 1, "startsAfter": 2 }
] }
```

The second wave begins when one goblin is left. The third begins when none is left, or 1.5 seconds after the second began.

## Commands and functions

| Name | Kind | Meaning |
|---|---|---|
| `start thing`, `stop thing` | command | Starts and stops it. `start` changes nothing for one that runs. |
| `start_by thing by` | command | Starts it and remembers who did. |
| `spawn_from thing count` | command | Creates so many now. Refused with `ore:cannot-create-so-many` if it cannot create that many, and with `ore:away` while it is away. |
| `alive_from(thing)` | function | How many of its own are alive, also those who are away. |
| `made_by(thing)` | function | How many it has created. |

Both functions give 0 before the spawner is in the world for the first time. A [trigger](triggers.md#causes) can wait for `spawned`, `spawnedDied` and `cleared`.

## How it runs

- Whoever it creates carries the rule `entities:spawned` and is its own until they die, are removed or [join the party](party.md#joining), which counts as a loss. The game can end that rule earlier.
- One that has fled still counts, so the spawner is not cleared and the next wave does not begin. Where a death opens something, give a [fright that passes](statuses.md#a-fright-that-passes).
- A place that has no room, is away or has somebody near is passed over for the next in `at`. Where there is none, or a `table` gives nothing, it tries again each second and uses nothing up.
- They face as the thing where they appear.
- With `keepsBeat` and `"every": 10`, whoever falls at 12 seconds is replaced at 20. Only `atOnce` come in a turn, so without it the others who are missing wait for the turns after that. `stop` ends the beat, and `start` begins a new one after `startsAfter`.
- With `respawnsAfter`, each loss begins the time anew, and those that are left count for the first wave. A stopped spawner begins anew only with its next `start`, and a dead one never. `cleared` is told each time, so give a trigger that should fire once `"times": 1`.
- While nobody is near, its clocks go on, and the turns that it missed come as one. A `start` or `stop` meanwhile works once it wakes, and only the last one counts.
- After a load at a waypoint, its clocks go on where they were.
- Its own who were removed because nobody was near, or by a load, are made again with full life, at its own places, also if it was stopped. They get the `gives` of their wave, and count neither as killed nor as new.
- When it dies, it creates nobody any more, whatever starts it. If it is removed while some of its own are left, `cleared` is never told.

The rules `entities:spawn-loss` (with `seconds`) and `entities:spawn` are made by a spawner and by the command [`spawn`](command-list.md). Do not write them in data.
