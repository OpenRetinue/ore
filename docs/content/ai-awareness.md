# What an actor notices

An actor fights only whom it knows. The rule `ai:sight` lets it notice others, and more rules tell it of enemies whom it does not see. They stand in the `rules` of an [entity](entities.md), and `ai:shared-awareness` in those of a group.

```json
[{ "id": "sentry", "body": { "radius": 0.4, "height": 1.8 }, "amounts": ["life"],
   "rules": {
     "sight": { "rule": "ai:sight", "range": 15, "angle": 2.4 },
     "calls": { "rule": "ai:calls-for-help", "range": 15 } } }]
```

This sentry sees 15 m far in front of it, and a blow against it brings friends within 15 m.

## `ai:sight`

Lets an actor look around. It also notices whoever strikes at it, hit or not, or harms it. An actor has one, and another one takes its place.

| Field | Type | Default | Meaning |
|---|---|---|---|
| `range` | metres | required | How far it sees. Whoever is known already is seen up to 1.1 times as far. |
| `angle` | radians | all around | The whole angle of view, such as 2.4. It counts only for noticing: whoever is known is followed with the eyes. |
| `period` | seconds | 0.5 | The time between two looks. Whoever wakes or comes back looks at once, or up to 0.4 seconds later if more than 64 do so in the same step. |
| `firstAfter` | seconds | at random within `period` | When the first look comes after the actor is made or gets the rule. With 0 it comes in the next step, or up to 0.4 seconds later if more than 64 look then. The second look comes at random within a `period` after `firstAfter`. |
| `most` | whole number | 10 | How many it can have in sight at once. Those of whom it is told come on top. |
| `near` | metres | 0 | A distance at which the brain decides anew when somebody in sight comes within it, and when they are 1.1 times as far away again. 0 is none. |
| `nearMiss` | metres | that of the game, usually 0 | How near a shot that was aimed at the actor has to pass or end for it to notice the shooter. With 0 only harm tells of the shooter. A shot at somebody else is not noticed. |

- Something solid hides others. The dead, those far away in a sleeping region and those who are [`things:hidden`](things.md#thingshidden) with `"targetable": false` are not noticed.
- Whoever cannot act, such as in a stun, sees nobody.

## What an actor knows

An actor knows whom it noticed, and remembers them for 3 seconds out of sight, unless the game says otherwise. It forgets whoever dies. It knows at most 128 others, unless the game says otherwise. One more takes the place of the one who changed longest ago, of those out of sight first. How it noticed somebody has an id, which [threats](ai-threat.md) and [moods](moods.md) use:

| Id | How |
|---|---|
| `ai:sight` | Seen. |
| `ai:harm` | They struck at the actor or harmed it. The game can have more kinds for harm. |
| `ai:shot` | Their shot struck the actor, or came within its `nearMiss`. |
| `ai:healing` | They healed somebody whom the actor sees, or themselves, and that is a threat to it. An area that heals ten in its sight counts ten times. |
| `ai:friend` | A friend told the actor, by a rule on this page, an alarm of the game or an [`ai:guard`](ai-brain.md#aiguard). What somebody was told is not told again. An alarm of the game comes in the next step, or up to 0.4 seconds later if more than 64 give one in the same step. |
| `ai:change-threat` | They were made a threat [on purpose](ai-threat.md#changing-a-threat-on-purpose). |

### Who only looks on

Healing is a threat only to an actor in a fight with whoever is healed: it attacks them, they are a threat already, or its brain has a [choice against enemies](ai-choices.md#choices-against-enemies) without `onlyAttackers`. So a peaceful camp does not mind a hero who drinks a potion. For whoever only looks on, neither the formula for `ai:healing` in their `ai:threat` nor an `ai:threat-bonus` counts. An actor without a brain never only looks on. A peaceful actor with several such choices needs `onlyAttackers` in each.

### `ai:known` and `ai:awareness`

The engine gives `ai:known` to an actor who knows somebody and `ai:awareness` to the world, to keep all this. Content does not write them, and they have no fields.

## `ai:shared-awareness`

A rule of a group. Its members tell each other whom they notice, and who strikes at them. A group has one, and another one takes its place.

```json
[{ "id": "pack", "isGroup": true, "rules": { "share": { "rule": "ai:shared-awareness", "share": 0.5, "range": 30 } } }]
```

| Field | Type | Default | Meaning |
|---|---|---|---|
| `share` | number | required | The share of the harm to one that counts as a threat for each of the others. 0 or more. |
| `range` | metres | no limit | How near the others have to be to the member who noticed or was struck. |
| `atOnce` | whole number | 16 | How many are told at once of somebody new, the nearest first. The others hear at their next look, up to half a second later. |

- As long as one member sees somebody, those within `range` do not forget them. Members without an `ai:sight` that is awake are told once and then forget as usual.
- Once nobody sees them any more, each forgets them after the usual time since the last sight of any member. What a member saw holds for that time also if they die or leave.
- Whoever joins learns at their first look what the group knows. Whoever leaves keeps what they know.
- An area that strikes ten members is one threat to each who hears of it, with the `share` of all the harm, and of the kind `ai:friend`.
- An ability that is used on a member is told too, also without harm.
- Another member of the group who strikes one is not told of.

## `ai:calls-for-help`

Tells friends near its owner of each blow that hurts. It stands on an actor and needs no group. A second one replaces the first. A friend is hostile to the attacker and not to the owner, and can act.

| Field | Type | Default | Meaning |
|---|---|---|---|
| `range` | metres | required | How near a friend has to be. |
| `inSight` | flag | true | Whether nothing solid may be between the two. |
| `share` | number above 0 | 1 | The share of the lost life that counts for each friend. |

- Friends hear only of an attacker whom they know already, so nobody comes from behind a wall. Whoever lies there by [`ai:dormant`](#aidormant) with the cause `alarm` hears of anybody, and wakes. For them the threat has the kind `ai:friend`.
- The threat has the kind of the blow, such as `ai:harm`, and not `ai:friend`. An area that strikes ten who call is one threat to a friend.
- A blow that kills is told too. Poison and other harm without a blow is not.
- A friend does not pass it on. Somebody with this rule in a group with `ai:shared-awareness` gives a friend both threats.

### `ai:calls-of-all`

The engine gives this rule to the world to gather the calls of a step. It has no fields, and content does not write it.

## `ai:dormant`

Lets an actor lie there, asleep or in the ground, until something wakes them, and then rise. A [fact](facts.md) of theirs says how far they are, and the [`while`](rules.md#a-rule-under-a-condition) of their other rules reads it. A whole example is [an enemy who lies there until somebody comes](how-to-people.md#an-enemy-who-lies-there-until-somebody-comes).

```json
{ "rule": "ai:dormant", "fact": "owner.sleep", "sets": { "rising": 0, "awake": 1.5 },
  "wakesOn": ["harm", "alarm"], "rises": { "clip": "stand_up", "seconds": 1.5 } }
```

| Field | Type | Default | Meaning |
|---|---|---|---|
| `fact` | name of a fact | required | A choice of the owner. They lie there while it has its default. |
| `sets` | seconds by value | required | The values that the fact gets, each with the seconds since they began to rise. They come in the order of the fact, without the default. |
| `wakesOn` | cause or list of causes | none | What wakes them. Without it they rise at once. |
| `waitSeconds` | seconds | 0 | The time between an enemy whom they notice and the rise. Harm and a signal do not wait, and end a wait that has begun. |
| `waitSpreadSeconds` | seconds | 0 | Up to how much more that may take, drawn each time. |
| `rises` | `clip` and `seconds` | none | The clip that they play as they rise. |

| Cause | When |
|---|---|
| `harm` | A blow is struck at them, hit or not, or something harms them. |
| `sight` | They see an enemy. Needs an `ai:sight` that is awake. |
| `alarm` | A friend tells them of an enemy whom they neither know nor see. |
| `signal` | They are given a signal, such as by the command `signal`. |

- An actor has one, and another is refused.
- The rule ends with the last value. If the fact is past its default from the start, such as after a load, they stand there without the clip.
- Another rule or a trigger that sets the fact wakes them for good, also without the clip.
- For the clip in which they lie, use a [cue](cues.md): `{ "id": "asleep", "while": "rule:ai:dormant", "clip": "sleep" }`. It lasts until the last value, which should come no later than the end of the clip in `rises`.
- A stun or a scene stops it, and it goes on afterwards. Harm and signals from that time are lost, but an enemy whom they still see wakes them then.
- A signal to somebody who has risen, or has no such rule, does nothing.
- Once up they know who woke them by harm or an alarm, unless that one is dead or gone. A signal names nobody.
- Blows do not reach whoever is hidden with `"targetable": false`, so harm does not wake them. With [`ore:invulnerable`](harm.md#the-rule-oreinvulnerable) blows are refused, and wake them.
- If only harm or a signal wakes them, give their `ai:sight` the same `while` as their brain, or they tell friends whom they see in their sleep. With `sight` among the causes, `ai:shared-awareness` always tells.

## `ai:signal-on-sight`

Its owner, such as a camera with an `ai:sight`, gives a signal when it catches sight of somebody. A [trigger](triggers.md) waits for it with the cause `signal`: the owner is the thing, and whoever was seen is the doer. It has no fields, and needs to be switched on in the game.

```json
[{ "id": "camera", "body": { "radius": 0.2, "height": 0.4 },
   "rules": { "sight": { "rule": "ai:sight", "range": 12, "angle": 1.0 }, "alarm": { "rule": "ai:signal-on-sight" } } }]
```

## `ai:knows-starter`

Its owner knows from the beginning whoever set off the [spawner](spawners.md) that made it, as if a friend had said so. It stands in `gives` of the spawner and has no fields.
