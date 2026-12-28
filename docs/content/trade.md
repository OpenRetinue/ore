# Trade

What items are worth, and what they cost with somebody who trades. An item has a `value`, and a trader has the rule `items:store` in the folder `entities`.

```json
[{ "id": "sword", "isItem": true, "value": "10 + 4 * item_level + 100 * rarity_rank" },
 { "id": "smith", "inherits": "villager", "rules": { "store": { "rule": "items:store",
   "price": { "gold": "item.value * (1.5 - visitor.charm / 100)" },
   "pays": { "gold": "item.value * 0.5" },
   "stock": { "blades": { "table": "smith_blades", "takes": "blade" } } } } }]
```

The smith sells what their loot table gives and buys blades at half their value. `gold` is an [amount](amounts.md) that the visitor or their group has.

## What an item is worth

`value` is a formula, or an object with one for each amount, such as `{ "gold": 100, "iron": 5 }`. All items of a game have the same of these two forms. An item without it is worth 0, and so is one in an amount that its `value` does not name. A result below 0 counts as 0, and what an item holds does not count.

| Name | Meaning |
|---|---|
| `item.value` | The single value, in a price. |
| `item.value_in(iron)` | The value in one amount. |
| `item.item_level`, `item.rarity_rank` | The [level and the rank of the rarity](item-modifiers.md) of the item, 0 without one. |
| `item.traded_for`, `item.traded_for_in(gold)` | What was paid for one in its [last trade](#buying-back), else 0. |

The formula of a `value` reads the item alone, without a role: `item_level`, not `item.item_level`.

## The rule items:store

| Field | Type | Default | Meaning |
|---|---|---|---|
| `price` | object: amount id to formula | sells nothing | What a visitor pays for one item. |
| `pays` | object: amount id to formula | buys nothing | What a visitor gets for one item. |
| `stock` | object: name to group | all that it carries | [What it has](#the-stock). |

- It has `price`, `pays` or both. Their formulas read `item`, `store` and `visitor`, always with the role in front.
- Prices are whole numbers, rounded once for all that change hands together: `price` up and `pays` down. Ten nails at 0.77 cost 8, and one costs 1.
- An item whose formulas all give 0 or less has no price and is not traded, and neither is one with a formula that gives no number, such as after a division by 0. One that `pays` less than 1 can be sold for nothing.
- Nothing checks that `pays` is below `price`. If it is not, a visitor can earn without end. This also holds between two stores.
- What is set into an item is priced with it by the same formulas. A bag that is not empty is not traded.
- Of a pile all that was asked for is traded or nothing, so the buyer needs room for all of it.
- Somebody has one such rule. Another one takes its place.
- With [`while`](rules.md#a-rule-under-a-condition) the owner trades only as long as a condition holds.
- The store has no money of its own and never runs out. Of a sale into a full purse the rest is lost.

## The stock

A group is a part of the goods, such as a shelf.

| Field | Type | Default | Meaning |
|---|---|---|---|
| `table` | [loot table](loot.md) id | none | What it is filled from. The table reads the store without a role, and the `visitor` who looks first. |
| `restocks` | seconds, above 0 | never | How long after the last visit it is filled anew. Needs a `table`. |
| `takes` | item id or mark, or a list | none | The other items that belong to it, such as those that visitors have sold. |
| `takesRest` | flag | false | Whether it has every item that no other group takes. Only one group can. |

- A group has at least one of `table`, `takes` and `takesRest`.
- Without a `stock` the store sells all that it carries and buys all that has a price. With one, what no group takes is its own, such as a key, and it does not buy such items. What it wears is never for sale.
- The goods are drawn when somebody first looks, and are the same for all who come later. A group that is sold out stays empty unless it `restocks`.
- What was drawn for a group stays in it. Any other item belongs to the first group that takes it.
- The store needs room for its goods. What finds none is not made, and an error says so.

### Filled anew

With `restocks` each look begins the time again, and it also counts while the region is left. What was drawn before then goes, and what visitors have sold stays. To fill a group at once, attach the rule `items:draw-stock` to the store:

```json
{ "attach": { "rule": "items:draw-stock", "group": "blades", "anew": true }, "to": "smith" }
```

### Goods that never run out

An entry of the table with `"endless": true` never runs out, as in `{ "item": "whetstone", "endless": true }`. After a sale the store has a new one with the same level, rarity and modifiers. The `amount` of the entry is the most that can be bought at once.

### Buying back

An item remembers what was paid for one of it, so a visitor can buy back what they have sold for the same:

```json
"price": { "gold": "item.traded_for > 0 ? item.traded_for : item.value * 1.5" },
"pays": { "gold": "item.traded_for > 0 ? item.traded_for : item.value * 0.5" }
```

- The item keeps it whoever has it, and any store reads it. One that leaves a store without a trade forgets it. One that was used since does not, so `item.traded_for` of a half empty potion is the price of the full one.
- In the pack of a visitor, a pile keeps the lower price of its parts, and a found one that joins makes it 0.
