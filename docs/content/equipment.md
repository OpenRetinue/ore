# Equipment

What somebody can wear, and where. A layout in the folder `equipment` names the slots, an entity names its layout, and an item says which slots it takes. The names and kinds of slots are your own.

```json
[{ "id": "human",
   "slots": { "main_hand": "hand", "off_hand": "hand", "bow_hand": "hand", "bow_off_hand": "hand", "ring_left": "finger", "ring_right": "finger" },
   "sets": [["main_hand", "off_hand"], ["bow_hand", "bow_off_hand"]],
   "fills": { "hand": "first", "finger": "free_or_last" } }]
```

A human has two sets of two hands, of which one is in use, and wears two rings with either.

## Layouts

| Field | Type | Default | Meaning |
|---|---|---|---|
| `id` | id | required | The name. |
| `slots` | object: name of a slot to its kind | none | The slots, in the order in which an item looks for a free one. |
| `sets` | list of lists of slot names | none | Sets of which one is in use at a time. The rules of what is worn in the others sleep. A slot in no set is always in use. |
| `fills` | object: kind of slot to a choice | see [below](#which-slot) | Which slot is taken when nobody names one. |

- A slot is in one set at most, and its name is not the kind of another slot.
- A layout that inherits adds its slots after those of its parent, and `null` removes one. `sets` is replaced whole.
- The same name in two layouts is the same slot. A game has at most 64 names.
- What a save has in a slot that its wearer no longer has is carried after the load, or lies beside them without room. A change of `takes` takes nothing off.

## Who wears, and what fits

| Field of an [entity](entities.md) | Type | Default | Meaning |
|---|---|---|---|
| `equipment` | layout id | none | The slots in which it wears things. Without it, it wears nothing. |
| `takes` | object: kind or name of a slot to a number | none | For an item: all the slots that it takes at once. Without it, nobody can wear it. |

A sword is `{ "hand": 1 }`, a halberd `{ "hand": 2 }`, a robe `{ "chest": 1, "legs": 1 }`, and a shield for one hand only `{ "off_hand": 1 }`.

- The slots of one item lie in one set, if they lie in any.
- Hands are the slots of the kind that `hands` in [`items/hands.json`](items.md#itemshandsjson) names. Only what is in them strikes and counts for a stance. Give claws the same kind, and an item that only claws can hold names their slots.
- The [`needs`](items.md#needs) of an item say when it does nothing though it is worn.
- What somebody wears from the start is in their [`holds`](entities.md#holds).

## Which slot

| Choice | The slot |
|---|---|
| `free_or_first` | The first free one, else the one for which the fewest items come off, and the first of those. The default for somebody. |
| `free_or_last` | The first free one, else the last in exchange. |
| `free` | The first free one, else none. The default for an item that others are set into. |
| `first` | Always the first, in exchange for what is there. |

The slots of the set in use come before those of the others.

What is worn from the start by `holds` does not go by `fills` and takes the slots in the order of the layout.

An item that takes several kinds goes by the first of them in its `takes` that `fills` names. One that takes two of a kind counts as free only where both are.

## Items in items

An item can have a layout too, such as a book for runes or a sword for gems. Whoever wears the book has what the rules of its runes give, and the runes stay in it when it changes hands:

```json
[{ "id": "book", "isItem": true, "equipment": "spell_book", "takes": { "book": 1 } },
 { "id": "rune", "isItem": true, "takes": { "ability": 1 },
   "rules": { "known": { "rule": "abilities:known", "abilities": ["spark"] } } }]
```

Here the layout `spell_book` has slots of the kind `ability`, and that of the wearer one of the kind `book`.
