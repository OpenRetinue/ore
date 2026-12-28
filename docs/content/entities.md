# Entities

An entity is anything that is in the world: a person, a chest, a door, an arrow, a coin or a party. Its definition says what it is when it is made. Definitions are lists in the folder `entities`.

```json
[{ "id": "actor", "body": { "radius": 0.4, "height": 1.8 }, "amounts": ["life"] },
 { "id": "wolf", "inherits": "actor", "marks": ["beast"], "attributes": { "level": 2 }, "worth": "50 * level",
   "drops": [{ "item": "pelt" }, { "table": "purse" }] }]
```

A wolf has a body and life, is of level 2, and leaves a pelt and what the table `purse` gives.

An entity comes into the world by a [level](levels.md), a [spawner](spawners.md), the command [`spawn`](command-list.md#things-and-spawners), an [ability](ability-effects.md), or the `holds` and `drops` of another.

## Fields

An entity has at most one of `body`, `volume`, `projectile`, `isItem` and `isGroup`.

| Field | Type | Default | Meaning |
|---|---|---|---|
| `id` | id | required | The name. |
| `inherits` | id or list of ids | none | [Its parents](format.md). |
| `formerIds` | list of ids | none | [Ids that it had before](format.md#former-ids). |
| `marks` | list of ids | none | [What it is](#marks). |
| `body` | `{ "radius": r, "height": h }` | none | [The space it takes up](entity-bodies.md#body), in metres. |
| `hitbox` | object | its `body` | [Where shots and areas reach it](entity-bodies.md#hitbox). |
| `clipHitboxes` | id, or object | none | [Boxes that take the place of its `hitbox` in some clips](clip-hitboxes.md). |
| `boundingRadius` | number above 0 | none | [From how far areas reach it](entity-bodies.md#bounding-radius). |
| `attachmentPoints`, `attachmentPoint` | object, text | none | [Where shots leave](entity-bodies.md#attachment-points). |
| `volume` | object | none | [A space without a body](entity-bodies.md#volume), such as a trap. |
| `projectile` | object | none | [How it flies](entity-bodies.md#projectile), such as an arrow. |
| `falls` | object | none | [As what box it falls](props.md#a-prop-that-falls-as-a-body) that a scene drops. |
| `isItem` | flag | false | Whether it is an [item](items.md). |
| `isGroup` | flag | false | Whether it is a [group](groups.md), such as a party or a pack. |
| `death` | object | the clip of dying | [What becomes of its body](#death). |
| `rules` | object: name to rule | none | [What it does and has](rules.md). |
| `facts` | object: fact id to value | none | [Facts](#facts) that begin otherwise. |
| `attributes` | object: attribute id to formula | none | [Attributes](#attributes) that are otherwise. |
| `amounts` | list of amount ids | none | [What it has](#amounts), such as `life` and mana. |
| `learns` | flag | false | Whether it gains [experience](attributes.md#growth-with-experience), in all attributes that grow. |
| `worth` | formula | none | The experience that it brings as a foe. |
| `weapon` | object | none | [What its blows do](items.md#the-numbers-of-a-weapon) while it holds no weapon. |
| `equipment` | layout id | none | [The slots](equipment.md) in which it wears things. |
| `holds` | list | none | [What it has from the start](#holds). |
| `drops` | list | none | [What lies beside it](#drops) once it has died. |
| `stack`, `takes`, `needs`, `use`, `becomes`, `value`, `loot`, `made`, `trains`, `trainsWhenHarmed` | | | Only for [items](items.md#fields). |

- A definition that inherits changes single members of an object, and replaces a list whole. `null` removes a member.
- `worth` reads the entity alone, without a role. It goes to whoever harms it, by the harm, to whoever it harms, and to those who have killed it. What an ability made is worth nothing, and a result below 0 counts as 0.
- A game can add fields of its own.
- After the load of a full save an entity keeps the body, the rules and the numbers that it was made with. A change of its definition shows only in what is read from it later, such as its `value`. The load is refused if somebody lacks an amount that their definition now has.

## Marks

A mark is a word of your own that says what something is. It exists once a definition has it. Formulas ask with `has_mark(beast)`, and for items with `wears(heavy)` and `holds(key)`, which also take the id of an item.

An item that inherits from another does not count for `holds` or `wears` of its parent. Give the family a mark for that.

## Rules

`rules` says what an entity does and has, such as being usable. The key is a name of your own, and `rule` says the kind. How to write, change and switch off a rule is in [rules](rules.md).

## Facts

`facts` gives start values to [facts](facts.md) that are `"of": "actor"`, as in `"facts": { "mood": "angry" }`.

## Attributes

Each value is a number, a formula, or an object with any of `is`, `least` and `most`, as in `"attributes": { "strength": 18, "speed": { "most": 4 } }`. It replaces what the [attribute](attributes.md) says, for this entity. The formulas read the entity alone, without a role.

Whoever has an attribute here, or `learns`, also gets the rules that the attribute gives. Items do not.

## Amounts

Each [amount](amounts.md) begins at its start value. `life` is in no file, can always be named and begins full. What has it can be harmed and die. What does not name it cannot, also with a body.

The list of a child replaces that of its parent, so a hero with mana writes `"amounts": ["life", "mana"]`.

## Holds

```json
{ "id": "archer", "inherits": "actor", "equipment": "human",
  "holds": [{ "item": "bow", "worn": true }, { "item": "arrow", "amount": 20 }, { "table": "purse" }] }
```

| Field | Type | Default | Meaning |
|---|---|---|---|
| `item` | entity id | none | The item. |
| `table` | [loot table](loot.md) id | none | A table to draw from. An entry has either this or `item`. |
| `amount` | whole number, from 1 | 1 | How many of the item. |
| `worn` | flag | false | Whether the item is worn, in the first free slots that fit. |
| `slots` | list of slot names | none | The slots in which it is worn. For an item that takes several, one is enough. |

- What is worn needs a slot in the `equipment` of its holder, and is one pile at most.
- What has no room falls to the ground beside the holder. If the holder stands nowhere, it is lost.
- Nothing can hold itself, also not by way of others or of a table that can draw it by its marks. An entry with `level` or `levels` is not looked at.

## Drops

`drops` is drawn when somebody dies, so the living carry nothing of it. Use `holds` for what they wear and for a chest.

| Field | Type | Default | Meaning |
|---|---|---|---|
| `item` | entity id | none | The item. |
| `table` | [loot table](loot.md) id | none | A table to draw from. An entry has either this or `item`. |
| `amount` | whole number, from 1 | 1 | How many of the item. |

- The formulas of the table read the dead without a role, and the `killer`, such as `1 + killer.luck`. Poison kills for whoever gave it. Without a killer each name that reads them is 0. If a formula divides by it, that is an error and nothing is dropped.
- It drops once, also if somebody comes back to life and dies again.

## Death

| Field | Type | Default | Meaning |
|---|---|---|---|
| `kind` | `clip`, `ragdoll`, `remove` | `clip` | It lies as the clip of dying ends, falls limp, or is removed after a while with all that it holds. |
| `skeleton` | [skeleton](entity-bodies.md#skeletons) id | none | The bones it falls with. Required for `ragdoll`, and not for `remove`. With `clip` they are for somebody who goes limp alive. |
| `settleSeconds` | number above 0 | 6 | For `ragdoll`: how long it falls at most. |
| `removeAfterSeconds` | number | 0 | For `remove`: how long it lies before. |
| `removeSpreadSeconds` | number up to `removeAfterSeconds` | 0 | For `remove`: how much earlier or later it goes at most, so that not all go at once. |

- Times are at most 86400 seconds. A [volume with life](entity-bodies.md#a-volume-with-life) has `clip` or `remove`.
- Coming back to life ends a removal. What was dropped stays. The time goes on while the body is away.
- A body that falls over an edge keeps its place at the edge, so that it can be looted and revived. Whoever is revived stands up there.
- 32 bodies fall at once at most, unless the game says otherwise. The living who are limp count too. Any more lie as the clip ends.

## `entities:transient`

Whoever has this rule is there for the moment only. It has no fields: `"rules": { "extra": { "rule": "entities:transient" } }`.

- No save at a waypoint has them, and they are gone for good once their region goes, also if they have a name.
- Nobody gets experience for them, and they drop nothing. What they hold can still be taken.
- The same is so of what they summon or leave with abilities, of what they hold, and of what they lay down. An item is an item like any other once somebody else has it.
- [Triggers](triggers.md) and quests hear of their death as of any other.
