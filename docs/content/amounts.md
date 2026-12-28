# Amounts

An amount is a number from 0 to a maximum that somebody can have and spend, such as mana or fury. The files are lists of amounts in the folder `amounts`, and an [entity](entities.md#amounts) lists those that it has in its member `amounts`.

```json
[{ "id": "mana", "most": "intellect * 2", "regains": "intellect / 5", "pause": 2 },
 { "id": "fury", "most": 100, "starts": 50, "regains": -10 }]
```

Mana comes back once nothing was spent for 2 seconds. Fury fades by 10 a second.

## Fields

| Field | Type | Default | Meaning |
|---|---|---|---|
| `id` | id | required | The name. `life` is taken. |
| `most` | formula | required | The maximum. |
| `starts` | number | the maximum | How much a new entity has. |
| `regains` | formula | none | How much comes back per second. Below 0 it is taken. |
| `pause` | formula, seconds | 0 | How long nothing comes back after some was spent. |
| `beat` | seconds above 0 | 1 | The time from one beat to the next. A shorter one gives less at a time and as much in all. |

- The formulas read whoever has the amount, without a role.
- The maximum follows the attributes that it reads.
- A group can have an amount too, such as the money of a party.
- The beats count from the first loss, and those in the pause give nothing. So the first that gives something comes up to a `beat` after the pause: with a pause of 2 and a `beat` of 1, 3 seconds after a single loss.
- `pause` does not hold back a `regains` below 0.
- `pause` is asked anew at each beat.
- A `beat` is rounded to a step of the world, and is one step at least.
- Whoever is away at their beat waits for the next one.
- The dead and the away get nothing back, and do not get it later.
- An ability can [answer](ability-reactions.md#amounts-that-run-out-or-fill-up) that an amount has run out or is full.

## An amount in a formula

`amount(gold)` is how much gold somebody has, as in `target.amount(mana)` or `activator.amount(gold) >= 50`. In a [talk](talks.md) it is `speaker_amount("gold")`.

- What they do not have themselves is that of their group, or of whoever carries them. If none has it, it is 0.
- For life use `life_share`, from 0 to 1. What still comes [over time](harm.md#the-rules-oreharm-over-time-and-oreheal-over-time) is `mana_coming`.
- `most` cannot read its own amount, also not through an attribute. The second is not found at load.
- The `while` of a rule, the needs of an item and an attribute with `gives` cannot read it, since nothing tells when it changes.

## Life that comes back

The file `combat/life.json` holds one object. Without it, only what rules give comes back.

```json
{ "regains": "is_down ? 0 : max_life * 0.01", "pause": 5 }
```

| Field | Type | Default | Meaning |
|---|---|---|---|
| `regains` | formula | none | How much life comes back per second. Below 0 counts as 0. |
| `pause` | formula, seconds | 0 | How long nothing comes back after some life was lost. |
| `beat` | seconds above 0 | 1 | As for an amount. |

- Harm to somebody who is down begins the pause anew. To count from the fall alone, write `"regains": "seconds_since_down < 5 ? 0 : max_life * 0.01"`.
- `seconds_since_down` is infinite for whoever never went down, so compare it and do not calculate with it.
- `seconds_since_down` is forgotten when their region is left.
- Whoever is down stands up once enough life came back. The dead get nothing.

## The rule amounts:fill

Fills an amount of its owner and ends at once:

```json
{ "rule": "amounts:fill", "amount": "life", "wakes": true }
```

| Field | Type | Default | Meaning |
|---|---|---|---|
| `amount` | text | required | An amount, or `life`. The owner has to have it. |
| `wakes` | flag | false | Whether somebody who is down stands up. Only with `life`. The dead stay dead. |

The command `fill {who} {amount}` does the same to a role or a thing of a level, but wakes nobody.
