# Attributes and growth

An attribute is a number that every entity has, such as a strength, the most life or a resistance. Formulas read it by its id. The files are lists of attributes in the folder `attributes`.

```json
[{ "id": "strength", "is": 10, "least": 1, "most": "level * 4" },
 { "id": "level", "is": 5 },
 { "id": "max_life", "is": "50 + strength * 3" }]
```

Everybody has a strength of 10, which nothing raises above 20 at level 5, and life that follows it.

## Fields

| Field | Type | Default | Meaning |
|---|---|---|---|
| `id` | id | required | The name. For formulas it has letters, digits and underscores, and is not the name of something else. |
| `is` | formula | required | The start, before ranks and rules. |
| `least` | formula | none | The least that it can be, whatever rules add. |
| `most` | formula | none | The most that it can be. It wins over `least`. |
| `grows` | object | none | How it rises [with experience](#growth-with-experience). |
| `buy` | object | none | How points raise it, see [buying ranks](#buying-ranks). |
| `gives` | list of rules | none | [Rules](#skills-that-give-rules) that its owner has while it is above 0. |

### Two values

`strength` is the current value, with what rules add. `base(strength)` is the value without them.

- Inside `is`, every name gives its base value when a base value is worked out.
- The start comes first, then the level and the bought ranks, then what rules add, then `least` and `most`.
- Formulas read the owner without a role, and a fact of the owner as `owner.mood`. Facts of the world and functions such as `wears(item)`, `holds(item)` and `has_mark(mark)` work too.
- Attributes cannot lead back to themselves, also not through rules that change them. Reading `base(...)` in one of these places breaks the circle.
- An attribute `luck` of a mod is `my_mod.luck` in formulas.

## Per-entity attribute values

An [entity](entities.md#attributes) sets values of its own, as a number, a formula or an object with `is`, `least` and `most`:

```json
{ "id": "troll", "attributes": { "strength": 25, "level": { "is": 14, "most": 20 } } }
```

A number stands for `is`, and is laid over an inherited object without changing its `least` and `most`.

## The rule attributes:change

Changes the current value of an attribute of its owner, or of whoever wears the item, is in the volume or belongs to the group that has the rule:

```json
{ "id": "belt", "isItem": true, "rules": { "strong": { "rule": "attributes:change", "of": "strength", "add": "level", "share": 0.5 } } }
```

| Field | Type | Default | Meaning |
|---|---|---|---|
| `of` | attribute id | required | The attribute. |
| `add` | formula | none | Added first. |
| `share` | formula | none | The shares of all rules are added up: 0.2 and 0.3 make half as much again. |
| `factor` | formula | none | Multiplies the result then. |
| `atLeast` | formula | none | A least value. The highest of all counts. |
| `atMost` | formula | none | A most value. The lowest of all counts. |
| `set` | formula | none | Replaces all of that. |
| `priority` | whole number | 0 | Which `set` wins: the highest, and of equal ones the last. |

The formulas read whoever has the attribute, without a role.

## Growth with experience

With `grows` the value is a whole level.

```json
[{ "id": "level", "is": 1, "grows": { "experience": [0, 100, 300, 700] } },
 { "id": "melee", "is": 1, "grows": { "experience": [0, 10, 20], "rate": "talent" } },
 { "id": "talent", "is": 0.5 }]
```

| Field of `grows` | Type | Default | Meaning |
|---|---|---|---|
| `experience` | list of numbers | required | The whole experience that each level takes, from 0 on, each more than the one before. |
| `first` | whole number | 1 | The number of the first level, 0 or more. |
| `rate` | formula | 1 | By what all experience that the owner gains is multiplied. |

- Only entities with `"learns": true` gain experience.
- `is` is the level where the owner begins. 19.5 is half of the way from 19 to 20.
- The command [`gain_experience {who} {attribute} {amount}`](command-list.md) gives some.
- What goes beyond the last level is lost.

### Experience in formulas

`experience(level)` is the whole experience in an attribute, and `progress(level)` the part of the way to its next level, 1 at the last one.

Experience can be 0, and dividing by it fails in play. Write `max(1, experience(level))`.

## Buying ranks

With `buy`, points raise an attribute one rank at a time. Only entities that learn can buy.

```json
[{ "id": "skill_points", "is": "level - 1" },
 { "id": "cleave", "is": 0, "most": 4, "buy": { "most": 2, "costs": { "skill_points": "rank" } } },
 { "id": "thunder", "is": 0, "buy": { "costs": { "skill_points": 1 }, "needs": [
   { "if": "base(cleave) >= rank", "reason": "needs_cleave" }] } }]
```

| Field of `buy` | Type | Default | Meaning |
|---|---|---|---|
| `most` | formula | no end | The most ranks that can be bought. Rules can lend more, up to the `most` of the attribute. |
| `costs` | object: attribute id to formula | none | What a rank costs, in attributes that are the points. Below 0 it gives points back. |
| `needs` | list of `{ "if", "reason" }` | none | What has to hold as the rank is bought: a condition, and the [reason](things.md#what-the-fields-read) that is told if it fails. |

- `rank` is the rank that is asked for, from 1. Only `costs` and `needs` can read it.
- `costs` and `most` read base values. `needs` reads current ones, and `base(...)`.
- A cost and `most` are cut to whole numbers. A cost that is no number, such as after a division by 0, keeps the rank from being bought.
- The points attribute says how many somebody got in all. All bought ranks are taken off by themselves, at what they cost now, so the points left can fall below 0 if a cost rises with `level`. Points that an item lends do not count.
- What was bought stays, also if its needs fail later.

## Skills that give rules

```json
{ "id": "vigour", "is": 0, "buy": { "costs": { "skill_points": 1 } },
  "gives": [{ "rule": "attributes:change", "of": "max_life", "add": "10 * vigour" }] }
```

- They count for whoever learns, or has the attribute among their own `attributes`. An item that lends the attribute gives nobody its rules.
- While the attribute is 0 the rules sleep.
- Such an attribute can depend only on attributes, `experience(...)`, `progress(...)`, facts of the world and of the owner, `wears`, `holds` and `has_mark`. `life_share`, `amount(...)` and names such as the hour are refused.

## The rule growth:on-level

Attaches rules to its owner when they reach a higher level. Several levels at once count once.

```json
{ "id": "learner", "learns": true, "rules": { "restore": { "rule": "growth:on-level", "of": "level", "attach": [
  { "rule": "amounts:fill", "amount": "mana" }, { "rule": "amounts:fill", "amount": "life" }, { "rule": "things:end-cooldowns" }] } } }
```

| Field | Type | Default | Meaning |
|---|---|---|---|
| `attach` | list of rules | required | The rules. Each stays by itself. |
| `of` | attribute id | any attribute | The attribute whose level counts. |

## Earning experience

In a game that turns it on, fights give experience by these fields:

| Where | Field | Type | Meaning |
|---|---|---|---|
| entity | `worth` | formula | The experience that it brings as a foe, as in `50 * level`. |
| weapon | `trains` | attribute id | What whoever strikes with it gains in. |
| armour | `trainsWhenHarmed` | attribute id | What its wearer gains in when a foe harms them. |
| [ability](abilities.md#fields) | `trains` | attribute id | What its user gains in by harm and healing, in place of the weapon's. |

- Harm and healing give a share of the foe's `worth`, as large as the share of the full life that was lost. Each foe pays its worth at most once in each way.
- A dead foe also pays its `worth` to those who harmed it, by their share of the harm, in the attribute that the game names, by default `level`. A group splits its part among members who learn and are near, by default within 40 m.
- What an ability summoned is worth nothing. Its harm counts for whoever summoned it, and trains only the `trains` of that ability.
- Harm to oneself trains nothing.
- Healing gives a share of what the harm that it heals was worth.
- Harm by somebody who does not learn is left out, unless somebody in their group does. A death without harm pays the side of the killer.
- Several pieces of armour split what their wearer gains.
- Harm and healing over time count for whoever gave them, or renewed them last.
- The dead and the away gain nothing.
- `trains` needs an attribute with `grows`.

The rule `growth:earn` turns this on for the world. The game attaches it, and content does not.

### `growth:share`

Gives experience to the group of its owner, split evenly among those who can gain, wherever they are, and ends at once. The command `share_experience {who} {attribute} {amount}` does the same.

| Field | Type | Default | Meaning |
|---|---|---|---|
| `attribute` | attribute id | required | What it trains. |
| `amount` | number | required | How much in all, 0 or more. |
