# Loot

A loot table says what lies in a chest, falls from an enemy, fills a store or comes out of a spawner. The files are lists of tables in the folder `loot`.

```json
[{ "id": "bandit", "pools": [
  { "entries": [{ "item": "coin", "amount": { "least": 3, "most": "5 + level" } }] },
  { "chance": 0.25, "entries": [{ "item": "sword", "weight": 3 }, { "item": "bow" }, { "table": "gems" }] }] }]
```

A bandit always has coins, and one time in four also a sword, a bow or what the table `gems` gives.

## Fields

A table has an `id` and `pools`. Its pools are drawn one after the other, each by itself.

| Pool | Type | Default | Meaning |
|---|---|---|---|
| `entries` | list of entries | required | One of them is drawn. |
| `when` | condition | always | Whether the pool counts. |
| `chance` | formula | 1 | The probability from 0 to 1 that anything is drawn. Less counts as 0 and more as 1. |
| `times` | amount | once | How many times an entry is drawn, each time from all of them. |

| Entry | Type | Default | Meaning |
|---|---|---|---|
| `item` | entity id | none | The item. |
| `table` | loot table id | none | Another table, which is drawn in full. For several draws use `times`. |
| `fits` | list of lists of marks | none | [What the item has to be](#items-by-what-they-are). |
| `amount` | amount | 1 | How many of the item. |
| `piles` | amount | as few as `stack` allows | In how many piles of about the same size the `amount` comes. Not with a level. |
| `weight` | formula | 1 | How likely it is beside the others: 2 is twice as likely as 1, and 0 is never. |
| `when` | condition | always | Whether the entry counts. |
| `level` | formula | none | The item level, rounded down. A result below 0 counts as 0. With it, the item gets a [rarity and modifiers](item-modifiers.md#rarities-and-modifiers). |
| `rarity` | object: rarity id to weight | all that the level allows | The rarities that it can have. One that the level does not allow [gives way](item-modifiers.md#a-rarity-that-gives-way). Needs `level` or `levels`. |
| `modifiers` | object, as in [`made`](item-modifiers.md#an-item-with-modifiers-of-its-own) | none | Modifiers that it always has, besides those of its definition. Needs `level` or `levels`. |
| `levels` | amount | every level | With `fits`: the item levels, of which the item has to have one. |
| `orNearest` | `below`, `any`, `none` | `below` | With `fits`: what counts if no item has one of the `levels`. |
| `endless` | flag | false | Whether a [store](trade.md#goods-that-never-run-out) never runs out of it. Only in the table of a store. |

An entry has one of `item`, `table` and `fits`. One without any gives nothing, as in `{ "weight": 4 }`.

An **amount** is an object with `least` and, unless it is the same, `most`. Both are formulas and give a whole number up to 1,000,000. Each number between them is as likely. A fraction is cut off, below 0 is 0, and a `most` below `least` counts as `least`.

## What the formulas read

Names without a role are those of whoever holds the table, such as `level` for the level of a bandit. A table for `drops` or `drop_loot` also reads the `killer`, and one for a store the `visitor`. What it reads of somebody who is not there, such as the `killer` after a fall, is 0. A formula that gives no finite number is an error, and nothing is drawn.

## Where a table is used

| Where | What happens |
|---|---|
| [`holds`](entities.md#holds) of an entity | It has the items from the start. |
| [`drops`](entities.md#drops) of an entity | They lie beside it when it dies. |
| The command [`drop_loot`](command-list.md#things-and-spawners) | They lie around a place. |
| `table` of a [spawner](spawners.md) or a wave | One draw for each that is made. Only the first thing drawn counts, and its amount and level do not. If it gives nothing, nothing is made in that try. |
| The [stock](trade.md#the-stock) of a store | It fills a group of goods. |

- A `when` is asked at each draw. What a chest holds stays when the condition changes.
- A table sets no fact. For something that drops only once, let a trigger set the fact that its `when` reads.
- Tables cannot lead back to themselves.
- To see how often a table gives what, let the game [draw from it many times](../programming/setup.md#the-odds-of-a-loot-table).

## Items by what they are

With `fits` a new item needs no change of the tables. This entry gives a melee weapon of about the level of whoever holds the table:

```json
{ "fits": [["melee"], ["weapon"]], "levels": { "least": "level - 2", "most": "level + 2" } }
```

The item has to have a mark of each inner list. Only items with the member `loot` are found, so no key of a quest lies in a chest by chance:

```json
[{ "id": "weapon", "marks": ["weapon", "melee"], "loot": { "levels": { "least": 8, "most": 16 } } },
 { "id": "long_sword", "inherits": "weapon", "isItem": true, "loot": { "weight": 2 } }]
```

| Field of `loot` | Type | Default | Meaning |
|---|---|---|---|
| `levels` | number, or `{ "least": n, "most": m }` | every level | The item levels at which it is found. |
| `weight` | number | 1 | How likely it is against the others that fit. |
| `rarity` | rarity id | none | The only rarity that it has, such as for a named sword. |
| `foundOnce` | flag | as its rarity says | Whether it is found [only once in a game](item-modifiers.md#items-that-are-found-once). |

A general kind that is never found itself, such as `weapon`, leaves out `isItem`.

How an item is chosen:

1. A level is drawn from `levels`, or is what `level` gives.
2. Among the items that fit and name no rarity, one is chosen by `weight`. The item level is the drawn level, moved into the levels of the item unless `level` gave it.
3. A rarity is drawn. If the entry lists rarities, its weights count, whatever the level. Otherwise it is one that the item level allows, or the drawn level if step 2 found no item.
4. If items that fit name this rarity, one of them is given instead. For a rarity that the entry lists, the level of the item from step 2 does not matter, but a `level` does.
5. Otherwise the item from step 2 gets the rarity, unless its level is too low or the rarity is `onlyNamed`. Then the rarity [gives way](item-modifiers.md#a-rarity-that-gives-way), and steps 4 and 5 are repeated with the next one for the same item.

So the share of a rarity follows the levels of the items, however wide the range is.

If no item has one of the `levels`, `orNearest` counts: `below` takes the items whose levels end the least below, `any` the nearest on either side, and `none` gives nothing. An item that has one of them goes first, also if it names a rarity that comes later.

Without `level` and `levels` the item has no level and no rarity, and one that names a rarity is not found. An `amount` gives several of the one item that was drawn, each with modifiers of its own. For different ones use `times`.
