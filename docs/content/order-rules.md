# Orders

An order is something that an actor does until it is done, such as to go somewhere, to turn or to attack. An actor has one at a time, and a new one takes the place of the one before. Players, brains and [commands](command-list.md) such as `walk`, `jump`, `face`, `animate` and `remove` give them. A rule attached by hand is needed only for more than the command can say.

```json
{ "attach": { "rule": "ore:move-to", "walk": { "goals": [[3, 0, 3]], "speed": 2 }, "nearEnough": 1 }, "to": "target" }
```

This action sends the target somewhere, and 1 m from there is good enough.

All of them end when their owner goes down.

## `ore:move-to`

Walks somewhere, and ends on arrival. It waits while something holds the body, and fails if no way leads there, if another walk or steer moves the body, or if others in the way let it come no further. The same order again from the same giver is refused. If an order that a brain puts between comes first, it walks on afterwards.

| Field | Type | Default | Meaning |
|---|---|---|---|
| `walk` | object | required | Where to and how, with the fields of [`ore:walk`](movement.md#orewalk). |
| `nearEnough` | metres | 0 | How far from the goal a walk that comes no further has arrived all the same. |

With `nearEnough` a walk to somewhere behind a closed door goes to the nearest place on this side, if that is within the distance. If they are that near already, they stay.

A goal on the deck of a [platform](thing-platforms.md) goes along when that carries the walker, also while the order waits for its turn. Of several `goals` it is the nearest on the deck.

## `ore:gather`

Goes to a place and stays there until all who were sent are there, such as before a gate that needs the whole party. A thing that waits for a party gives it, see [things](things.md). Whoever ends beside the place, since somebody else stands there, is there too. Whoever is thrown off it goes back. It ends if another order comes first.

| Field | Type | Default | Meaning |
|---|---|---|---|
| `place` | place | required | Where to stand. |
| `speed` | metres per second | required | How fast to walk there. |

## `ore:turn-to`

Turns to something, and ends once the body faces it.

| Field | Type | Default | Meaning |
|---|---|---|---|
| `face` | object | required | What to turn to, with the fields of [`ore:face`](movement.md#oreface). |

## `ore:animate`

Stands there and plays a clip. It goes on [beside a talk](talks.md#clips-during-a-talk).

| Field | Type | Default | Meaning |
|---|---|---|---|
| `clip` | text | required | The name of the clip, see [bodies](bodies.md#clips-that-content-names). |
| `seconds` | seconds above 0 | required | How long it takes once. |
| `times` | number, 1 or more | 1 | How often it plays. |
| `loops` | flag | false | Whether it plays until something ends it. Without `times` and `keepsPose`. |
| `keepsPose` | flag | false | Whether the last pose stays until something ends it. |
| `startAt` | seconds, 0 or more | 0 | The second of the clip at which it begins. |
| `speed` | number above 0 | 1 | How many times as fast it plays. |
| `timeWarp` | list of pairs of seconds | none | Which second of the clip is shown when, by a [curve](bodies.md#a-clip-with-a-time-warp). Without `startAt`, `speed`, `times` and `loops`. |
| `blendInSeconds` | seconds, 0 or more | 0.12 | How long the body takes from the pose before into the clip. |
| `blendOutSeconds` | seconds, 0 or more | about 0.05 | How long the body takes from the last pose back to [how it stands](bodies.md#the-way-out-of-a-clip). The order is over before that. |

## `ore:jump-to`

Jumps, and ends with the landing, or once `recoverySeconds` are over. It fails where nobody can stand, as it begins and again at the takeoff. Whoever is in the air when the order ends still lands.

| Field | Type | Default | Meaning |
|---|---|---|---|
| `jump` | object | required | The jump, with the fields of [`ore:jump`](movement.md#orejump). |
| `windUpSeconds` | seconds, 0 or more | 0 | How long they stand before the takeoff. |
| `recoverySeconds` | seconds, 0 or more | 0 | How long they stand after the landing. |

- During the wind-up they turn to the landing, or to the `facing` of the jump, as fast as they usually turn. If they have not turned all the way by the takeoff, they turn on in the air.
- Another order during the wind-up takes its place, and nobody jumps. After a stun the wind-up begins anew. A push does not stop its time, and the order fails if the push still lasts at the takeoff.
- Another order during the recovery begins at once, and a step behind it in the line when it is over. The next ability waits for it, as after an ability. A stun ends it.
- A [clip of a jump](bodies.md#fields) can show all three parts.

## `ore:remove`

Takes its owner, a person or a thing, out of the world at once, also if they are dead or asleep. Nobody has killed them, so they drop nothing. It has no fields.

## `ore:approach-style`

How its owner comes up to a target and stands there. It is no order. It stands in an entity, or in `members` of a [stance](stances.md).

```json
{ "rule": "ore:approach-style", "runsWithin": 8, "runSpeed": 6 }
```

| Field | Type | Default | Meaning |
|---|---|---|---|
| `runsWithin` | metres | none | Nearer to the target than this they run, from middle to middle. Needs `runSpeed`. |
| `runSpeed` | formula | none | How fast they run, worked out once as the run begins. It reads the owner without a role. Needs `runsWithin`. |
| `givesRoom` | flag | true | Whether they step aside at the target when somebody waits there for room. Nobody does during an ability with [`standsStill`](abilities.md). |
| `claimDistance` | metres | 3, or that of the game | How far beyond their reach they [claim their turn](#when-a-turn-is-claimed). |
| `cutsOff` | flag | false | Whether they go to where they meet the target on its walk, or with a shot or cast to where it first comes within reach, or to the end of that walk if neither happens before. Otherwise they go after it. |
| `overlapAfterSeconds` | seconds | none | How long they wait for a place while all are taken, see [more attackers than places](#more-attackers-than-places). |

- A run lasts until they are there, also if the target gets away again. A new order or target asks for the distance again.
- With `cutsOff` they reckon with the straight line to the target's way, and look again a few times in a second. It counts for shots and casts as for blows, and changes nothing while the target stands.
- It holds for orders of the player too. So give no run to somebody whom the player leads. `"givesRoom": false` under `leader` of a stance keeps them where the player sent them.
- Of several the last one counts as a whole. That of a stance has to repeat what is to stay from the entity.

## `ore:approach`

Gets its owner into reach of a target and keeps them there. It is the part of an attack that walks. Content does not write it, but its behaviour explains what a crowd does:

- Attackers stand around a target side by side, each in a place as wide as their body. Each takes the free place nearest to where they come from.
- Whoever is nearer to the target than those places, from the beginning or because it comes to them, strikes from where they stand. They still go out to a place if they stand in the target or in another attacker, or if the target walks away from them.
- Whoever stands there steps aside a little if one more would fit.
- Whoever cannot get on to their place for 2 seconds but is in reach stays where they are and strikes.
- Whoever finds no place waits near by until one is open.

An ability sets its fields:

| Field | Default | Meaning |
|---|---|---|
| `target`, `point` | required, none | Whom to approach, or a point in their place. |
| `distance`, `speed` | required | How near, from middle to middle, and how fast. |
| `takesPlace` | true | Whether they stand in a place of their own. Otherwise they stop as soon as they are in reach. |
| `leastDistance` | 0 | With `takesPlace`: whoever is nearer than this, from middle to middle, goes out to their place before they strike. |
| `needsSight`, `needsReach` | false | Whether nothing solid may be between, or nothing that stops shots. |
| `seenFrom`, `seesHitbox` | none, false | From where a shot leaves, and whether it has to see the [hitbox](entity-bodies.md#hitbox). |
| `maxHeight` | 2 | How much higher or lower than the target they may stand. |
| `spare` | 0.3 | How far beyond the distance somebody still counts as in reach. |
| `landsAfterSeconds`, `landsWithin` | 0 | For a blow during which they stand: how long after it begins it lands, and how far from middle to middle. While a target that walks would be farther away by then, they come nearer, as far as they can. |
| `settleSeconds` | 2 | How long they try to get on to their place while in reach. |
| `overlapAfterSeconds` | none | As above. |
| `attackWeight` | 1 | What it counts for in the [limit of attackers](abilities.md#how-many-attack-at-once). |
| `followsStyle` | true | Whether `ore:approach-style` counts. |

### When a turn is claimed

In a game with a [limit of attackers](abilities.md#how-many-attack-at-once), whoever comes within 3 m of their reach claims a turn and a place at the target. The distance is a straight line, so somebody behind a wall can claim before they have gone around it.

- Nobody else can take it, also if they come nearer.
- They give it back when a throw or the target itself takes them more than 1 m farther away than that, but not in the middle of an action.
- A turn that becomes free goes to whoever waits nearest.
- For large crowds in narrow places a `claimDistance` of 2 lets more of them strike.

### More attackers than places

With `overlapAfterSeconds` those for whom no place is left walk through the others and strike from between two of them. With 0 they do not wait. They take no place from anybody, and stay where they are when one becomes free. The limit of attackers counts them like the others. At a thing with a box, such as a door, they wait all the same.
