# Harm kinds

A kind of harm is a name for what a blow or an effect does, such as slashing or fire. It says how much of it a target resists and how much more its source deals. The files are lists of kinds in the folder `harm`, which a game can leave out.

```json
[{ "id": "physical", "resisted": "physical_resistance", "dealt": "physical_damage", "most": 0.75 },
 { "id": "slashing", "of": "physical", "resisted": "slashing_resistance" }]
```

Somebody with a `physical_resistance` of 0.1 and a `slashing_resistance` of 0.4 resists half of all slashing.

## Fields

| Field | Type | Default | Meaning |
|---|---|---|---|
| `id` | id | required | The name of the kind. |
| `of` | kind id | none | The family that it belongs to, which can belong to another one. |
| `resisted` | formula | 0 | The share that the target resists, where 1 is all. Below 0 the harm grows. |
| `dealt` | formula | 0 | The share that the source deals more. |
| `most` | formula | that of the closest family | The most that can be resisted, whatever rules add. |
| `least` | formula | that of the closest family | The least that is resisted. With 0, nothing makes the harm grow. |

- `dealt` reads the source and the others read the target, all without a role.
- The shares of a kind and of all its families add up. The [limits of the game](combat.md#limits-of-resistance) come last.
- A source that is gone deals no more.
- If the folder has any kind, only kinds of the folder and of the game's code can be named. With an empty folder any name goes, so a slip is not found.

## Harm without a blow

Harm that comes from a rule or the command [`harm`](command-list.md) is no blow. `dealt`, the resistance and rules of the target such as `ore:absorbs` count. The chance to hit, avoidance, critical blows, armour and `ore:harm-bonus` do not.

Whoever gave a rule is its source. So a poison kills for whoever gave it, also when they have walked away. The killer gets the [drops](entities.md#drops) and the experience.

## The rules ore:harm-over-time and ore:heal-over-time

Poison, burning, bleeding, a potion and the healing of a troll. For one with a name, or one that also slows, use a [status](statuses.md) with such a dose.

```json
{ "rule": "ore:harm-over-time", "kind": "poison", "amount": "2 + source.power", "every": 1, "seconds": 6 }
```

| Field | Type | Default | Meaning |
|---|---|---|---|
| `amount` | formula | required | How much at each beat. Reads whoever has it without a role, and who gave it as `source`. |
| `kind` | id | none | The kind of harm. Only for harm. |
| `what` | text | `life` | The amount that is given, such as `mana`. Only for healing. |
| `every` | seconds above 0 | 1 | The time between two beats. The first comes after as long. |
| `beatsAtStart` | flag | false | Whether each beat comes at the start of its `every`, so the first comes at once and none at the end. |
| `seconds` | seconds above 0 | as long as its owner lives | How long it lasts. |
| `stack` | text | the kind, `what` or the name of the rule | Doses with the same name meet each other, also harm and healing. |
| `again` | see below | `renews` | What a dose does that meets another one. |

| `again` | What happens |
|---|---|
| `renews` | The same dose gets its whole time again and counts for its new giver. One with other numbers takes the place of the present one, also if it is weaker. |
| `adds` | Each goes on by itself, without a limit. |
| `refuses` | The second does nothing. |
| `keepsStronger` | As `renews`, but one that does less a second is refused. |
| `extends` | Only for healing. What is left and the new dose are added up, and so are their times. |
| `joins` | Only for healing. What is left is added to the new dose and comes at its pace, so the end moves back. |

- The amount is worked out once, when the dose is given. If nobody gave it or they are gone, each name of the `source` is 0.
- What its giver deals more of the kind counts as it is given. What its owner resists counts at each beat, as they are then.
- With `beatsAtStart` three beats of a second come after 0, 1 and 2 seconds, and without it after 1, 2 and 3. The first comes in the next step. If `seconds` is no multiple of `every`, there is one beat more than without it.
- A dose that takes the place of another begins its beats anew, with `beatsAtStart` by one at once. The same dose again keeps the beats.
- With `extends` and `joins` the beat begins anew. A dose without `seconds` goes on beside the other.
- With `joins` a new dose of 0 changes nothing.
- While its owner is away, its time stands still.
- It goes on while its owner is down, and ends when they die. In the `rules` of an entity it sleeps while they are dead.
- Formulas read what healing still brings as `life_coming`, or `mana_coming` for an amount `mana`. Healing without `seconds` does not count.

## The rule ore:harm-bonus

Its owner, or whoever wears it, does more with their blows while a condition holds:

```json
{ "rule": "ore:harm-bonus", "share": 0.5, "when": "behind" }
```

| Field | Type | Default | Meaning |
|---|---|---|---|
| `kind` | id | every kind | The kind of harm, with those that belong to it. |
| `adds` | number | 0 | What it adds to each part, before `share`. |
| `share` | number | 0 | What it adds as a share, 0.5 for half as much again. |
| `when` | condition | always | When it counts. Reads the `source` and the `target` of the blow, with `behind`, `bearing`, `height` and `distance`. |
| `from` | `[x, y, z]` | none | Set by the engine on a shot. Leave it out. |

It counts before resistance. A shot carries the bonuses that its user had as it left.

The shares of several rules add up. A `when` that names a `source` who is gone does not hold.

## The rule ore:absorbs

A shield with a life of its own: it takes the harm of its owner, or of whoever wears it, until it is used up. See [a ward on an ally](how-to-abilities.md#a-ward-on-an-ally-that-takes-harm).

```json
{ "rule": "ore:absorbs", "amount": "20 + 5 * source.level", "kind": "fire" }
```

| Field | Type | Default | Meaning |
|---|---|---|---|
| `amount` | formula | required | How much it takes in all, worked out once. Reads its owner without a role, and who gave it as `source`. |
| `kind` | id | every kind | The kind of harm, with those that belong to it. |
| `share` | number | 1 | The share of the harm that it takes, above 0 and up to 1. |

- It takes what is left after avoidance, resistance and armour, also of harm without a blow.
- If nobody gave it or they are gone, each name of the `source` is 0.
- A push stays as it is.
- Several are used up in the order in which they came. To let only the newer or the stronger count, give it with a [status](statuses.md#fields).
- In a status, `renews` fills the shield up again, and `restartsTime` only begins its time anew.
- Formulas read what all shields of somebody still take as `shield_left`.

## The rule ore:shares-harm

Whoever gave the rule takes a share of what harms its owner. See [one who takes harm for the others](how-to-abilities.md#one-who-takes-harm-for-the-others).

```json
{ "rule": "ore:shares-harm", "share": "0.2 + 0.02 * source.level" }
```

| Field | Type | Default | Meaning |
|---|---|---|---|
| `share` | formula | required | How much they take, above 0 and up to 1. Asked at each harm. Reads whoever is harmed without a role, and whoever takes the share as `source`. |

- Each resists by themselves. Of a blow of 100, an owner who resists half and shares half loses 25, and a helper who resists nothing loses 50. The armour of the helper does not count.
- Harm of which the owner would feel nothing is not passed on.
- Several helpers take their shares one after the other, each of what the one before has left. Beside a shield of `ore:absorbs`, the one that came first counts first.
- The attacker counts as the source of both.
- It is passed on once, and no ability with `on` of `harmed` answers it.
- A helper who is down, dead or away takes nothing, and the owner takes all of it.
- If the helper cannot take their part any more, such as one whom nothing can harm, it comes back to the owner. Once they are removed from the world, the rule ends.
- To take the whole blow in place of somebody, use [`abilities:guarded`](ability-rules.md#abilitiesguarded).

## The rule ore:invulnerable

Nothing harms, strikes or kills its owner, such as somebody in a scene. They can still harm others. It has no fields:

```json
{ "id": "ward", "rules": { "safe": { "rule": "ore:invulnerable" } } }
```
