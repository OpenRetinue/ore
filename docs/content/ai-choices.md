# Choices of a brain

These are the choices for the list `choices` of a [brain](ai-brain.md#aibrain), apart from [`ai:abilities`](ai-abilities.md), which has a page of its own.

```json
{ "rule": "ai:brain", "choices": [
  { "choice": "ai:avoid-telegraphs" },
  { "choice": "ai:keep-near", "distance": 15, "speed": 4 },
  { "choice": "ai:abilities", "within": 12, "only": "in_sight" },
  { "choice": "ai:investigate", "speed": 3, "waitSeconds": 1.5 },
  { "choice": "ai:keep-near", "distance": 2, "speed": 3 }] }
```

This actor leaves danger on the ground, gives up a fight 15 m from home, fights whom it sees, looks for a hidden archer, and otherwise stays near home.

## `ai:keep-near`

Goes back to [where the actor belongs](ai-brain.md#where-an-actor-belongs): to its place in the [formation](groups.md#oreformation) of its leader, or else to its leader, its ward, the place of its [routine](ai-brain.md#airoutine) or its home.

| Field | Type | Default | Meaning |
|---|---|---|---|
| `distance` | metres | required | How far away the actor may be before it goes back. 0 or more. |
| `speed` | metres per second | required | The speed of the walk. |
| `within` | metres | 1.5 | How near it goes. Not for a place in a formation. |
| `precedence` | whole number | 0 | Who makes way where walkers meet, as for [`ore:walk`](movement.md#orewalk). |
| `secondsPerRank` | seconds | none | Lets followers set out with their leader, each so much later than the one before. 0 is at once. |

- The actor goes on until it is within 0.5 m of its place in a formation, or within `within` of its leader, ward or home. Whoever has let go of a target goes back at any `distance`.
- It does nothing while a [platform](thing-platforms.md) keeps the actor from there. On the same deck it works as elsewhere, if that has ground.
- With `secondsPerRank`, `distance` counts from where the walk of the leader will end.
- A list can have it twice: near the top with a large `distance` to break off a fight, and at the end with a small one to follow.
- Without `secondsPerRank` a follower notices up to one `period` later that the leader has set out. Give it only to the last `ai:keep-near`, or the first one breaks off fights as the leader sets out. Each delay has a random part. A leader who is steered with a stick, or gets a new goal on the way, wakes nobody, and followers then notice at their next `period`.
- With a `precedence` above 0 the actor pushes aside whoever stands in the way and may be moved, as in a door. Unless the game says who may be moved, nobody may. For followers to make way for their leader, the walk of the leader needs a higher one than theirs. Only an order to walk to a place has one, and not the way of the leader to an enemy or a talk.

## Choices against enemies

`ai:attack-threat` and [`ai:abilities`](ai-abilities.md) have these fields. An enemy is somebody hostile and alive whom the actor [knows](ai-awareness.md#what-an-actor-knows).

| Field | Type | Default | Meaning |
|---|---|---|---|
| `within` | metres | no limit | How far the enemy may be from the actor, or from where the actor belongs. |
| `onlyAttackers` | flag | false | Whether only those count who did something to the actor or to somebody whose harm it shares. A target that `keepsTarget` holds counts too, such as one that `assists` took from the leader. |
| `attackersFrom` | `blow`, `order` | `blow` | [From when on](#from-when-on-an-enemy-counts) somebody is an attacker. Needs `onlyAttackers`. |
| `assists` | flag | true | Whether an actor without an enemy takes the target of its ward or its leader, at any distance. |
| `only` | condition | none | Leaves out who does not fulfil it. An order under way goes on when its target no longer does, until it ends or another enemy counts. |
| `prefers` | formulas by name | none | Their sum is the score of an enemy, and the highest goes first. Without it the score is `threat_share + 0.1 * nearness`, or `nearness` alone while nobody is a threat. |
| `switchMargin` | number | 0.1 | By how much another score has to be higher before the target changes. |
| `keepsTarget` | flag | false | Whether the target is left only when it no longer counts, or for a [forced one](moods.md#aiforced-target). |
| `remembersTarget` | flag | false | Whether the target of the present order still counts once it is forgotten, as long as it is not beyond `within`. |
| `onlyFirst` | flag | false | Whether only the enemy who goes first counts. If there is no order against it, the next choice is asked and not the next enemy. |

```json
{ "choice": "ai:abilities", "within": 20, "only": "not target.has_mark(ghost)",
  "prefers": {
    "threat": "threat_share",
    "near": "0.3 * nearness",
    "healer": "target.has_mark(healer) ? 0.3 : 0"
  } }
```

`only` and `prefers` read the actor without a role, the enemy as `target`, and these names:

| Name | Meaning |
|---|---|
| `threat` | How much of a threat they are to the actor. |
| `threat_share` | The same as a share of the greatest one. Not in `only`. |
| `seconds_since_threat` | How long ago that last rose, by a blow, by healing in its sight or by what a friend tells, and infinity if it never did. |
| `nearness` | 1 beside the actor and 0 at `within`, or without it at the range of its [`ai:sight`](ai-awareness.md#aisight). In `prefers` it is 0 at the farthest enemy if that one is farther away. |
| `threat_to_leader` | How much of a threat they are to the ward of the actor, or else to its leader. 0 if that one does not know them. |
| `attacked_by_leader` | Flag: whether they are the target of the ward or leader, also without `assists`. |
| `in_sight` | Flag: whether the actor itself saw them at its last look. |
| `attack_room` | How much of the [limit of attackers](abilities.md#how-many-attack-at-once) is left for the actor. Infinity without a limit. |

- They also read `distance`, `height`, `bearing` and `behind` between the two, see [formulas](formulas.md#names-with-a-value). These are measured to where the enemy really is, also out of sight. `nearness` goes by where the actor knows them to be.
- A formula of `prefers` that gives infinity counts as 0. Write `seconds_since_threat < 5 ? 0.2 : 0`.
- To spread a group over several enemies, prefer `attack_room >= 1 ? 0.5 : 0`, with the `attackWeight` of the actor's abilities in place of 1. Where all are full, the actor waits at the best one. With `"only": "attack_room >= 1"` it has no target then, and the next choice is asked. Several who decide in the same step see the same room.
- Of all enemies the best 16 are tried. The score of an enemy does not change the `weight` of an ability.
- With `onlyFirst` an actor beside its first enemy does not [leap](how-to-abilities.md#a-leap-that-strikes-where-it-lands) to another, see [below](#a-leap-to-the-first-enemy-only).
- A [forced target](moods.md#aiforced-target), as after a taunt, goes first and need not fulfil `only`. A target that is kept, or taken from the leader, has to fulfil it.

### A leap to the first enemy only

```json
{ "rule": "ai:brain", "choices": [
  { "choice": "ai:abilities", "marks": ["leap"], "within": 20, "onlyFirst": true, "keepsTarget": true },
  { "choice": "ai:abilities", "marks": ["melee"], "within": 20, "onlyFirst": true, "keepsTarget": true }] }
```

- Each choice finds the first enemy by its own fields, so give both the same `within`, `only`, `prefers` and other fields of the table above.
- `switchMargin` protects the target of an order under way, whichever choice gave it. An order can end with each use of an ability, and until the next one the scores alone decide. With `keepsTarget` in both choices the target is held then too.
- Without `onlyFirst` in the second choice, it can attack an enemy who is not the first, such as one for whom the `weight` of an ability is higher.
- It counts for abilities against enemies. An area is aimed at the first enemy, and all whom it reaches count for `reaches`. Abilities for friends or for the actor itself are used as without it.

### `ai:target-bonus`

A rule that adds to the score of an enemy, with `prefers` or without. A status can give it, so that a [beast in a rage](moods.md#a-beast-in-a-rage) goes for whoever is near:

```json
{ "rule": "ai:target-bonus", "add": 1, "when": "distance < 3" }
```

| Field | Type | Default | Meaning |
|---|---|---|---|
| `add` | number | required | What it adds. Below 0 the enemy is avoided as long as there is another. |
| `when` | condition | always | For which enemies. It reads what `prefers` reads. |

- 1 is as much as the greatest threat counts without `prefers`. Several are added up.
- It counts from the next decision on, and only for the choices against enemies above.

### From when on an enemy counts

| Who counts | Fields |
|---|---|
| Whoever is noticed | none |
| Whoever has an order against one of us, also while they run up, or has struck | `"onlyAttackers": true, "attackersFrom": "order"` |
| Whoever has struck | `"onlyAttackers": true` |

- One of us is the actor, its ward, its leader, its group, and whom they have summoned.
- The order can come from a brain, a player or a script. The actor has to know the enemy.
- With `order` an enemy who gives up before the first blow or spell is let go at the next decision, and counts again with their next order. Afterwards the fight goes on.
- A blow that misses, a spell that only slows and a shot in flight begin the fight too. A cast that is broken off does not, nor does an effect on the ground that strikes nobody.

## `ai:attack-threat`

Attacks the first enemy for whom the game gives an order. It has only the fields above, and needs a game that says how to attack. For the same target only an order of another kind or with another ability replaces the present one, once an ability under way has ended. An [immediate](abilities.md#life-of-one-use) ability is ordered with each decision while another order goes on, so give it a cooldown.

## `ai:flee`

Runs from the nearest enemy in sight, and stays away while the actor knows one. Whoever is cornered goes on to the next choice, such as to fight.

| Field | Type | Default | Meaning |
|---|---|---|---|
| `way` | object | required | How to run, see below. |
| `speed` | metres per second | required | The speed of the run. |
| `within` | metres | required | How near a seen enemy has to be. |
| `belowLife` | share | 1 | Below which share of its life the actor flees. At 1 it always does. |
| `comesBack` | flag | false | Whether the next choice is asked once the enemy is farther than `within`, such as for an archer who steps back. Otherwise the actor waits where it is. |
| `only` | condition | none | From whom it runs, with the names above. The others count for nothing here. Whoever fulfils it and is out of sight holds the actor in its place, unless it asks for `in_sight`. |

| Field of `way` | Type | Default | Meaning |
|---|---|---|---|
| `distance` | metres | required | How far to run. |
| `leastDistance` | metres | required | A shorter way is not worth it. |
| `safeDistance` | metres | required | With no way that leads away, whoever is farther from the danger than this stays, and does not run past it. |
| `directions` | even number, 4 to 64 | 12 | How many directions are tried. |

It has no limit of time. For a few seconds of fear, a status gives the choice, see [a fright that passes](statuses.md#a-fright-that-passes) and [fear of a killer](statuses.md#fear-of-a-killer).

## A raised weapon

`user.seconds_to_blow` is in how many seconds the blow lands that an enemy winds up for, and infinity without one. An ability whose `ai` asks for it, such as a shield or a dodge, answers the blow. The game has to switch on these warnings.

- Each blow is noticed with the `blowNoticeChance` of the [brain](ai-brain.md#aibrain), and the actor decides after its reaction time. Until then, and for a blow that was not noticed, the name is infinity. It is infinity again once the enemy breaks off.
- A wind-up that is shorter than the reaction time is not answered. Of several blows the first to land counts.
- Only an ability with a wind-up and a `strike` or `chain` in its `do` counts, aimed at the actor. An `area` needs a [sign](ability-effects.md#signs-of-what-comes) instead.
- With `isImmediate` the answer also comes in the middle of an own blow. See [avoidance](combat.md#avoidance).

## `ai:avoid-telegraphs`

Walks out of the [signs](ability-effects.md#signs-of-what-comes) of enemies, such as a red circle under a meteor. Put it above the attacks.

| Field | Type | Default | Meaning |
|---|---|---|---|
| `speed` | metres per second | that of the game | The speed of the walk. Required if the game gives none. |
| `margin` | metres | 0.3 | How far from a sign the edge of the body is in the end. |
| `waits` | flag | true | Whether the actor waits when a later choice would lead it into a sign. |

- It takes the nearest free place up to 10 m away to which a straight way leads in time. Whoever cannot get out goes on to the next choice, such as a shield with `"if": "user.seconds_to_impact < 1"`.
- Whoever is out of the sign stops if another one appears on the rest of the way.
- It breaks off an ability in its wind-up, unless that has `"moveEnds": false` or is past its `moveEndsUntil`.
- `waits` holds back only walks: an archer in range goes on shooting. Followers in a formation wait only if their place or the way there is in a sign. Without a formation all wait outside while the leader stands in one.
- An order of a player goes on, unless the game allows otherwise.

## `ai:investigate`

Goes to where somebody unseen has struck the actor from, and looks there. With `status` it goes to whoever gave the actor that status.

| Field | Type | Default | Meaning |
|---|---|---|---|
| `speed` | metres per second | required | The speed of the walk. |
| `status` | status | none | The status whose giver the actor looks for, such as [suspicion](moods.md#a-guard-who-grows-suspicious). A blow counts for nothing then. |
| `waitSeconds` | seconds | 0 | How long the actor stands after the first blow before it goes. Not with `status`. |
| `within` | metres | 1.5 | How near it goes. |

- Put it below the attacks and above the way home. The attacks need `"only": "in_sight"`, or the actor attacks whoever struck it at once.
- Only the one who was struck goes. A blow counts also if it misses, and a shot that passes within the `nearMiss` of its [`ai:sight`](ai-awareness.md#aisight). Harm such as a poison does not. A blow of somebody [hidden](things.md#thingshidden) with `"targetable": false` is not noticed, so nobody goes.
- A later blow moves the place, and the actor turns there without waiting again. A fight on the way does not end the search.
- An actor with a [forced target](moods.md#aiforced-target) attacks it also out of sight, whatever `only` says, unless that has `needsSight`.
- It ends at the place, when the attacker is seen or forgotten, or beyond the leash. They are remembered for 3 s if the game says nothing else, which has to last for the wait and the way.
- With `status` it goes to where the actor last knew the giver, also while it sees them, and stays there. It is over when the status ends, the giver is forgotten, or beyond the leash.

## `ai:follow-orders-only`

Does nothing, and no further choice is asked. It has no field.
