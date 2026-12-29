# Movement

These rules move the body of their owner: they let it walk, throw it, lift it or let it go limp. Most are given by a [command](command-list.md), an [ability](abilities.md) or a [status](statuses.md). For orders such as "go there" see [orders](order-rules.md).

```json
[{ "id": "patrol", "body": { "radius": 0.4, "height": 1.8 },
   "rules": { "walk": { "rule": "ore:walk", "goals": [[10, 0, 4], [10, 0, -4]], "speed": 2.5, "range": 0.5 } } }]
```

This one walks to the nearer of two places. Lengths are in metres, times in seconds and speeds in metres per second. A place is `[x, y, z]`. An angle is in radians: 0 looks along +Z and 1.5708 along +X.

Only one walk, steer, throw, jump or lift moves a body at a time.

## `ore:walk`

Walks to the nearest of some places. A new walk takes the place of the one before.

| Field | Type | Default | Meaning |
|---|---|---|---|
| `goals` | list of places | required | The places to choose from. The shortest way wins. |
| `speed` | number above 0 | required | The speed. Attributes and the [terrain](terrains.md) change it on the way. |
| `range` | number | 0 | How near is near enough. |
| `ignoresOthers` | flag | false | Whether it goes through everybody, such as in a scene. Others still go around it. |
| `precedence` | whole number | 0 | Who makes way where walkers meet: the one with the lower number. |
| `allowsPartialPath` | flag | false | Whether it goes as near as it can if no way leads to a goal. It still ends as failed. |
| `faces` | object | none | What the body faces on the way in place of where it goes, with `place`, `facing` and `isBackward` of [`ore:face`](#oreface). In play `body` can stand for the place. |
| `goalPushRange` | number | 0 | How far around its goal it pushes others aside and does not go around them. |

- The game says who may be moved, and without that nobody may. Those who may not are always gone around. If one of them stands at the goal, the walk ends beside them, and an order to walk fails unless its [`nearEnough`](order-rules.md#oremove-to) is a little more than the width of a body. With a `precedence` above 0 the walker pushes the others aside, and with 0 it goes around them, or waits and pushes by turns where no way leads around.
- The walk waits while something holds the body, or while a [platform](thing-platforms.md) carries it and none of the `goals` is on the deck. The walk that the game reads then still has the speed that it will go on with, and `WaitsFor` says that it waits for a ride.
- A goal on a platform goes along with it. Whoever is on their way to it from the landing as the platform leaves stops, and the walk fails. On the way the walk goes to the goal on the deck with the shortest way, and after the arrival all `goals` count again.
- With `faces` the body goes backward or sideways, and does not see or block what is behind it. An `ore:face` with `turnsWalkers` comes first. On the spot of the place it keeps the facing that it had.
- The game can also let some pass through each other. In narrow places many more monsters then reach the party at once, so set a [limit of attackers](abilities.md#how-many-attack-at-once).

## `ore:steer`

Goes in a direction until the rule ends, as with a stick. It slides along walls and goes around nobody. Of a walk and a steer the newer one counts. It goes on after something held the body, but a throw ends it. On a [platform](thing-platforms.md) that is on the way it stops at the edge of the deck, and its direction does not turn with it.

| Field | Type | Default | Meaning |
|---|---|---|---|
| `direction` | angle | required | Where to. |
| `speed` | number above 0 | required | The speed. |
| `ignoresOthers`, `precedence` | | | As for `ore:walk`. |

## `ore:fling`

Throws a body along the ground. It ends a walk, flies through others and stops before walls and edges. A way that is cut short still takes as long. It goes on if the body dies.

| Field | Type | Default | Meaning |
|---|---|---|---|
| `direction` | angle | required | Where to. |
| `distance` | number above 0 | required | How far. |
| `seconds` | number above 0 | required | How long it takes. |
| `isEven` | flag | false | Whether it is as fast all the way. Otherwise it begins twice as fast and slows down. |
| `facing` | angle | as it was | The angle that the body turns to. Without it whoever looked at the thrower flies backward. |
| `fallsOverEdges` | flag | false | Whether the body goes over an edge and [falls](#falls). |
| `stoppedBy` | condition of the game | none | What ends it and keeps it from beginning, such as `stunned`. Without it the throw and the stun both go on. |
| `priority` | whole number | 100 | It is refused while a throw or jump with the same one lasts. |

## `ore:push`

Pushes a body away from a place or pulls it towards one. The commands [`push` and `pull`](command-list.md#push-and-pull) give it. A target can resist it, if the game says so.

| Field | Type | Default | Meaning |
|---|---|---|---|
| `place` | place | required | What it pushes away from or pulls towards. |
| `least`, `most` | numbers, 0 or more | required | How far. What lies between is drawn. |
| `seconds` | number above 0 | required | How long the way takes. |
| `isSecondsPerMeter` | flag | false | Whether `seconds` is the time for each metre. |
| `isPull` | flag | false | Whether it pulls, at most to the place. |
| `nearEnough` | number | 0 | How far before the place a pull ends. |
| `along` | angle | none | Where it pushes whoever is nearer than `nearerThan` or stands at the place. Not for a pull. |
| `nearerThan` | number | 0 | Below which distance `along` counts. Needs `along`. |
| `faces` | place | none | What the body turns to on the way. |
| `kind` | kind of push of the game | none | What kind it is, for those who resist it. |
| `isEven`, `fallsOverEdges`, `stoppedBy` | | | As for `ore:fling`. |

Whoever stands at the place itself is not moved, unless there is `along`. Nothing happens while another throw or jump of the body lasts, or if a pull would bring nobody nearer. Whether the target resists is drawn once, before anything moves.

## `ore:jump`

Takes a body through the air to a place, also over a gap. It is refused where nobody can stand at the landing. It goes on if the body is stunned or dies. If the landing is closed meanwhile, the body comes down within 2 m of it, or else where it took off. A landing on a [platform](thing-platforms.md) goes along with it.

| Field | Type | Default | Meaning |
|---|---|---|---|
| `to` | place | required | Where it lands. |
| `seconds` | number above 0 | required | How long it is in the air. |
| `height` | number, 0 or more | required | How far the middle of the way is above the straight line. |
| `facing` | angle | to the landing | The angle that the body turns to. |
| `isFall` | flag | false | Whether it counts as a [fall](#falls). |
| `strikesBodies` | flag | false | Whether it ends at the first one in its way, whom the body strikes. |
| `isHarmless` | flag | false | Whether the landing costs nothing, however deep it is. |
| `priority` | whole number | 100 | As for `ore:fling`. |

## Falls

A throw with `fallsOverEdges` falls from an edge to the ground below. What a fall costs is in [`combat/falls.json`](combat.md#combatfallsjson).

- The body stops at the edge if no ground is within 20 m below, or another limit of the game, and where the ground beyond is less than 0.5 m lower. A region that is not loaded and a platform are no ground.
- Nothing ends a fall in the air. Whoever is stunned or dies on the way still lands.

## Throws from the air

A push or pull of whoever an `ore:lift` holds throws them from there, also over a chasm. They strike the first body in their way, friend, enemy, thing or the thrower, and fall to the ground. They pass whoever is down, dead or [hidden](things.md#thingshidden) with `inTheWay` or `targetable` false. `isEven` and `fallsOverEdges` do not count here. What it costs both is `impact` in [`combat/falls.json`](combat.md#combatfallsjson).

## `ore:lift`

Holds a body in the air. The commands [`lift`, `carry` and `drop`](command-list.md#lift-and-drop) use it. A target can resist it as it can a push.

| Field | Type | Default | Meaning |
|---|---|---|---|
| `height` | number above 0 | required | How far above the ground. |
| `seconds` | number above 0 | none | How long it lasts with the rise. Without it, until something ends it. |
| `riseSeconds` | number above 0 | 0.3 | How long the rise takes. |
| `moveSpeed` | number | 0 | How fast `carry` moves the body. At 0 nobody can. |
| `moveRange` | number above 0 | any distance | How far from the source it can be moved. Needs `moveSpeed`. |
| `kind` | text | none | As for `ore:push`. |

- It only holds the body. For somebody who is to do nothing meanwhile, put an [`ore:hold`](combat.md#orehold) beside it in the same [status](statuses.md). Each is resisted by itself, so whoever resists the lift is still held.
- It ends jumps, throws and falls, so it can catch somebody who falls. A second lift takes the place of the first, and the heights do not add up.
- Something solid above stops the rise. Things with a `body` can be lifted too.
- What they drop, and what an ability leaves there, comes to the ground below.
- Up to 2 m everybody can strike them. Above that a sword reaches no farther than its range. A volume with `onGround` does not reach them.
- Whoever is held above a [platform](thing-platforms.md) goes along with it, however high they are. One that comes in below them later leaves them where they are, but they fall onto it if it is there as the lift ends.
- `carry` moves them straight and stops at walls and edges. A goal beyond `moveRange` is no error: they go as far as it allows. If the source walks away, they stay where they are, and can only be moved back into the range.
- As it ends they fall, and the source counts for the harm. There is no fall and no harm if they were put elsewhere, a scene moves them or their region sleeps. Above a platform on the way the fall is as deep and as long as at its stop.

## `ore:let-fall`

Ends the `ore:lift` of its owner, for a slam. Whoever gives it is the source of the fall. It does nothing to whoever is not held in the air.

| Field | Type | Default | Meaning |
|---|---|---|---|
| `speed` | number | 0 | The speed downwards with which the fall begins. |

## `ore:ragdoll`

Lets somebody living hang or fall limp, with the `skeleton` of their [`death`](entities.md#death). A target can resist it as it can a push.

```json
[{ "id": "seized", "seconds": 4, "gives": {
     "limp": { "rule": "ore:ragdoll", "condition": "stunned" },
     "up": { "rule": "ore:lift", "height": 2, "riseSeconds": 0.8, "moveSpeed": 6 } } }]
```

| Field | Type | Default | Meaning |
|---|---|---|---|
| `condition` | condition of the game | required | How they are meanwhile, such as `stunned`, so that they do nothing. |
| `bone` | text | the root | The bone that is held, such as the chest. The root counts too if the skeleton has no such bone. |
| `strength` | formula from 0 to 1 | none | How strongly they fight the [lift](#orelift) that holds them. Without it they hang limp. |
| `settleSeconds` | number above 0 | 3 | How long they fall or lie at most after the last thing that moved them. |
| `kind` | text | none | As for `ore:push`. |

- It alone knocks somebody down. With a push beside it, a blast throws them off their feet.
- It ends when they lie still, also if its status is over long before. Then they stand up there, or at the nearest place with room within 2 m.
- Without a skeleton the body is moved stiff, and the rule ends once nothing moves it. That also happens when too many bodies fall at once.
- A second one does nothing to somebody who is limp already. Whoever dies meanwhile falls on if their `death` is a ragdoll.
- Put it first in a status or in `do`, or they begin as if standing.
- Lift them slowly, as here. With the default the stop at the top flings the body about.

With `strength` the legs kick, the arms reach for the `bone` that is held, and the trunk twists, in bursts with pauses. This one is held by the throat and tires:

```json
[{ "id": "choked", "seconds": 4, "gives": {
     "limp": { "rule": "ore:ragdoll", "condition": "stunned", "bone": "neck", "strength": "status_seconds(choked) / 4" },
     "up": { "rule": "ore:lift", "height": 1, "riseSeconds": 0.8 } } }]
```

- It is read at every step. A name without a role is of whoever is held, and `source` is whoever gave the rule. A result above 1 counts as 1.
- They go limp when the lift ends, when something throws them and when they die.
- What is an arm or a leg is told from the rest pose of the skeleton, in which they stand and look along +Z. Legs hang down beside the middle, and arms end higher up.

## `ore:hover`

Keeps its owner a little above the ground, such as a ghost.

| Field | Type | Default | Meaning |
|---|---|---|---|
| `height` | number above 0 | 0.5 | How high they are drawn. Of several the greatest counts. |

- They set off no trap or other [volume](entity-bodies.md#volume) with `onGround`, and the terrain neither slows nor hastens them. Their ways still go around a swamp.
- When it ends above a trap, the trap goes off. The down and the dead do not hover.
- The height is only for the picture. They cannot cross a chasm, and swords and blasts strike them. Shots fly as if they stood on the ground, so a large height looks wrong.

## `ore:face`

Turns a body for as long as it lasts. It waits while the body walks. A new one takes the place of one with the same `priority`. Give either `place` or `facing`.

| Field | Type | Default | Meaning |
|---|---|---|---|
| `place` | place | none | Where to look. |
| `facing` | angle | none | The angle to turn to. |
| `isBackward` | flag | false | Whether it turns its back to it. |
| `priority` | whole number | 0 | Of several the highest counts. |
| `turnsWalkers` | flag | false | Whether it also turns a body that walks, which then goes sideways. |

In play `body` stands in their place for somebody to look at. The command [`face`](command-list.md) gives that.
