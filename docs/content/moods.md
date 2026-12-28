# Moods

A mood is a level of one actor that events raise and time changes, such as fear, rage or suspicion. Above a limit it gives the actor a [status](statuses.md), and what the mood does is what that status gives: a [brain](ai-brain.md#aibrain) that flees, a target, a stronger blow. The files are lists of moods in the folder `moods`, and the rule `ai:mood` lets somebody feel one.

## A beast in a rage

At low life the beast strikes harder and goes for whoever is near, until it has calmed down, which takes 50 seconds.

`moods/beast.json`

```json
[{ "id": "rage", "perSecond": -2,
   "raisedBy": [{ "on": "harmed", "if": "life_share < 0.3", "to": 100 }],
   "stages": [{ "at": 100, "status": "enraged" }] }]
```

`statuses/beast.json`

```json
[{ "id": "enraged", "gives": {
     "strong": { "rule": "attributes:change", "of": "strength", "share": 0.5 },
     "near": { "rule": "ai:target-bonus", "add": 1, "when": "distance < 3" } } }]
```

`attributes/beast.json`

```json
[{ "id": "max_life", "is": 100 }, { "id": "level", "is": 1 }, { "id": "strength", "is": 10 }]
```

`abilities/beast.json`

```json
[{ "id": "maul", "targets": "enemy", "range": { "most": 1.5 }, "windUp": 0.4, "recovery": 0.4,
   "do": [{ "strike": { "harm": [{ "least": "user.strength" }] } }] }]
```

`entities/beast.json`

```json
[{ "id": "beast", "body": { "radius": 0.6, "height": 1.2 }, "amounts": ["life"], "rules": {
     "sight": { "rule": "ai:sight", "range": 20 },
     "known": { "rule": "abilities:known", "abilities": ["maul"] },
     "brain": { "rule": "ai:brain", "choices": [{ "choice": "ai:abilities", "within": 20 }] },
     "rage": { "rule": "ai:mood", "mood": "rage" } } }]
```

## A goblin who panics

A goblin runs when its chief falls, or when it is badly hurt. Each panic frightens those who are near, so it can pass through the whole band. Whoever has calmed down is frightened only half as much for a minute, so it dies out.

`moods/goblin.json`

```json
[{ "id": "fear", "perSecond": -5,
   "raisedBy": [
     { "on": "friendDied", "who": "leader", "to": 100 },
     { "on": "friendDied", "add": 25 },
     { "on": "harmed", "add": "80 * harm.life_lost / max_life" },
     { "on": "friendMood", "mood": "fear", "if": "distance(friend, user) < 10", "add": 15 }],
   "stages": [{ "at": "50 + courage", "until": 20, "status": "panicked" }],
   "diminishes": { "factor": 0.5, "seconds": 60 } }]
```

`statuses/goblin.json`

```json
[{ "id": "panicked", "gives": { "flight": { "rule": "ai:brain", "priority": 2, "choices": [
     { "choice": "ai:flee", "within": 15, "speed": 5,
       "way": { "distance": 8, "leastDistance": 3, "safeDistance": 12 } },
     { "choice": "ai:follow-orders-only" }] } } }]
```

`attributes/goblin.json`

```json
[{ "id": "max_life", "is": 30 }, { "id": "level", "is": 1 }, { "id": "courage", "is": 10 }]
```

`entities/goblin.json`

```json
[{ "id": "goblin_band", "isGroup": true },
 { "id": "goblin", "body": { "radius": 0.3, "height": 1.2 }, "amounts": ["life"], "rules": {
     "sight": { "rule": "ai:sight", "range": 15 },
     "band": { "rule": "groups:belongs", "to": "hill_goblins", "what": "goblin_band" },
     "fear": { "rule": "ai:mood", "mood": "fear" } } }]
```

The goblin that joins first is the chief.

## A guard who grows suspicious

The level climbs while the guard knows of an enemy, and sinks when they are gone. First the guard goes to look, and after about three seconds in sight they attack.

`moods/guard.json`

```json
[{ "id": "suspicion", "perSecond": "enemies_known > 0 ? 25 : -10",
   "raisedBy": [{ "on": "noticed", "to": 30 }, { "on": "harmed", "to": 100 }],
   "stages": [{ "at": 30, "until": 5, "status": "suspicious" },
              { "at": 100, "until": 40, "status": "alarmed" }] }]
```

`statuses/guard.json`

```json
[{ "id": "suspicious", "gives": { "looks": { "rule": "ai:brain", "priority": 1, "choices": [
     { "choice": "ai:investigate", "speed": 1.5, "status": "suspicious" },
     { "choice": "ai:follow-orders-only" }] } } },
 { "id": "alarmed", "gives": { "fights": { "rule": "ai:brain", "priority": 2, "choices": [
     { "choice": "ai:abilities", "within": 20 }] } } }]
```

`abilities/guard.json`

```json
[{ "id": "thrust", "targets": "enemy", "range": { "most": 8 }, "windUp": 0.4, "recovery": 0.4, "repeats": true,
   "do": [{ "strike": { "harm": [{ "least": 5 }] } }] }]
```

`entities/guard.json`

```json
[{ "id": "guard", "body": { "radius": 0.4, "height": 1.8 }, "amounts": ["life"], "rules": {
     "sight": { "rule": "ai:sight", "range": 15 },
     "known": { "rule": "abilities:known", "abilities": ["thrust"] },
     "suspicion": { "rule": "ai:mood", "mood": "suspicion" },
     "brain": { "rule": "ai:brain", "choices": [{ "choice": "ai:follow-orders-only" }] } } }]
```

## A taunt

Whoever is taunted attacks only the one who did it, for 4 seconds, and breaks off what they do. It needs no mood, so it works on everybody but a boss.

`statuses/taunt.json`

```json
[{ "id": "taunted", "seconds": 4,
   "gives": { "target": { "rule": "ai:forced-target", "interruptsAbility": true } } }]
```

`abilities/taunt.json`

```json
[{ "id": "taunt", "targets": "enemy", "range": { "most": 10 }, "cooldown": { "seconds": 8 },
   "needs": [{ "if": "not target.has_mark(boss)", "reason": "heeds_no_taunt" }],
   "do": [{ "attach": { "rule": "statuses:active", "status": "taunted" }, "to": "target" }] }]
```

`entities/taunt.json`

```json
[{ "id": "brute", "body": { "radius": 0.5, "height": 2 }, "amounts": ["life"], "rules": {
     "sight": { "rule": "ai:sight", "range": 15 },
     "known": { "rule": "abilities:known", "abilities": ["taunt"] } } },
 { "id": "chief", "inherits": "brute", "marks": ["boss"] }]
```

## Fields

| Field | Type | Default | Meaning |
|---|---|---|---|
| `id` | id | required | The name. |
| `stages` | list | required | The limits, the lowest first, see below. |
| `raisedBy` | list | none | The events that change the level, see below. |
| `perSecond` | formula | 0 | How the level changes by itself. Below 0 it fades. |
| `most` | number above 0 | 100 | The highest level. The lowest is 0. |
| `diminishes` | object | none | `factor`, from 0 to 1: how much events still count after each time that a stage held, and by that factor less after each further time. `seconds`: after how long without a stage they count in full again, or never without it. |
| `kind` | id | none | Of the moods of one kind, such as fear and anger, only one holds a stage. The levels of the others go on. |
| `rank` | whole number | 0 | Which mood of a kind goes first, the highest. One that begins ends the stage of a lower one a moment later, and that begins anew afterwards if its level is still high enough. Of equal ones the present one stays. |
| `feltBy` | `others`, `companions`, `everybody` | `others` | `others` are all but the party of a player. With `companions` those of the party feel it too whom no player controls now, and it ends when a player takes them over. An order of a player goes before the brain in any case. |

### Stages

| Field | Type | Default | Meaning |
|---|---|---|---|
| `at` | formula | required | The level at which it begins. It reads the owner, such as `"40 + courage"`. |
| `until` | formula | 0 | The level at which it ends, below `at`, so that it does not begin and end again and again. |
| `status` | status | none | What the actor has meanwhile. |
| `do` | [actions](triggers.md#commands) | none | What is done once as it begins from below, with the roles `user` for the actor and `source`. A command with `source` is left out if there is nobody. |

- Only the highest stage that is reached holds. When it ends, the one below holds if the level is still above its `until`.
- If the status ends by itself, by its own `seconds`, by a spell or since nothing is left of it, the level falls to 0. So a status with `seconds` is anger for two seconds, and one without is fear until it has faded.
- If the status is refused, the next event that the mood lists tries again.

### Events

| `on` | When | The `source` |
|---|---|---|
| `harmed` | The actor has lost life. Its formulas read [`harm.life_lost`](ability-reactions.md) and the like. | Who did it |
| `threat` | Somebody became more of a [threat](ai-threat.md). | They |
| `noticed` | Somebody was noticed, or is in sight again. | They |
| `lostSight` | Somebody whom the actor knows is out of sight. | They |
| `kills` | The actor has killed somebody. | Who died |
| `friendDied` | One of the [group](groups.md) of the actor has died. | Who did it |
| `friendMood` | One of the group has begun a stage of `mood`. | The source of that mood |

| Field | Type | Default | Meaning |
|---|---|---|---|
| `on` | event | required | The event. |
| `add` or `to` | formula | required | What is added, below 0 to calm, or the level to which it rises at least. |
| `if` | condition | always | When it counts. |
| `kinds` | list of kinds | all | Only for `threat`: [by what](ai-awareness.md#what-an-actor-knows) it rose. |
| `mood` | mood | required for `friendMood` | Only for that: the mood of the friend. It can be the same one. |
| `who` | `any`, `leader` | `any` | Only for `friendDied` and `friendMood`: whether it has to be the leader. Whoever went down before they died led no longer. |
| `status` | status | that of the stage | What a stage gives that this event begins. |
| `diminishesBy` | number, 0 to 1 | the `factor` | How much events still count after a stage that this event began. |

- The formulas read the actor without a role and the `source`, and of the source also `threat`, `seconds_since_threat`, `in_sight`, `distance` and the like. For a harm by nobody these are 0.
- With `friendDied` and `friendMood` they also read the `friend`. In a function of two the actor is the `user`, so `distance(friend, user)` is how far away the friend is, and `distance` how far the `source`. An event whose formulas read a friend who is gone is left out.
- While a stage holds, an event changes only the level. The actor does not turn to another, and a status does not begin anew.
- `in_sight`, `threat`, `distance` and the like are about the `source` alone, also in `perSecond`. [`enemies_known`](formulas.md#names-with-a-value) counts all whom the actor knows.
- `perSecond` is worked out at each of these events, listed or not, but at those of friends only if they are listed. It reads the source of the mood. If it reads an attribute, a change of that counts from the next event on.

## Towards somebody

The `source` of a mood is who last raised the level, and stays the same while a stage holds. They count as the giver of its status. `has_status_from(taunted, user)` asks [whether somebody has a status from somebody](statuses.md#asking-for-one).

## `ai:mood`

Lets its owner, or whoever wears the item with it, feel a mood. It has the field `mood`. A second one of the same mood is refused.

The mood of somebody who is away stands still, and ends with their death. A save at a waypoint does not keep it.

## `ai:forced-target`

Its owner attacks nobody but whoever gave it, whatever [`only`](ai-choices.md#choices-against-enemies) of a choice says. If they cannot attack that one, such as too far away, they attack others. It lasts until the giver is dead or forgotten, so a status gives it for a while.

| Field | Type | Default | Meaning |
|---|---|---|---|
| `needsSight` | flag | false | Whether it counts only while the owner sees the giver. |
| `interruptsAbility` | flag | false | Whether the owner breaks off an ability to go for the giver. Otherwise they finish it first. Costs that were paid are lost. An ability with `"moveEnds": false` or past its `moveEndsUntil` and a recovery go on to their end. |

## The command `change_mood`

| Parameter | Type | Default | Meaning |
|---|---|---|---|
| `who` | somebody | required | Whose mood. Whoever does not feel it is left as they are. |
| `mood` | mood | required | Which. |
| `add` or `to` | formula | required | As for an event. With `add` below 0 a speech calms a group. `diminishes` does not count for it. |
| `by` | somebody | nobody | The `source` of the mood. |
| `status` | status | that of the stage | What the stage gives. With it the stage begins anew also while one holds, so the actor turns at once. |
| `diminishesBy` | formula | the `factor` | As for an event. |
