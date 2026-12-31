# Brains

The rule `ai:brain` lets an actor decide what to do. It stands in the `rules` of an entity, a stance or a status. Beside it, other rules say where the actor belongs and whom it guards. For an overview see [AI](ai.md).

```json
[{ "id": "guard", "body": { "radius": 0.4, "height": 1.8 }, "amounts": ["life"],
   "rules": {
     "known": { "rule": "abilities:known", "abilities": ["slash"] },
     "sight": { "rule": "ai:sight", "range": 15 },
     "home": { "rule": "ai:home" },
     "brain": { "rule": "ai:brain", "choices": [
       { "choice": "ai:abilities", "within": 12 },
       { "choice": "ai:keep-near", "distance": 1, "speed": 2 }] } } }]
```

The guard fights enemies within 12 m and then goes back to where they first stood.

## `ai:brain`

| Field | Type | Default | Meaning |
|---|---|---|---|
| `choices` | list of choices | required | What to do, the most important first. From 1 to 64. |
| `priority` | whole number | 0 | Of several brains the one with the highest decides, and the others sleep. |
| `period` | seconds | 0.5 | After how long it decides again although nothing happened. The first decision comes at a random time within it. |
| `reactionSeconds` | seconds | 0 | The time between something that happens and the decision. |
| `reactionSpreadSeconds` | seconds | 0 | Up to how much more it may take, drawn each time. It also counts when the target of an order has fallen, even without `reactionSeconds`. |
| `newsDelay` | object | none | How much later the actor reacts to [news of a friend](#news-of-a-friend) who is farther away. |
| `blowNoticeChance` | number | 1 | How likely the actor notices [a raised weapon](ai-choices.md#a-raised-weapon), from 0 to 1. Drawn once for each blow. |

A choice is an object with the member `choice`, which names its kind: one of the [choices](ai.md#the-choices-of-a-brain) of the engine or one of the game. Each choice has an order, has none, so that the next one is asked, or says to rest.

### Several brains

- A brain with the same `priority` takes the place of the one before for good. So give the brain of a stance or a status a higher one than that of the entity.
- When another brain takes over, the order of the one before ends. An ability that has come to its wind-up goes on to its end first.
- A brain sleeps while something holds its owner, such as a stun. Only a brain from the same source as the hold works, also with a lower `priority`, so a scene can move somebody whom it holds. Give that one another `priority` than their own brain, or they have none afterwards.

### When it decides

- When somebody is noticed, comes near, strikes or becomes more of a threat, when its [target is forced](moods.md#aiforced-target), when an order ends, and after each `period`. However much happens in one step, it decides once.
- The reaction time does not count for a `period`, for the end of an order, or when the actor wakes. Then it decides at once.
- When more than 64 want to decide in the same step, such as after an area of stun, some wait for up to 0.4 seconds, the longest waiting first. An answer to a shot, a sign or a blow that comes does not wait. The programmer of the game can set other numbers.
- Shots and signs of enemies wake a brain only if something in it asks for them: `seconds_to_shot`, `seconds_to_impact` or `ai:avoid-telegraphs`. A shot at somebody else in the group wakes it only for `target.seconds_to_shot` in the `ai` of an ability.
- The reaction time has to fit into the warning of a sign or shot, together with the way out.
- Without a spread a whole group decides in the step in which its enemy falls. That is slow with many, and looks drilled.

### News of a friend

With `newsDelay` those near a friend who is struck react first and those farther away a little later, as if an alarm went through the crowd. It also spreads the work of many who decide.

```json
{ "rule": "ai:brain", "choices": [{ "choice": "ai:abilities" }],
  "newsDelay": { "freeMeters": 3, "secondsPerMeter": 0.015, "mostSeconds": 0.25 } }
```

Somebody 15 m from the friend decides 0.18 seconds later than somebody beside them.

| Field | Type | Default | Meaning |
|---|---|---|---|
| `freeMeters` | metres | 3 | Within this distance to the friend there is no delay by the distance. |
| `secondsPerMeter` | seconds | 0.015 | The delay for each metre beyond that. |
| `mostSeconds` | seconds | 0.25 | The longest delay by the distance. |
| `spreadSeconds` | seconds | 0 | Up to how much more it may take, drawn for each actor, so that those at the same distance do not react together. |

- It comes on top of `reactionSeconds` and `reactionSpreadSeconds`.
- News is what a friend tells of an enemy or of a blow, that a friend falls or feels a [mood](moods.md#events), that the leader changes, and a blow to whom the actor [guards](#aiguard). The distance is that to the friend, or to where they stood if the blow killed them. If one attack strikes several friends, the nearest counts.
- What happens to the actor itself, what it sees by itself and a shot, a sign or a blow that comes have no such delay.
- While an actor waits, more news never makes it react later, and the same news again not sooner. A blow on itself or news of a friend who is nearer can.
- Only the decision waits. The threat, the memory, a mood and its [forced target](moods.md#aiforced-target) are there at once. If the news brings a mood to its limit, the actor turns to the forced target when the news is due.

### Orders

- An order goes on until it ends, unless a choice further up has something to do or the same choice takes another target.
- An order of a player is left alone, unless the game allows otherwise. A choice with [`betweenOrders`](ai-abilities.md#what-a-player-switches-on) can put an ability before it. Whoever is steered with a stick gets no orders from their brain.
- An order ends when its target dies, is removed or is forgotten. An ability goes on after its effect, and in its wind-up if it can be for a point or for the dead.
- An attack that leads beyond the leash of the game ends. The actor ignores that target for a while. If an `ai:keep-near` stands above the attack, it goes back at any distance and attacks nobody on the way.
- A target that no way leads to is ignored for a while too. An ability that failed for another reason, such as too little mana, is tried again after the `period`. If an order without a target fails, its choice is passed over for a while.

## Where an actor belongs

`ai:keep-near` and the leash go by the first of these that the actor has:

1. An `ai:home` with `beforeLeader`.
2. Whom it guards, if they are in the world and not away.
3. The leader of its group, unless it leads.
4. The place where its [`ai:routine`](#airoutine) has it at this hour.
5. Its `ai:home`.

An actor with none of them belongs nowhere. A home, a guard and a routine count only while their [`while`](rules.md#a-rule-under-a-condition) holds.

## `ai:home`

Where an actor belongs who guards nobody and follows no leader. A second one replaces the first.

| Field | Type | Default | Meaning |
|---|---|---|---|
| `place` | place | where the owner first stands | The place, as `[x, y, z]`. |
| `moves` | `never`, `fight`, `order` | `never` | When another place becomes the home. |
| `beforeLeader` | flag | false | Whether it counts before the leader, such as for a companion who is to [hold a spot](stances.md#companions-who-defend). |

- With `fight` the home moves to where an enemy strikes at the owner, if they are in no fight yet and nothing solid is between the two. A blow that misses counts too, and later blows of the fight do not. So whoever was led away goes back to where the fight found them.
- With `order` it moves to where an order ends that the brain has not given, such as one of the player, and to where the owner is put. While such an order goes on, the owner is at home wherever they are.
- The home stays when its owner leaves the world with a region and comes back.
- A home on the deck of a [platform](thing-platforms.md) goes along with it, also if the owner stays behind.

## `ai:routine`

Where an actor belongs at which hour, for people with a day of their own. It needs a game with a [clock](clock.md) and [`AddRoutines`](../programming/world.md#people-with-a-day-of-their-own). A second one replaces the first.

```json
[{ "id": "anvil_spot", "volume": { "shape": { "kind": "box", "size": [1, 2, 1], "facing": 0 } }, "at": [10, 0, 4], "facing": 1.57 },
 { "id": "smith", "what": "villager", "at": [10, 0, 4], "rules": {
     "day": { "rule": "ai:routine", "entries": [
       { "at": 7, "thing": "anvil_spot" },
       { "at": 12, "place": [4, 0, 9], "when": "day_part != night and not town_burns" },
       { "at": 21.5, "place": [-3, 0, 2], "facing": 0 }] } } }]
```

The `entries` stand in the order of their hours. The present one is the last whose hour has come and whose `when` holds, so of two with the same hour the lower one goes first. Before the first hour of a day it is that of the evening before. If no `when` holds, the actor belongs to its `ai:home`.

| Entry | Type | Default | Meaning |
|---|---|---|---|
| `at` | hour, from 0 to below 24 | required | When the actor sets out. 21.5 is half past nine in the evening. |
| `thing` | thing of a level | none | Where the actor belongs: the place that the level gives to this thing. Exactly one of `thing` and `place`. |
| `place` | place | none | The same as `[x, y, z]`. |
| `facing` | radians | that of the `thing` | How the actor faces there. Without it, nobody turns at a `place`. |
| `when` | [condition](formulas.md) | none | When the entry counts. It reads the world and the `owner`. |

- **The walk** is that of [`ai:keep-near`](ai-choices.md#aikeep-near), so whatever stands above it in the `choices`, a talk and an order come first, and the actor goes on afterwards. Give it a small `within` and `distance`, such as 0.3 and 0.5, for somebody who is to stand right there.
- **A fight on the way** is one as anywhere else. Until the actor has come to the place, the leash of the game, the `within` of a choice against enemies and each `ai:keep-near` but the last count from where the fight found them, and afterwards from the place. After the fight they go on. If the enemy is still there when they go on, nothing leads them back, and some seconds later it counts from where they fight next. Whoever was put or ordered away from the place is on the way again.
- **The last `ai:keep-near`** of the brain leads to the place. If a brain has only one and it stands above the attacks, the actor fights nobody on the way while they are farther from the place than its `distance`.
- **Whoever is awake at an hour walks,** also out of sight.
- **Whoever sleeps at an hour,** since nobody is near, is put there without a walk. So are all whom the clock leaves behind in a jump, such as a night at the inn, and those who come into the world with their level, a region or a load. The game says what the player may see. After a jump, whoever may be seen walks. Whoever would come to stand in sight walks too, also from so far away that they were asleep.
- **Nobody is put** while they are down, held, in a talk, a scene or a fight, in the air, on a platform or under an order. They walk later. If there is no room at the place, sleepers try again and all others walk. If the region of the place is not loaded, sleepers are put there once it is.
- **Whoever follows a leader or guards somebody** has no routine meanwhile, such as a companion who was hired.
- **Each needs a place of their own.** Two people of a level who have the same place at the same hour are a problem as the game loads. Entries with a `when`, and those that a lower one of the same hour can replace, are not compared. An entry with a `when` does not end the stay of the one before it.
- `when` is read at each decision of somebody who is awake. For whoever sleeps it is read at the next hour of a routine, after a jump of the clock and when they wake. With `day` it makes a day of the week: `day - 7 * floor(day / 7) == 0` holds on each seventh.
- A place in another [region](pieces.md) than that of the person is a problem as the game loads.
- The place is one of the world. It does not go along with a platform.

### `in_place`

`owner.in_place` is a flag of each actor. It is true while they stand where their routine has them, fight nobody and carry out no order. It is false on the way. Whoever is spoken to, stunned or does something for a friend keeps it, and whoever begins a talk loses it until the end of the talk. Only the routine sets it, and conditions read it as a [fact](facts.md). What somebody does at the place is for other rules:

```json
{ "rule": "statuses:active", "status": "hammering", "while": "owner.in_place and day_part == day" }
```

An example is [a smith who works by day and sleeps at night](how-to-people.md#a-smith-who-works-by-day-and-sleeps-at-night).

## `ai:guard-thing`

Lets an actor guard somebody whom a level places. The guard belongs near them, and knows at once who strikes at them.

```json
{ "rule": "ai:guard-thing", "thing": "merchant" }
```

| Field | Type | Default | Meaning |
|---|---|---|---|
| `thing` | thing of a level | required | Whom they guard. It has a body. |
| `share` | number | 1 | The share of the harm to them that counts as if it was done to the guard. 0 or more. |

It looks for them once a second until they are there and up. After they fall it looks again, so the guard has them back after a revival or when their region comes again.

## `ai:guard-summoner`

Lets a creature guard whoever has summoned it with an ability. It belongs into the entity of the creature, and does nothing for one that nobody has summoned. Whoever was summoned by a summoned creature guards that creature.

| Field | Type | Default | Meaning |
|---|---|---|---|
| `share` | number | 1 | As in `ai:guard-thing`. |

## Rules that a brain or the game gives

Content does not write these, and may see their names in a log or a debug view.

### `ai:guard`

Makes its owner guard `who`, with a `share`. The two rules above give it, and code can. It ends when that one goes down, dies or is removed. Another one replaces it.

### `ai:ignored`

Makes its owner leave `other` alone for `seconds`. With `retryAfter` they count again sooner for whoever has no other enemy to attack. A brain gives it for a target that it let go or could not attack.

### `ai:investigates`

Remembers the `place` from which an unseen `other` struck, for the choice [`ai:investigate`](ai-choices.md#aiinvestigate).

### `ai:keeps-set`

Keeps the set of weapons in hand for `seconds`, as far as [`otherSets`](ai-abilities.md#other-sets-of-weapons) decides it. A brain gives it when a stun breaks off a change of weapons. Content can write it too.
