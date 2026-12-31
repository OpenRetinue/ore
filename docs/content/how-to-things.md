# Things of a level

How do I make chests, doors, traps and other things? The examples use the hero, the wolf and the coin of [How do I ...](how-to.md#what-the-examples-share).

## A barrel that breaks and drops loot

`entities/barrel.json`

```json
[{ "id": "barrel", "body": { "radius": 0.4, "height": 1 }, "amounts": ["life"], "attributes": { "max_life": 1 },
   "drops": [{ "table": "barrel" }], "death": { "kind": "remove" } }]
```

`loot/barrel.json`

```json
[{ "id": "barrel", "pools": [{ "chance": 0.5, "entries": [{ "item": "coin", "amount": { "least": 1, "most": 5 } }] }] }]
```

- With `life` among its [amounts](entities.md#amounts) it can be broken, and breaking is its [death](entities.md#death).
- The [loot](loot.md) is drawn as it breaks. If somebody can look into it before, use `holds` and the rule `things:spills`.

## A chest

`entities/chest.json`

```json
[{ "id": "chest", "body": { "radius": 0.5, "height": 0.8 }, "holds": [{ "item": "coin", "amount": 3 }],
   "rules": {
     "mechanism": { "rule": "things:mechanism", "positions": ["closed", "open"], "seconds": 1 },
     "usable": { "rule": "things:usable", "times": 1 },
     "spills": { "rule": "things:spills", "in": "open" } } }]
```

- It opens once and spills what it [holds](entities.md#holds). For a chest with a window, leave out `spills` and `times`, and add `"staysWithUser": true` to the [usable](things.md#thingsusable).
- `holds` takes a `table` too.

## A wall that can be broken

`entities/wall.json`

```json
[{ "id": "cracked_wall", "amounts": ["life"], "attributes": { "max_life": 40 },
   "volume": { "shape": { "kind": "box", "size": [3, 3, 0.4], "facing": 0 }, "offset": [0, 1.5, 0] },
   "rules": { "blocks": { "rule": "things:blocks" } }, "death": { "kind": "remove" } },
 { "id": "lever", "body": { "radius": 0.2, "height": 1 },
   "rules": { "mechanism": { "rule": "things:mechanism", "positions": ["up", "down"], "seconds": 0.5 },
              "usable": { "rule": "things:usable" } } }]
```

- The wall can be a target, since it has `life`. Once it is broken the way is free. See [a volume with life](entity-bodies.md#a-volume-with-life).
- The lever has no `life`, so nothing harms it.

## A door with a key

`entities/door.json`

```json
[{ "id": "rusty_key", "isItem": true },
 { "id": "door", "volume": { "shape": { "kind": "box", "size": [2, 2.5, 0.3], "facing": 0 } },
   "rules": {
     "mechanism": { "rule": "things:mechanism", "positions": ["closed", "open"], "seconds": 0.5 },
     "blocks": { "rule": "things:blocks", "in": ["closed"] },
     "usable": { "rule": "things:usable", "startsLocked": true,
       "needs": [{ "if": "user.holds(rusty_key)", "reason": "needs_rusty_key" }] } } }]
```

- With `startsLocked` the first use with the key unlocks it for good. Without it, the key is needed each time.
- The key counts also in a bag, and the user keeps it. Only that of the user counts, not that of a companion. See [usable](things.md#thingsusable) and [blocks](things.md#thingsblocks).

## Rubble that is cleared, and a bridge that falls

`levels/gorge.json`

```json
[{ "id": "rubble", "at": [0, 0, 0],
   "volume": { "shape": { "kind": "box", "size": [4, 2, 2], "facing": 0 }, "offset": [0, 1, 0] },
   "rules": {
     "mechanism": { "rule": "things:mechanism", "positions": ["fallen", "cleared"] },
     "ground": { "rule": "things:ground", "in": ["fallen"], "walked": false },
     "blocks": { "rule": "things:blocks", "in": ["fallen"], "sight": false } } },
 { "id": "bridge", "at": [0, 0, 20],
   "volume": { "shape": { "kind": "box", "size": [3, 3, 8], "facing": 0 }, "offset": [0, 1.3, 0] },
   "rules": {
     "mechanism": { "rule": "things:mechanism", "positions": ["whole", "fallen"] },
     "ground": { "rule": "things:ground", "in": ["whole"] } } }]
```

- `move bridge fallen` in a trigger or a talk lets it fall. Whoever stands on it comes to the nearest bank.
- The shape of the rubble hides and stops shots, and `blocks` stops those who walk. The floor below it is that of the level.
- The bridge has a floor of its own, which goes with it. The game adds the shapes of both. See [ground](thing-platforms.md#thingsground).

## A rock that sinks, and a wall that rises

`entities/stone.json`

```json
[{ "id": "stone" }]
```

`levels/cave.json`

```json
[{ "id": "rock", "what": "stone", "at": [0, 0, 0],
   "rules": {
     "mechanism": { "rule": "things:mechanism", "positions": ["up", "sunk"], "seconds": 3 },
     "platform": { "rule": "things:platform", "carries": false, "easing": "inOut",
                   "stops": { "sunk": { "at": [0, -4, 0] } } } } },
 { "id": "wall", "at": [0, 0, 12],
   "volume": { "shape": { "kind": "box", "size": [4, 3, 1], "facing": 0 }, "offset": [0, 1.5, 0] },
   "rules": {
     "mechanism": { "rule": "things:mechanism", "positions": ["down", "up"], "seconds": 2 },
     "platform": { "rule": "things:platform", "carries": false, "stops": { "down": { "at": [0, -3.2, 12] } } },
     "blocks": { "rule": "things:blocks", "in": ["up"] } } }]
```

- `move rock sunk` in a trigger or a talk sinks the rock. It passes through whoever stands there.
- The wall waits until nobody [who counts](things.md#thingsblocks) stands where it closes the way. See [platforms that carry nobody](thing-platforms.md#a-platform-that-carries-nobody).

## A pillar that rises where a plate was

`levels/vault.json`

```json
[{ "id": "plate", "at": [0, 0, 0],
   "volume": { "shape": { "kind": "box", "size": [2, 2.1, 2], "facing": 0 }, "offset": [0, 0.95, 0] },
   "rules": {
     "mechanism": { "rule": "things:mechanism", "positions": ["closed", "open"], "seconds": 2 },
     "platform": { "rule": "things:platform", "stops": { "open": { "at": [2.2, 0, 0] } } } } },
 { "id": "pillar", "at": [0, -4, 0],
   "volume": { "shape": { "kind": "box", "size": [2, 2.1, 2], "facing": 0 }, "offset": [0, 0.95, 0] },
   "rules": {
     "mechanism": { "rule": "things:mechanism", "positions": ["down", "up"], "seconds": 3 },
     "platform": { "rule": "things:platform", "stops": { "down": { "joins": false }, "up": { "at": [0, 0, 0] } } } } }]
```

- Send both at once, with `move plate open` and `move pillar up`. The pillar waits until the plate is aside. See [two platforms at one place](thing-platforms.md#two-platforms-at-one-place).
- What lies on the pillar, such as a key, comes up with it.
- The plate comes to lie on the floor beside its hole. People walk there before and after.

## A trap

`levels/trap.json`

```json
[{ "id": "spikes", "volume": { "shape": { "kind": "box", "size": [2, 1, 2], "facing": 0 } }, "at": [0, 0, 0] }]
```

`triggers/trap.json`

```json
[{ "id": "spikes_hurt", "on": [{ "inside": "spikes", "who": "party" }], "cooldown": 2, "repeats": true,
   "do": [{ "command": "harm", "who": "activator", "amount": 10 }] }]
```

- It hurts whoever is inside, and again every 2 seconds. Of several inside, one is the `activator` each time. To hurt all of them, use [`things:affects`](#a-ghost-that-sets-off-no-traps).
- With a `kind` resistance to it counts, and with a `source` a kill counts for them.
- `party` is a kind that the game defines. See [triggers](triggers.md).

## A ghost that sets off no traps

`entities/ghost.json`

```json
[{ "id": "ghost", "inherits": "actor", "rules": { "floats": { "rule": "ore:hover", "height": 0.4 } } }]
```

`levels/blades.json`

```json
[{ "id": "blades", "volume": { "shape": { "kind": "box", "size": [2, 1, 2], "facing": 0 }, "onGround": true }, "at": [6, 0, 0],
   "rules": { "cut": { "rule": "things:affects", "every": 1, "do": [{ "command": "harm", "who": "target", "amount": 10 }] } } }]
```

- The blades cut whoever stands in them once a second. The ghost is not inside, since the volume says `onGround`. Leave that out for a cloud of gas that reaches the ghost too.
- A spell or a pair of boots can give [`ore:hover`](movement.md#orehover) for a time.

## A trap that somebody lays

`abilities/snare.json`

```json
[{ "id": "lay_snare", "targets": "point", "range": { "most": 2 }, "windUp": 0.8,
   "leaves": { "create": "snare", "until": "user", "seconds": 120, "limit": 3, "atLimit": "replacesOldest" } }]
```

`entities/snare.json`

```json
[{ "id": "snare", "volume": { "shape": { "kind": "cylinder", "size": [1.6, 1, 1.6], "facing": 0 }, "offset": [0, 0.5, 0] },
   "rules": { "snaps": { "rule": "things:affects", "every": 0.1, "counts": "enemy", "do": [
     { "command": "harm", "who": "target", "amount": 30, "kind": "piercing" },
     { "attach": { "rule": "ore:hold", "condition": "stunned", "seconds": 2 }, "to": "target" },
     { "command": "remove", "who": "volume" }] } } }]
```

- It looks ten times a second for an enemy of whoever laid it, catches all who stand in it, and is gone.
- For a blast around it, let its maker use an ability in place of the `harm`: `{ "command": "use", "who": "maker", "ability": "snare_blast", "target": "target" }`, with `"isImmediate": true`, a long `range` and an `area`.
- `until: user` ends it with its maker, without whom it has no enemies. See [leaves](abilities.md#leaves).

## An ambush with waves

`facts/ambush.json`

```json
[{ "id": "bridge_is_safe", "type": "flag" }]
```

`levels/ambush.json`

```json
[{ "id": "bridge", "volume": { "shape": { "kind": "box", "size": [6, 3, 6], "facing": 0 } }, "at": [20, 0, 0] },
 { "id": "den", "volume": { "shape": { "kind": "box", "size": [1, 1, 1], "facing": 0 } }, "at": [30, 0, 0],
   "rules": { "spawner": { "rule": "entities:spawner", "startsOff": true, "waves": [
     { "what": "wolf", "inAll": 2, "gives": [{ "rule": "ai:knows-starter" }] },
     { "what": "wolf", "inAll": 3, "startsAfter": 2, "gives": [{ "rule": "ai:knows-starter" }] }] } } }]
```

`triggers/ambush.json`

```json
[{ "id": "ambush", "on": [{ "entered": "bridge", "who": "party" }], "times": 1,
   "do": [{ "command": "start_by", "thing": "den", "by": "activator" }] },
 { "id": "ambush_over", "on": [{ "cleared": "den" }], "sets": [{ "fact": "bridge_is_safe", "to": true }] }]
```

- The second wave comes 2 seconds after the last of the first is dead. `nextAtLeft` lets it come earlier.
- `ai:knows-starter` tells each wolf who walked into the ambush. What it does then is up to its [brain](ai.md). See [spawners](spawners.md).

## A gate that closes at night

`levels/gate.json`

```json
[{ "id": "town_gate", "volume": { "shape": { "kind": "box", "size": [4, 4, 0.4], "facing": 0 }, "offset": [0, 2, 0] }, "at": [0, 0, 20],
   "rules": {
     "mechanism": { "rule": "things:mechanism", "positions": ["open", "closed"], "seconds": 3 },
     "blocks": { "rule": "things:blocks", "in": ["closed"] } } }]
```

`triggers/gate.json`

```json
[{ "id": "gate_closes", "when": "day_part == night", "do": [{ "command": "move", "thing": "town_gate", "position": "closed" }] },
 { "id": "gate_opens", "when": "day_part != night", "do": [{ "command": "move", "thing": "town_gate", "position": "open" }] }]
```

- `night` is a part of the day that the game defines. See [the hour and the day](clock.md).
- It moves also while nobody is near, and is right after somebody has slept through the evening.
- What a thing does only at night needs no trigger: give its rule `"while": "day_part == night"`, such as the [`things:cue`](things.md#thingscue) of a torch.

## A bed to sleep in until morning

`entities/inn.json`

```json
[{ "id": "bed", "body": { "radius": 0.6, "height": 0.6 },
   "rules": { "usable": { "rule": "things:usable", "needs": [{ "if": "hour >= 20 or hour < 5", "reason": "not_tired" }] } } }]
```

`levels/inn.json`

```json
[{ "id": "inn_bed", "what": "bed", "at": [4, 0, 4] }]
```

`triggers/inn.json`

```json
[{ "id": "sleeps", "on": [{ "signal": "inn_bed" }],
   "do": [{ "command": "pass_time_until", "hour": 7 }, { "command": "heal", "who": "activator", "amount": 100 }] }]
```

- It is seven at once. For a picture that goes dark before, play a [scene](scenes.md) that gives the command.
- An innkeeper does the same with `<<pass_time_until 7>>` in a [talk](talks.md).
- The [cause `hour`](clock.md#the-cause-hour) of other triggers happens for the hours that were slept through.

## Difficulty

`facts/difficulty.json`

```json
[{ "id": "difficulty", "type": "number", "default": 1 }]
```

`entities/difficulty.json`

```json
[{ "id": "troll", "inherits": "actor", "attributes": { "max_life": "80 * difficulty" } }]
```

- It is a fact of the world, which every formula can read: life, harm, the chance of loot. The game sets it, and a save keeps it.
- When it changes, the most life of a troll follows at once, and the life that is left stays, up to the new most.
