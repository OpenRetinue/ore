# Things: doors, levers, chests and traps

A thing is what a level places and what does something: a door, a lever, a chest, spikes, a torch. What it does comes from rules, which stand in the `rules` of an [entity](entities.md) or of the thing in the [level](levels.md#rules).

```json
[
  { "id": "door",
    "volume": { "shape": { "kind": "box", "size": [2, 3, 0.4], "facing": 0 }, "offset": [0, 1.5, 0] },
    "rules": {
      "mechanism": { "rule": "things:mechanism", "positions": ["closed", "open"], "seconds": 0.6 },
      "blocks": { "rule": "things:blocks", "in": ["closed"] },
      "usable": { "rule": "things:usable", "startsLocked": true,
        "needs": [{ "if": "user.holds(rusty_key)", "reason": "needs_key" }] } } }
]
```

A click opens this door and the next one closes it. Whoever uses it first needs the key, and after that it is unlocked for good.

## What to combine

| Thing | Rules |
|---|---|
| Door | A volume with `things:mechanism`, `things:blocks` and `things:usable`. With [`regions:exit`](arrivals.md) it leads to another region. |
| Wall that can be broken | A volume [with life](entity-bodies.md#a-volume-with-life) and `things:blocks`. |
| Lever | `things:mechanism` with two positions, and `things:usable`. A [trigger](triggers.md) on its `signal` does the rest. |
| Chest | `things:mechanism`, `things:usable` with `staysWithUser`, and [`holds`](entities.md#holds). For one that throws all out, use [`things:spills`](thing-platforms.md#thingsspills). |
| Spikes | A volume with `things:mechanism`, `things:cycle` and [`things:affects`](thing-platforms.md#thingsaffects). |

For lifts, bridges and fires see [platforms, ground and fires](thing-platforms.md). A thing has at most one mechanism, one usable and one cycle.

## `things:mechanism`

It has positions and goes from one to another.

| `things:mechanism` | Type | Default | Meaning |
|---|---|---|---|
| `positions` | list of texts | required | The names of its positions, at least 2. |
| `seconds` | number | 0 | How long it takes from one to another. |
| `moves` | list | none | The moves that take another time. Each has `seconds` and a `from`, a `to` or both. |
| `startsAt` | text | the first | Where it is at the beginning. |
| `returnsAfter` | number | none | How many seconds after it arrived it goes back to its beginning. |

```json
{ "rule": "things:mechanism", "positions": ["top", "hall", "cellar"], "seconds": 10,
  "moves": [{ "from": "cellar", "to": "hall", "seconds": 7 }, { "to": "hall", "seconds": 4 }] }
```

This lift takes 7 seconds from the cellar to the hall, 4 from the top to the hall, and 10 for every other move.

- The first of `moves` that fits counts, so write a pair before its `to` alone. A move that none fits takes the `seconds` of the mechanism.
- The command `move thing position` sends it, also while nobody is near.
- If it is on the way, it arrives first and then goes where it was sent last. With `seconds` of 0 it still takes one step of the world.
- A new order cancels `returnsAfter`.
- Its clocks go on while nobody is near. What fell due happens once when somebody is back. A door that closes then waits until its region is awake, so that it closes on nobody.
- While its [`while`](rules.md#a-rule-under-a-condition) fails it stands still, also on the way.
- `is_open(thing)` holds while it stands at a position called `open`, and `goes_to(thing, position)` from the moment when it is sent there until it is sent elsewhere or turns back. While its region has not made the thing yet or has removed it, both say how it will be when somebody comes: with `things:cycle` or `returnsAfter`, as at its beginning. For what is gone for good neither holds.

## `things:blocks`

It closes the way, hides what is behind it and stops shots.

| `things:blocks` | Type | Default | Meaning |
|---|---|---|---|
| `in` | list of texts | all | The positions of its mechanism in which it does so. |
| `ground` | boolean | true | Whether it stops those who walk. |
| `sight` | boolean | true for a volume, false for a body | Whether it hides what is behind it. |
| `shots` | boolean | as `sight` | Whether it stops shots. Only for a volume. |
| `size` | `[x, y, z]` | the box around the body | Only for a body: the box that it closes. |

```json
{ "door":  { "rule": "things:blocks", "in": ["closed"] },
  "bars":  { "rule": "things:blocks", "in": ["closed"], "sight": false },
  "glass": { "rule": "things:blocks", "sight": false, "shots": true },
  "smoke": { "rule": "things:blocks", "ground": false, "shots": false } }
```

- The way is free as soon as it begins to open, and closed once it has finished closing. Between two positions of `in` it stays closed.
- With `in` and no mechanism on the same thing it closes nothing.
- It does not begin to close while somebody stands in it. If somebody is there when it arrives, it goes back. The dead do not count, nor does whoever is in nobody's way, such as by `things:hidden` with `"inTheWay": false`. It closes on them, and they can walk out. It also closes around a crate or another [body that closes the ground](#a-body-that-closes-the-ground).
- When its owner dies, the way is free in every position. If it comes back to life, whoever stands in it is closed in.
- What stops shots also stops hands: nobody uses, takes or talks through glass, but in smoke they do. Areas and chains with `needsSight` ask for `shots` alone, so smoke keeps nobody from an explosion. An ability with `needsSight` needs both sight and shots to be free.
- Whoever stands in a volume that hides, such as smoke, sees nothing out of it.
- A click passes what does not stop both sight and shots, and always passes a body that hides.
- Something that moves all the time should not close the ground, since that is slow. What rides on a [platform](thing-platforms.md#thingsplatform) closes the ground of its deck, which costs nothing while it stays in its place there.

### A body that closes the ground

Give `things:blocks` to a crate or another body that stays where it is, and paths lead around it from the start.

- The ground is open while the body walks, is dead or in the air. It closes where the body comes to rest, and waits for nobody.
- A door or gate closes around the body while the body closes the ground. With `"ground": false`, on a walk or in the air, the body holds it open as a person does.
- No path leads to its very place, so give a `walk` to it a `nearEnough`.
- With `"sight": true` it hides whoever stands behind it, but not while a platform carries it. People look over a crate 1 metre high unless somebody is close behind it. Whoever stands in its box sees out and is hidden from outside. An area with `needsSight` reaches behind it.

## `things:usable`

Somebody can use it by a click. It needs a body or a volume.

| `things:usable` | Type | Default | Meaning |
|---|---|---|---|
| `reach` | number, above 0 | 1 | How far from its edge the edge of the user can be, in metres. They stand at most 2 metres above or below it, with nothing between that stops shots. |
| `stands` | list of `[x, y, z]` | anywhere in `reach` | Where the user has to stand, from the middle of the thing on the ground and turned with it. Within 0.3 metres of one is enough. |
| `gathersAt` | list of `[x, y, z]` | none | Where the party gathers first, written as `stands`. Not with `boards`, which has [its own](thing-platforms.md#a-lever-that-takes-the-party-along). See [below](#a-gate-at-which-the-party-gathers). |
| `seconds` | number | 0 | How long it takes. |
| `needs` | list of needs | none | What has to hold. |
| `takes` | list of [items](item-use.md#items-that-are-used-up) | none | What a use takes from the user or their group. |
| `startsLocked` | boolean | false | Whether it is locked at first. |
| `staysWithUser` | boolean | false | Whether the user stays at it, as at a chest. Not with `boards`. |
| `boards` | object | none | The [platform](thing-platforms.md#a-lever-that-takes-the-party-along) on which the party goes along. |
| `cooldown` | number, above 0 | none | The seconds until somebody can use it again. |
| `times` | whole number, 1 or more | no limit | How often it can be used. |

### What the fields read

| Need | Type | Default | Meaning |
|---|---|---|---|
| `if` | condition | required | What has to hold. The only role is `user`. |
| `reason` | id | required | The [reason](refusals.md#your-own-reasons) that the player is told if it does not. |

### How a use goes

- A use sends the mechanism to its next position, and from the last to the first. It gives a `signal` for triggers, also without a mechanism.
- A locked one is unlocked for good by whoever meets the `needs` and gives what it `takes`. One that does not start locked asks for both each time. With neither, only the command `unlock thing` opens it. `lock thing` locks it.
- With `staysWithUser`, the mechanism goes back once the user leaves, and nobody else can use it before. The user leaves with another order, when they go down, or out of reach. After the load of a save at a waypoint nobody stays there, so it is closed.
- While its `while` fails, nobody can use it. Whoever is on the way finds out when they arrive.

What can refuse a use is asked in this order: `ore:gone`, `things:used-up`, `things:in-use`, `things:cooldown`, `things:locked`, the `reason` of a need, `ore:not-enough-items`, `things:in-the-way`. See [refusals](refusals.md#growth-things-and-journeys).

### A gate at which the party gathers

With `"gathersAt": [[-0.5, 0, 2], [0.5, 0, 2]]` the whole party goes to places before the thing, and then the user uses it.

- Give a place to each, also to those that they have summoned.
- A place is taken where it is written, near its height, so it can be on a step. Those of `stands` follow the ground below the thing.
- The user waits also for a companion who is far off.
- What it needs is asked only when all are there.
- Whoever is down, finds no way or gets another order is not waited for. Another order for the user breaks it off.
- Companions leave a fight to come.

## `things:cycle`

Its turns come again and again. A mechanism on the same thing goes to its next position at each turn.

| `things:cycle` | Type | Default | Meaning |
|---|---|---|---|
| `every` | number above 0, or a list | required | The seconds before each turn. `[3, 1]` waits 3 seconds, then 1, then 3. |
| `startsAfter` | number | 0 | How many seconds later it begins, such as for a wave through a row of spikes. |
| `spread` | number | 0 | By how much each turn comes earlier or later by chance. At most half of the shortest `every`. |
| `startsOff` | boolean | false | Whether it waits for the command `start`. |

The commands `start thing` and `stop thing` start and stop it, and `start` begins anew from the first position or `startsAt`. For one that runs it changes nothing. While the thing is away they wait until it is back, and only the last counts.

- The first turn comes after `startsAfter` and the first time of `every`.
- For a thing of a level it counts from the beginning of the world, also when the thing is made later, so a row of spikes keeps its wave.
- `spread` does not move the turns after it.
- Turns that were missed while nobody was near come as one, and the mechanism goes on by as many positions.

## `things:cue`

It shows an effect or plays a sound for whoever comes near, such as a torch. The [cue](cues.md#cues-of-a-place) says how it looks.

```json
{ "id": "north_torch", "what": "spot", "at": [4, 2, 7],
  "rules": { "flame": { "rule": "things:cue", "what": "torch", "within": 30, "while": "not torches_out" } } }
```

| `things:cue` | Type | Default | Meaning |
|---|---|---|---|
| `what` | text | required | Shows the cues with `"while": "placed:torch"` for `torch`. A thing has each only once. |
| `within` | number, above 0 | required | How near the player has to be, in metres. It goes on until they are 3 metres farther off. Keep it below the distance at which things fall asleep in the game. |
| `again` | `{ "least": 2, "most": 5 }` | none | It plays once, and again after a time between the two, in seconds. |
| `each` | fact | none | It plays once each time this number of the world or of the `owner` rises. Not with `again`. |
| `to` | `[x, y, z]` or thing id | none | Where it goes to, such as for a flash between two places. |
| `values` | object | none | Numbers and texts for the game, such as a height or a colour. |

- Without `again` and `each` it lasts. `while` switches it on and off.
- With `again` it waits first when somebody comes near. The wait counts from one beginning to the next.
- Whoever was not near when `each` rose does not see it later.
- If `to` is a thing that is not in the world, nothing is shown.
- That of a volume which moves stays where it began.
- To let a trigger set it off, add to the fact of `each`, such as `bursts` or `owner.bursts`.
- On a person it ends when they die, and on an item when somebody takes it.

## `things:hidden`

Its owner, a person or a thing, is not seen. They still notice others, and are noticed and struck unless you say otherwise.

| `things:hidden` | Type | Default | Meaning |
|---|---|---|---|
| `inTheWay` | boolean | true | Whether others walk into them. With `false`, `things:blocks` closes nothing either, and no door, wall or platform waits for them. |
| `targetable` | boolean | true | Whether everybody can notice, strike and choose them. With `false`, only their group can, and others are refused with `ore:not-targetable`. |

- The command `hide who inTheWay targetable` gives it, and `show who` ends it. `show` uses the rule `things:show`, which has no fields and ends every `things:hidden` of its owner.
- What `hide` and `show` did lasts when the region is left and through a save, also for what is far away. With [`resetsOnLoad`](levels.md#a-thing-that-is-new-after-a-load) a load at a waypoint makes it as the level has it.
- Of several on one owner, one with `false` is enough.
- What `hide` gives lasts also when the region is left, but in a scene only until its end.
- When they are shown, they are in the way again at once. Whoever stands in them can walk out.
- With `"targetable": false`, areas leave them out and shots fly through. An order or an ability against them that is under way ends as if they were gone. Poison that is on them already goes on. Whoever strikes from hiding is not noticed for it.

## `things:cooldown` and `things:end-cooldowns`

| Rule | Field | Type | Default | Meaning |
|---|---|---|---|---|
| `things:cooldown` | `what` | id | required | What its owner has to wait with, such as an ability. That of a use is `things:use`. |
| `things:cooldown` | `seconds` | number, above 0 | required | How long. It goes on while its owner is dead or away. In `rules`, it begins when the owner is made. |
| `things:end-cooldowns` | `what` | id | all | Which cooldowns of its owner it ends. |

Cooldowns with the same `what` are one, and the one that ends later counts. Abilities and usable things begin their cooldowns themselves. That of a usable goes on while its region is away, and after any load. The others end when the region of their owner goes, and with the load of a save at a waypoint. The command `end_cooldowns who what` ends them, with `all` for all.

The rules `things:occupied` and `things:use` are made by a use. Do not write them in data.
