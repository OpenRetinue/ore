# Item use

What an item does when it is used, how items are used up, and items that become money. A potion has the member `use` in its definition in the folder `entities`, which names an [ability](abilities.md) of the folder `abilities`.

```json
{ "id": "potion", "isItem": true, "stack": 10, "use": { "ability": "drink", "uses": 3 } }
```

```json
{ "id": "drink", "targets": "self", "windUp": 0.8, "do": [{ "gives": { "life": 40 }, "to": "user" }] }
```

Whoever has the potion can drink three times from it, without knowing the ability `drink` themselves.

## Items in use

| Field of `use` | Type | Default | Meaning |
|---|---|---|---|
| `ability` | ability id | required | What it does. Not one that only an event starts, and not one that `takes` this item. |
| `uses` | whole number, from 1 | 1 | How often one can be used. Not with `holds`. |
| `holds` | number above 0 | none | How much is in one, for an item that is used [by amount](#by-amount). |
| `most` | whole number or `all` | 1 | With `holds`: how many of a pile one use can reach. |
| `pours` | id | none | With `holds`: the name of what is in it, such as `healing`. See [pouring](#pouring). |
| `stays` | flag | false | Whether it stays when it is empty, such as a wand that is [charged](#charging). Not with a `stack`. |

- Range, wind-up, cooldown and costs are those of the ability. A use is taken when the ability is paid for, as its `paysAt` says. Whoever is interrupted before loses nothing. If the item is gone by then, the use is refused and costs nothing.
- An order drinks once, unless the ability `repeats`. Then it ends once nothing is missing or the item is used up.
- An item that only gives amounts is refused while all of them are full, or will be with what is still coming. In an area nobody is refused beforehand. For a potion to drink beforehand, attach [`ore:heal-over-time`](harm.md#the-rules-oreharm-over-time-and-oreheal-over-time) in place of `gives`.
- When a pile is divided, the opened one stays. When piles join, what is left in them is poured together.

### The ability of an item

In `do`, an ability that pays at the effect can read the item. It can then be used only with one. The numbers are those from before the use was paid for.

| Name | Meaning |
|---|---|
| `item.left` | What is left in it, or in all of its pile. |
| `item.count` | How many there are. |
| `item.offered` | What is on offer for this use, 1 without `holds`. |

## By amount

A potion with `holds` loses only what was of use. Whoever lacks 40 life drinks 40 of these 100:

```json
{ "id": "flask", "isItem": true, "stack": 10, "use": { "ability": "sip", "holds": 100 } }
```

```json
{ "id": "sip", "targets": "self", "windUp": 0.8, "do": [{ "gives": { "life": "item.offered" }, "to": "user" }] }
```

- What is taken is the share of the offer that arrived. If a rule heals half as much again, somebody who lacks 60 gets 60 and the flask loses 40.
- With several amounts or people, the largest share counts. Any other effect, such as a blow, a shot or an attached rule, takes the whole offer. A sound or a clip takes nothing.
- With [`over`](ability-effects.md#gives) it is settled when it begins: what is missing, less what is still coming. Later wounds or death change nothing in the bottle. It goes at the pace of the whole: 30 of a potion of 100 over 10 seconds come in 3 seconds.
- The ability cannot have `"paysAt": "start"`.

## Which one of a kind

A place of the action bar can stand for a kind, such as "potion of life". The next one to be used is found by these questions, unless the game has its own order:

1. Is it of use now?
2. Does it give only one amount? What gives none, such as a bomb, comes last.
3. How much does it give at a time? The least first.
4. Is it their own, and not of another in the group?
5. How much is left in the opened one, and how many are in the pile? The least first.

## Charging

The game can fill an item again, also a pile, but content cannot. An item that is empty but `stays` is refused until then.

## Pouring

A small bottle can be poured into a large one if both `pour` the same:

```json
[{ "id": "small_potion", "isItem": true, "use": { "ability": "sip", "holds": 40, "pours": "healing" } },
 { "id": "large_potion", "isItem": true, "use": { "ability": "sip", "holds": 100, "pours": "healing" } }]
```

- As much is poured as finds room, and the rest stays. An empty bottle is gone, unless it `stays`.
- One and the same person has to carry both. While they are about to use a bottle, it is not poured out.
- Modifiers and the like stay with their bottle.

## Items that are used up

An [ability](abilities.md) and a [usable thing](things.md) can use up other items with the list `takes`:

```json
"takes": [{ "what": "arrow", "worn": true }, { "what": "herb", "count": 2, "of": "group" }]
```

| Field | Type | Default | Meaning |
|---|---|---|---|
| `what` | item id or mark | required | What is taken. |
| `count` | formula | 1 | How many, rounded. It reads the `user`. With 0 or less none is. |
| `of` | `user`, `group` | `user` | Whose items they are. Whoever is in no group has none of a group. |
| `worn` | flag | false | Whether what is worn counts too, such as arrows in a quiver. |

- All are taken or none.
- An item counts for one entry only, and the items of members who are away do not count.
- Items in bags count, but a bag that holds something is not taken itself. The user gives before the others of the group. Of each, opened and small piles go first.

## Items that become an amount

An item with `becomes` turns into an [amount](amounts.md) for whoever gets it, such as coins into the gold of a party:

```json
[{ "id": "party", "isGroup": true, "amounts": ["gold"] },
 { "id": "coin", "isItem": true, "stack": 50, "becomes": "gold" }]
```

- Each item gives 1 to a receiver who has the amount, or else to their group if that has it. For anybody else, such as a chest, it is an item as any other.
- What fits below the maximum becomes the amount, and the rest stays an item. Of what is made for somebody in play, such as by a command, the rest is not made.
- What a new member of the group carries becomes the amount too. Whoever leaves takes nothing of it along.
- Such an item has no `rules`, `holds`, `equipment`, `use` or `takes`.
