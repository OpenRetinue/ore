# Rarities and modifiers

A rarity says how rare an item is and how many modifiers it gets. A modifier adds rules to an item, such as more life. They are lists in the folders `rarities` and `modifiers`. An item gets them when a [loot table](loot.md) draws it with a `level`, or by its own [`made`](#an-item-with-modifiers-of-its-own).

```json
[{ "id": "normal", "rank": 0, "weight": 8 },
 { "id": "magic", "rank": 1, "weight": 2, "leastItemLevel": 3, "counts": [{ "count": 1, "weight": 1 }, { "count": 2, "weight": 1 }] }]
```

```json
[{ "id": "of_beasts", "slot": "suffix", "fits": [["ring", "armour"]], "levels": { "least": 5, "most": 20 }, "family": "life",
   "rolls": { "amount": { "least": 10, "most": 25, "whole": true } },
   "gives": { "life": { "rule": "attributes:change", "of": "max_life", "add": "roll(amount)" } } }]
```

One item in five from level 3 on is magic and has one or two modifiers. A magic ring of level 5 to 20 can be one "of beasts", with 10 to 25 more life for its wearer.

First a rarity is drawn among those that the level allows, then a number from its `counts`, and then so many modifiers that fit. There are fewer if fewer fit.

## Rarities

| Field | Type | Default | Meaning |
|---|---|---|---|
| `id` | id | required | The name. |
| `rank` | whole number | required | Its place among the rarities. One that an item cannot have [gives way](#a-rarity-that-gives-way) to the next lower rank. |
| `weight` | number | 1 | How likely it is against the others. |
| `weightPerLuck` | number | 0 | What each point of luck adds to `weight`. It does not count for the weights that a loot entry lists. |
| `leastItemLevel` | whole number | 0 | The lowest item level that can have it. |
| `onlyNamed` | flag | false | Whether only an item has it that names it in `loot` or `made`, or whose loot entry lists it, such as for unique items. |
| `foundOnce` | flag | false | Whether each item is [found only once](#items-that-are-found-once) in it. |
| `else` | rarity id, or `{ "drawn": true }` | the next lower rank | What an item gets when this one [gives way](#a-rarity-that-gives-way). |
| `counts` | list of `{ "count": n, "weight": w }` | no modifiers | How many modifiers it gives, each number with its weight. |
| `luckScale` | number | 0 | By how much each point of luck raises the weights of the counts above 0, such as 0.01. |
| `mostPrefixes`, `mostSuffixes` | whole number | 1 | How many modifiers of each slot it can have. |
| `fillsFirst` | `prefix`, `suffix` | no order | The slot that its modifiers go into as long as one fits there and it has room. Only then do they go into the other, if that has room. |

- At level 0 the `counts` of a rarity give no modifiers.
- Luck is what the formula of the game gives, such as `killer.luck`. It is 0 without one, and where nobody is the killer, as in a store.
- Weights, levels and numbers are not below 0.

### A rarity that gives way

A rarity gives way if the item level is too low for it, if no item [that fits](loot.md#items-by-what-they-are) can have it, or if the item was [found once](#items-that-are-found-once) in it. The item then gets what `else` says:

```json
{ "id": "set", "rank": 3, "weight": 0, "leastItemLevel": 10, "onlyNamed": true, "else": { "drawn": true } }
```

- A rarity id names the one that takes its place. That one gives way in the same manner.
- `{ "drawn": true }` draws one for the item level by `weight` and luck, as where a loot entry lists none. Those that have given way already do not count.
- Rarities that lead back to each other by their ids and ranks are refused.
- If the level allows none of them, the item has no rarity. If it allows only some with `onlyNamed` and no item names them, an entry with `fits` gives nothing.

## Modifiers

| Field | Type | Default | Meaning |
|---|---|---|---|
| `id` | id | required | The name. |
| `slot` | `prefix`, `suffix` | required | Where it stands in the name of the item. |
| `levels` | whole number, or `{ "least": n, "most": m }` | every level | The item levels at which it appears. Either end can be left out. |
| `weight` | number, from 0 | 1 | How likely it is against the others that fit. With 0 it is never drawn. |
| `fits` | list of lists of marks | every item | The item needs a mark of each inner list. |
| `rarities` | list of rarity ids | every one | The rarities with which it appears. |
| `family` | text | none | Two modifiers of one family are never on one item. |
| `excludes` | list of families | none | Families that it keeps away, and that keep it away. Not its own. |
| `rolls` | object: name to a number, or `{ "least": a, "most": b, "whole": false }` | none | Numbers that are rolled once, when the item is made. With `whole` only whole ones. |
| `gives` | object: name to [rule](rules.md) | none | The rules that it gives the item. They act for its wearer, and read a roll as `roll(name)`. |

`roll(name)` gives an error anywhere but in `gives`, and only when it is read: loading does not find it.

## An item with modifiers of its own

`made` in a definition says what each of the item is made with, such as a named sword:

```json
{ "id": "oathkeeper", "inherits": "sword", "made": { "level": 12, "rarity": "unique",
  "modifiers": { "of_beasts": { "amount": 20 }, "sharp": { "damage": { "least": 5, "most": 8 } }, "swift": {} } } }
```

| Field of `made` | Type | Default | Meaning |
|---|---|---|---|
| `level` | whole number | that of the draw | Its item level. Where nothing is drawn, it is the least of its `loot.levels`, and at least 1. |
| `rarity` | rarity id | that of its `loot`, or drawn | Its only rarity, also for the tables that find it. |
| `modifiers` | object: modifier id to its rolls | none | The modifiers that it always has. A roll is a number, a range, or left out for the range of the modifier. |

- It counts however the item comes into the game, also by `holds`, a level or a command, and it wins over a loot entry.
- These modifiers count whatever their `weight`, `levels`, `fits` and `rarities` say, and a number can lie outside the range of its roll. Two that keep each other away are refused, and so are more than the rarity has slots for.
- The `counts` of the rarity come on top, in the slots that are left. With a rarity without `counts` the item has these modifiers and no others.
- `modifiers` of a [loot entry](loot.md#fields) has the same form and adds to them. For a modifier that both name, the entry counts.
- A definition that inherits takes one away with `null`: `"made": { "modifiers": { "swift": null } }`.
- What has a `stack` has no `made`.

## Raising an item

The command [`upgrade_item`](command-list.md#items) raises an item to the next higher rank, such as by a smith in a talk:

```json
{ "command": "upgrade_item", "who": "listener", "item": "sword" }
```

- The item stays the same one, in its place and with its name. It keeps its modifiers and what they rolled.
- A number is drawn from the `counts` of the new rarity that are more than it has, and the missing modifiers are drawn as for a new item, without luck. What its `made` names does not count.
- An item without a rarity counts as one of the lowest rank, or gets that one if it has `counts`.
- A rarity with `onlyNamed` is passed over. An item that names its own rarity and one that has a `stack` cannot be raised.
- The new modifiers act at once for whoever wears it. If its new size does not fit in its cell, it gets another one.
- It is [refused](refusals.md#items-and-trade), and stays as it was, if there is no higher rarity, if its item level is too low, if it finds no room, or if the game would no longer let its wearer put it on.
- The `needs` of an item come from its definition, so no modifier changes them.
- It costs nothing by itself. Ask first whether it can be paid, and give `take_item` after it: a refusal ends a talk, so nobody pays for what did not happen.

## Items that are found once

With `foundOnce` in a rarity, tables find each item only once in a game in that rarity, such as unique items. `foundOnce` in the `loot` of an item says it for that item, and `false` there takes it out.

- An item counts as found as soon as it is drawn, also after a load. What lies in a chest that nobody opens again is lost.
- After that, an entry with `fits` gives another item, or the rarity gives way. An entry that names the item gives it in the rarity that takes the place, or nothing if it has only this one.
- An `amount` gives one. An `endless` item of a store runs out.
- An item with `made` also counts as found when it is created by name, such as a reward. By name it can be created again and again.
- An item that is raised to such a rarity does not count as found.

What an item was made with stays with it.
