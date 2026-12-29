# Item sets

An item set is a group of items that belong together, such as an armour of several pieces. Whoever wears some of them gets rules by their number. Item sets are lists in the folder `item_sets`, and an item names its own in `itemSet`. They have nothing to do with the [sets of weapons](equipment.md#layouts) that somebody changes between.

```json
[{ "id": "wolf", "steps": [
    { "pieces": 2, "gives": { "armour": { "rule": "attributes:change", "of": "armour", "add": 10 } } },
    { "pieces": { "least": 3 }, "gives": { "armour": { "rule": "attributes:change", "of": "armour", "add": 25 } } },
    { "pieces": { "least": 2 }, "gives": { "life": { "rule": "attributes:change", "of": "max_life", "add": 20 } } }] }]
```

```json
[{ "id": "wolf_piece", "isItem": true, "itemSet": "wolf" },
 { "id": "wolf_helmet", "inherits": "wolf_piece", "takes": { "head": 1 } },
 { "id": "fine_wolf_helmet", "inherits": "wolf_helmet", "setPiece": "wolf_helmet" },
 { "id": "wolf_coat", "inherits": "wolf_piece", "takes": { "chest": 1 } },
 { "id": "wolf_axe", "inherits": "wolf_piece", "takes": { "hand": 1 } }]
```

Two pieces give 10 armour and 20 life. With the third the 25 armour take the place of the 10, and the life stays. The two helmets are one piece, so the set has three.

## Fields

| Field | Type | Default | Meaning |
|---|---|---|---|
| `id` | id | required | The name. |
| `steps` | list | none | What its wearer gets. All steps that hold count at once. |
| `steps[].pieces` | whole number, or `{ "least": n, "most": m }` | required | The numbers of pieces with which the step holds, from 1 on. A number alone means exactly that many. Without `most` it also holds with more. |
| `steps[].gives` | object: name to [rule](rules.md) | none | The rules. |

- For steps that add to each other, write only `least`. For steps of which each is the whole bonus, write the number, or `most` too.
- A step that needs more pieces than there are is refused. Only items that name the set and have `takes` are pieces, so a parent without `takes` is none.
- What has a `stack` belongs to no set.

## Two items that are one piece

Items of one set with the same `setPiece` are one piece, such as a plain and a fine helmet. The name is free, and can also be the `id` of one of them, as in the example. An item without `setPiece` is a piece of its own under its `id`, also if it inherits from another.

- `setPiece` is inherited, and refused without an `itemSet`.
- Whoever changes one version for the other in one operation keeps the number of pieces.

## What counts as worn

- **A piece counts in whatever slot somebody wears it.** So it counts in a set of weapons that is not chosen, and also while its [`needs`](items.md#needs) fail and it does nothing itself. `wears(item)` is false for the first of these. Changing the set of weapons leaves the rules of the item set as they are.
- What is in the pack does not count, and neither does what is set into another item, such as a gem.
- Two items of the same definition count once, also if their modifiers differ, and so do two that are [one piece](#two-items-that-are-one-piece).
- The set can let the need of an item hold, also of one of its own pieces.
- A modifier or a rarity cannot name a set.

## The rules of a step

- They act for the wearer as the [rules of an item](items.md#rules-of-an-item) do. A step can give the same rules as a [modifier](item-modifiers.md#modifiers), but for `ore:weapon-harm` and `ore:weapon-number`, which are about one weapon and are refused. [`ore:harm-bonus`](harm.md#the-rule-oreharm-bonus) adds to all blows of the wearer, to the parts of harm that they have.
- They sleep while the wearer is dead and go on when they are back.
- **One of the pieces worn carries the rules,** and what they remember, such as a beat. They go on while other pieces are put on and taken off, and also in a save and in the record of whoever wears them. If that piece is taken off, sold or lost, its rules sleep, and those of another piece begin in the same step and stay there, also once the first is worn again. A piece that carries them again later goes on with what its rules remembered. An amount such as life is not cut by the change. A cooldown of an ability is kept by its user, so it goes on.
- An ability from a step is one of the wearer. An [action bar](ability-rules.md) does not show it for the slot in which the piece lies.
- A change of the item by [`upgrade_item`](item-modifiers.md#raising-an-item) leaves them as they are.
