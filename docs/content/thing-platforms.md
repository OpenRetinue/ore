# Platforms, ground and fires

These rules make a volume of a [level](levels.md) carry people, be a piece of the ground, throw out what it holds, or do something to those inside: lifts, bridges, barrels, fires. They go with the [`things:mechanism`](things.md#thingsmechanism) of the same thing.

```json
[
  { "id": "basket", "at": [0, 0, 0],
    "volume": { "shape": { "kind": "box", "size": [3, 3, 3], "facing": 0 }, "offset": [0, 1.4, 0] },
    "rules": {
      "mechanism": { "rule": "things:mechanism", "positions": ["down", "up"], "seconds": 4 },
      "platform": { "rule": "things:platform", "stops": { "up": { "at": [0, 6, 0] } }, "easing": "inOut" } } }
]
```

The command `move basket up` lifts everybody in the basket by 6 metres in 4 seconds. The volume is the space on the deck and begins 10 cm below its floor. Make it higher than those who ride. The `at` of the thing is at the height of the floor.

## `things:platform`

It carries whoever and whatever is on it, in a straight line from one position to the next. Only a thing of a level can be one.

| `things:platform` | Type | Default | Meaning |
|---|---|---|---|
| `stops` | object | required | Where it is in each position of its mechanism. Exactly one position has no `at`, or is left out: there it is where the level places it. |
| `stops.*.at` | `[x, y, z]` | where the level places it | Where it is then, in metres. |
| `stops.*.joins` | boolean | true | Whether the deck meets other ground there. Set it to `false` for a stop in a pit, or you are warned. |
| `stops.*.piece` | [piece](pieces.md) id | all that hold `at` | The piece of this stop, where the boxes of two regions hold it. Only with `at`. |
| `stops.*.terrain` | [terrain](terrains.md) id | plain ground | The terrain of the deck there. |
| `easing` | `linear`, `in`, `out` or `inOut` | `linear` | Where it is slow: nowhere, at the start, at the end, or at both. |
| `moves` | list | none | The moves with another easing, such as `[{ "to": "down", "easing": "in" }]`. Each has `easing` and a `from`, a `to` or both. The first that fits counts. |
| `carries` | boolean | true | Whether it has a deck. See [below](#a-platform-that-carries-nobody). |

- On the way people can walk about on the deck, be steered and push each other aside, but nobody walks off it, and a throw ends before the edge or a hole. The deck needs ground at one of its stops for that, and is plain ground then. Without it everybody stays in their place, also if they are thrown. What rides along and has [`things:blocks`](things.md#thingsblocks), such as a crate, closes the ground below it.
- Whoever leaps onto the deck on the way, is put there or made there, such as a creature that somebody calls, rides along.
- Whoever jumps, falls or is held in the air belongs to the ground on which they come down. If that is the deck, they come down at their place on it wherever it is by then, and if not, it goes on without them.
- No path leads over a ride: nobody walks to the other side by themselves.
- Its deck joins ground that is up to 10 cm away and up to 0.4 metres higher or lower.
- Ground below a stop is free only if it is at least 2.1 metres lower. While the platform is elsewhere, ground up to 2 metres above the stop is closed too.
- A stop at which the whole deck lies on or under floor of its own region, at most 10 cm above it, closes nothing: the floor stays as it is, and people walk on it at its own height, also while the platform lies there. This does not hold if the deck has stairs or a ramp that lead up from the floor.
- It does not leave while somebody alive stands where it would arrive, unless they ride or are in nobody's way, such as by [`things:hidden`](things.md#thingshidden) with `"inTheWay": false`. On the way it looks for nobody, and whoever it meets stands on the deck once it has arrived.
- Followers who ride with their leader keep the [formation](groups.md#oreformation) on the deck, if it has ground. As it leaves, whoever is walking to their place on the deck goes on. The others stay where they stand and form up when the leader walks. Whoever it parts from their leader stays where they are until the leader walks on after the arrival.
- Other walks go on if they lead to a place on the deck, and wait for the arrival if they do not.
- It also rides while nobody is near, with those who sleep on it.
- Whoever loses the ground at the edge of the deck as it leaves or arrives goes to the nearest ground at walking pace, if that is less than a metre away.
- If it is removed or breaks, whoever is on it comes to the nearest ground.
- Sent elsewhere on the way, it arrives first.
- Its stops can lie in different regions, and it joins them like a [link](pieces.md#fields). It does not wait for a region that is not there yet: whoever rides stays on the deck until the ground comes.
- One that carries people cannot have `things:blocks`.
- Two platforms of a level can [take turns at one place](#two-platforms-at-one-place).

### Two platforms at one place

Two platforms that carry can each have a stop at the same place, such as a plate that slides aside and a pillar that rises in the hole.

- Only one of them can be there at the beginning.
- The place is taken from the moment one sets out for it until that one has arrived elsewhere. Another that is sent there waits, and sets out by itself once the place is free.
- If both are sent to a free place in the same moment, the first one goes.
- Two that are to change places with each other wait for ever. Send one of them to a third place first.
- One that is removed or broken frees its place.
- If their decks there are more than 0.4 and less than about 1.8 metres apart in height, the lower one has no ground. Nobody walks onto it, so give its stop `"joins": false`.
- Give both stops the same `terrain`, or none.
- Both stops belong to one region and have the same ground layers.
- With [`resetsOnLoad`](levels.md#a-thing-that-is-new-after-a-load) on one of them, give it to the other too.

See [the example](how-to-things.md#a-pillar-that-rises-where-a-plate-was).

### A platform that carries nobody

With `"carries": false` only the solid shape of the thing moves, such as for a rock that sinks or a wall that rises. No path leads there. It needs no volume, and one that it has stays where the level places it. It joins no regions, and its stops have neither `joins` nor `piece`.

- It passes through whoever stands there. Use it only where nobody walks.
- For a wall that closes a way, give it a volume and `things:blocks`, and leave out the `at` of the closed position. It then waits until nobody [who counts](things.md#thingsblocks) stands in it.
- For a rock on which people walk, leave `carries` out.

### A lever that takes the party along

`boards` in the [`things:usable`](things.md#thingsusable) of a lever brings the whole party onto a platform before the lever is used:

```json
{ "rule": "things:usable", "boards": { "platform": "basket", "in": "down" } }
```

| `boards` | Type | Default | Meaning |
|---|---|---|---|
| `platform` | thing id | required | The platform. It has a deck. |
| `in` | text | required | The position of the platform in which people board. |
| `gathersAt` | list of `[x, y, z]` | around the middle | Where they stand, from the middle of the underside of the platform's volume and turned with it. Each lies in the volume. |

- The lever does not send the platform by itself. Let a [trigger](triggers.md) on its `signal` do it, with `move`.
- If the platform is in another position or on the way, the lever is used as any other and nobody boards.
- What the lever needs is asked before anybody walks. Those whom the party has summoned come too.
- If the user gets another order, or something else sends the platform first, the lever is not used.
- Whoever is down, finds no way or gets another order stays behind.
- With `gathersAt`, whoever stands on a place keeps it. The user then gets the nearest that is free and can be reached, and the others theirs. Whoever gets none stands around the middle, clear of those places.
- If all are on the platform already, each stays where they are.
- All stay on it until it leaves, or for 5 seconds if nothing sends it.

## `things:ground`

It is a piece of the ground that is there only in some positions, such as a bridge that falls or rubble that is cleared. Only a thing of a level with a volume can be one. The game supplies its shape. It cannot be a platform too.

| `things:ground` | Type | Default | Meaning |
|---|---|---|---|
| `in` | list of texts | all | The positions in which it is there. |
| `walked` | boolean | true | Whether it has a floor that comes and goes. Rubble has none, and the floor below stays. |
| `joins` | boolean | true | Whether that floor meets other ground. Set it to `false` if it does not, or you are warned. |
| `terrain` | [terrain](terrains.md) id | plain ground | The terrain of that floor. |

- The volume is the space on it. Let it begin below the lowest place where people stand.
- It is gone as soon as it begins to leave its position, and back once it has arrived. Between two positions of `in` it stays. It also comes and goes while nobody is near.
- It waits for nobody. Whoever stands on it comes to the nearest ground, at most half the diagonal of the volume and 3 metres away. If there is none, they stay where they are and cannot walk.
- When its owner dies it is gone, so rubble that can be broken is a volume [with life](entity-bodies.md#a-volume-with-life).
- Rubble needs `things:blocks` too, to stop those who walk, with `"sight": false` if its own shape hides what is behind.
- While the floor is away, other ground is closed from 2.1 metres below it to 2 metres above it.
- [`things:hidden`](things.md#thingshidden) changes nothing about it.

Two floors can take turns at one place, such as a whole one and a broken one:

- Give each a mechanism that takes 0 seconds for these moves, and move both in the same moment.
- While one of them takes time, neither is there, and whoever stands on them is set down.
- Their heights are at most 0.4 metres apart, or more than 1.8 metres. Where they are close, people walk at the height of the upper one.
- Let them end at the same edge where they join the same ground. The deck of a platform may end up to 10 cm before it.
- Give both the same `terrain`, or none. Where they lie on each other, one terrain counts for both.
- Both belong to one region and have the same ground layers.
- Make what is the same in both a floor of its own, with both positions in `in`.

A platform and a floor can take turns in the same way, such as a lift and a cover over its shaft. The platform does not wait for the floor.

## `things:spills`

What its owner holds falls to the ground, such as for a chest or a barrel.

| `things:spills` | Type | Default | Meaning |
|---|---|---|---|
| `in` | text | only when it dies | The position at whose arrival it spills. It also spills when it dies. |

The items fall where whoever opened or broke it can get to. If a trigger opened it, they fall around it.

An item that cannot be moved stays inside. Write what it holds in [`holds`](entities.md#holds).

## `things:affects`

A volume does something to everybody inside, again and again.

```json
{ "fire": { "rule": "things:affects", "every": 0.5,
    "do": [{ "command": "harm", "who": "target", "amount": 3, "kind": "fire" }] } }
```

| `things:affects` | Type | Default | Meaning |
|---|---|---|---|
| `do` | list of [actions](commands.md) | required | What is done for each one inside. The roles are `target`, `volume` and `maker`, who made the volume with an ability. |
| `every` | number, above 0 | the turns of its [`things:cycle`](things.md#thingscycle) | The seconds between two turns, and before the first. |
| `in` | list of texts | all | The positions in which it acts. |
| `counts` | kind, or a list | `anybody` | Whom it reaches, as seen by the maker, as in the [area](ability-effects.md#area) of an ability. |

- The first turn comes `every` seconds after the rule began, not after somebody came in.
- While the volume is off, asleep or away nothing happens, and it makes up for nothing.
- An action sees what the ones before it have changed.
- A thing can have several.
- `anybody` leaves out the maker and the dead. Add `self` or `dead` to reach them.
- A volume that nobody made, or whose maker is gone, has no friends and no enemies.
- Somebody is inside where they stand. To reach whoever touches the volume, give it [`byBody`](entity-bodies.md#volume).
- To spare some, ask for them in `when`: `"when": "not target.in_party"`, with a name that your game has.
- Harm and healing count for the maker, unless `source` names somebody.
- The turns go on while somebody walks out and in again. Whoever sleeps inside is left out.
- Spikes that hurt while they are up need `every` and `in`. With the turns of the cycle, the position before the move counts.
- A volume that an ability made can end itself: `{ "command": "remove", "who": "volume" }` as the last action.
- For what happens once as somebody enters, use a [trigger](triggers.md). To slow people, see [terrains](terrains.md).
