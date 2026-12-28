# Abilities in a brain

The choice `ai:abilities` lets a [brain](ai-brain.md) use the abilities that the actor [knows](ability-rules.md#abilitiesknown): it strikes, shoots, heals, blesses and summons with them.

```json
{ "choice": "ai:abilities", "within": 20, "otherSets": {} }
```

It goes with the `ai` of the abilities, here of a bow and a dagger:

```json
[{ "id": "shoot", "ai": { "if": "distance > 3" } },
 { "id": "stab", "ai": { "if": "distance < 5", "weight": "distance < 3 ? 2 : 1" } }]
```

An archer with these on two sets of weapons takes the daggers when an enemy comes within 3 m, and the bow again when nobody is within 5 m.

## `ai:abilities`

Of the abilities that are ready and of use one is drawn, more often the greater its weight. The draw stays the same until an order of the brain has ended. An actor with a [forced target](moods.md#aiforced-target) considers only that enemy. When an ability is of use, for whom and how often, says its member [`ai`](abilities.md#ai).

It has all fields of the [choices against enemies](ai-choices.md#choices-against-enemies), and these:

| Field | Type | Default | Meaning |
|---|---|---|---|
| `marks` | list of ids | all abilities | Only abilities with one of these marks. So one choice can heal and a later one fight. |
| `inPlace` | flag | false | Whether the actor takes no step for it, so that only enemies in reach count. |
| `friends` | `group`, `inSight` | `group` | For whom abilities count that are for no enemy, see [friends of other groups](#friends-of-other-groups). |
| `sameTarget` | number, 1 or more | 1 | Multiplies the weight against the enemy whom most of the group attack. |
| `otherSets` | object | none | When it changes to [another set of weapons](#other-sets-of-weapons). Without it, never. |
| `autocast` | `off`, `on` | none | Asks for [what a player switches on](#what-a-player-switches-on). |
| `betweenOrders` | object | none | Uses abilities also [during an order of the player](#what-a-player-switches-on). Needs `inPlace`, and does not go with `otherSets`. |
| `every` | seconds | none | Uses an ability only at [a beat](#a-beat-with-a-chance). Not with `otherSets`, and only in one choice of a brain. |
| `beats` | `always`, `inFight` | `always` | When the beats pass. Needs `every`. |

- An ability that is for no enemy goes to the actor, its group and its ward. Without an `ai.if` it is used only while the actor knows an enemy.
- While an ability is under way only [immediate](abilities.md#life-of-one-use) ones are considered. Give these a `cooldown` or an `if`, or they are used with each decision.
- A choice further up breaks off an ability in its wind-up, unless it has `"moveEnds": false` or is past its `moveEndsUntil`.
- `user.seconds_to_shot` and `user.seconds_to_impact` in an `if` raise a shield in time. Ask for more seconds than the wind-up and the reaction time together, and add the `period` for shots from far away. The same holds for shots that are aimed at somebody else. With `target.seconds_to_shot` a shield goes to a friend.
- How not to waste a cure or a stun is in [statuses](statuses.md#abilities-that-a-brain-does-not-waste).

## The first target and not the best

An ability goes to the target around whom its area reaches the most, and then to the one with the highest `weight`. With `"ai": { "picks": "first" }` it goes to the first for whom it is of use.

- Enemies come in the order of the choice, by `prefers` or by threat. Friends come as the actor, then its group as they joined, then its ward, and then others from the nearest on.
- Whoever does not fit is passed over, by `if`, `reaches`, `apart` or a `weight` of 0. Otherwise the `weight` only draws between the abilities, and `sameTarget` multiplies it only if the first target is that of the group.
- It also counts for an ability without an area.

## At the place of the actor

With `"ai": { "aimsAt": "self" }` an ability for a `point` is used at the ground under the actor, such as to call a wolf:

```json
{ "id": "call", "targets": "point", "ai": { "aimsAt": "self", "if": "user.life_share < 0.5" },
  "leaves": { "create": "wolf", "seconds": 60, "within": 4 } }
```

Its `if` and `weight` read only the `user`. If there is no room within `leaves.within`, the next ability or choice has its turn.

## Friends of other groups

With `"friends": "inSight"` an ability such as a cure is also considered for others who are not hostile, within `within`, which it needs, and in clear sight. The actor need not have noticed them.

- The one for whom the ability weighs most is taken. Of equal ones the actor comes first, then its group, then the nearest.
- `ai.apart` then keeps two healers of different groups from the same one, if both have `friends` of `inSight` and each is within the `within` of the other.

## Other sets of weapons

`otherSets` lets the actor change its set of [equipment](equipment.md) for an ability that comes with it.

| Field | Type | Default | Meaning |
|---|---|---|---|
| `shareToSwitch` | number | 0.25 | By which share the best ability of the other set has to weigh more. |
| `leastSeconds` | seconds | 0 | How long a set stays in hand at least, whoever has chosen it. |

- Let the ranges of two weapons overlap, as above. With `distance > 3` and `distance < 3` the actor changes back and forth. Without a `weight` for the dagger the archer would go on shooting at somebody far away with an enemy beside them.
- An ability that the actor knows by themselves, such as a blow with bare hands, is of use with any weapon in hand. Leave it out with `"if": "not user.wears(bow)"`.
- What is of use with both sets and weighs the same is left out of the comparison. A set in which nothing is worn is not considered.
- The actor stands while the weapons change.
- A set whose abilities have to recover needs an attack beside them, such as a sword beside a spell book, or the actor changes to and fro. The spells have to weigh more than that attack by `shareToSwitch`, or the book is never taken.
- Leave `otherSets` out for a hero whom a player controls.

## What a player switches on

An ability with `"ai": { "autocast": true }` can be switched on and off for each character, by the command `autocast`. A choice with `autocast` asks for the switches:

- With `off` only what is switched on is used, such as for the character whom the player leads.
- With `on` everything is used but what is switched off, also what cannot be switched, such as for a companion.

A switch is saved, and stays while the ability is not known. The brain of a [stance](stances.md) needs the field `autocast` too.

With `betweenOrders` the order of the player waits for an ability and goes on by itself:

| Field | Type | Default | Meaning |
|---|---|---|---|
| `attack` | `recovery`, `atOnce` | none | When an attack that repeats waits: after the recovery of a blow, or at once. `atOnce` breaks off a blow in its wind-up, so give the ability a `cooldown` or the choice `every`. |
| `walk` | flag | false | Whether a walk waits. |

```json
{ "choice": "ai:abilities", "autocast": "off", "betweenOrders": { "attack": "recovery" },
  "inPlace": true, "within": 20, "onlyAttackers": true }
```

- An ability of the player that is used once lets another come only in its recovery. On the way to a target, in a wind-up, while a stick steers and during any other order nothing comes that takes time.
- A use that fails in its wind-up is tried again at the next gap.
- An immediate ability interrupts nothing, so it is used during any order.
- Whom the order attacks goes first, and counts also with `onlyAttackers`.
- A new order of the player ends both the ability and the order that waits.
- To keep mana for the player, write `user.mana >= 40` into the `if`.

## A beat with a chance

With `"every": 4` the choice uses at most one ability in 4 seconds. At a beat it goes round the abilities from a random one on. Each draws its `ai.chance`, and the first that passes, is ready and finds a target is used.

- `weight` then only chooses the target, and with 0 an ability is left out.
- If none is used, the next beat comes after `every` all the same. Between the beats the next choices are asked. An immediate ability waits for the beat too.
- The first beat comes at a random time within `every`.
- A beat waits while the actor cannot act, or during an order of the player that lets nothing come between. Only one beat waits, and the next counts from its use.

## Beats that begin with the fight

With `"beats": "inFight"` the first beat comes as the fight begins, after the reaction time. `chance` counts at it too, and if all fail, the next beat comes after `every`.

- The fight begins when this choice finds an enemy. Keep `within` no larger than the reach of the abilities if the actor does not walk, or the first beat is wasted.
- It ends when no choice of the brain finds an enemy. Then the beats rest, and the choice uses nothing, also not for friends. Give healing outside a fight to a choice without `every`.
- Whoever goes from one target to the next in between goes on with the beat that runs.
- An order of a player neither begins nor ends a fight.
- A full save goes on with the beat that runs. After a save at a waypoint, or when a region is entered again, the beats rest.

## A beat on request

The command `begin_beats {who}` brings the next beat forward to the next decision, and the one after it comes a whole `every` later. `chance` counts as always, and several requests before the decision bring one beat. Nothing happens, without an error, while the beats rest, while the brain sleeps, or in a brain without `every`.
