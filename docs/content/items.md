# Items

An item is an [entity](entities.md) with `"isItem": true`. It is held by somebody, a chest or another item, or it lies on the ground. Items are in the folder `entities` like all others.

```json
{ "id": "sword", "isItem": true, "marks": ["blade"], "takes": { "hand": 1 }, "value": 40,
  "weapon": { "harm": [{ "kind": "slashing", "least": "8 + 0.5 * strength", "most": "12 + 0.5 * strength" }], "criticalChance": 0.05 },
  "rules": { "stronger": { "rule": "attributes:change", "of": "strength", "add": 2 } } }
```

Whoever wears this sword in a hand strikes with it and has 2 more strength.

## Fields

An item has no `body`, `volume`, `projectile` or `isGroup`. These fields are for items:

| Field | Type | Default | Meaning |
|---|---|---|---|
| `isItem` | flag | false | Whether it is an item. |
| `stack` | whole number, from 1 | 1 | How many can be [one pile](#piles). |
| `takes` | object: slot to number | none | The [slots](equipment.md) that it takes when it is worn. |
| `equipment` | layout id | none | Slots of its own, such as for gems. |
| `needs` | list | none | [What its wearer needs](#needs). |
| `weapon` | object | none | [What a blow with it does](#the-numbers-of-a-weapon). |
| `use` | object | none | [What it does when it is used](item-use.md). |
| `becomes` | amount id | none | The [amount that it becomes](item-use.md#items-that-become-an-amount). |
| `value` | formula, or one for each amount | none | [What it is worth](trade.md#what-an-item-is-worth). |
| `loot` | object | none | [How tables find it](loot.md#items-by-what-they-are). |
| `itemSet` | item set id | none | The [item set](item-sets.md) to which it belongs. |
| `setPiece` | name | its `id` | Which [piece of the item set](item-sets.md#two-items-that-are-one-piece) it is. |
| `made` | object | none | [Its level, rarity and modifiers](item-modifiers.md#an-item-with-modifiers-of-its-own). |
| `trains` | attribute id | none | For a weapon: what whoever strikes with it gains experience in, unless the ability says another or something that they have summoned strikes. |
| `trainsWhenHarmed` | attribute id | none | For armour: what its wearer gains experience in when they are harmed. Several pieces share it evenly. |
| `attachmentPoint` | text | none | [Where its shots leave](entity-bodies.md#attachment-points). |

`marks`, `rules`, `holds`, `facts`, `amounts` and `attributes` are as for any [entity](entities.md#fields). An attribute of an item is read by its `value` and by the prices of a store, as in `item.charm`. The attributes of `trains` and `trainsWhenHarmed` have to [grow](attributes.md#growth-with-experience).

## Rules of an item

- The `rules` of an item act for whoever wears it. Carried, on the ground, or in a set of weapons that is not in use, they sleep.
- What is set into a worn item acts for its wearer too.
- While somebody changes their set of weapons, neither set is in use.
- What an item `holds` is made with it, such as the gem in a sword or what lies in a bag.

## Needs

An item stays on when a need fails, but does nothing until it holds again. A weapon does not strike then, and does not count for the [stance](#itemshandsjson).

```json
"needs": [{ "if": "strength >= 30", "reason": "needs_strength" }]
```

| Field | Type | Default | Meaning |
|---|---|---|---|
| `if` | condition | required | What has to hold. |
| `reason` | id | required | The reason that the player is told. |

- The condition reads facts of the world, and of the wearer the attributes, facts (`owner.mood`), `has_mark`, `wears`, `holds` and `has_stance`. It cannot read anything else, such as life, since nothing tells when that changes.
- What the item itself gives does not count for its need.

## The numbers of a weapon

They count for an ability whose `strike` has no `harm` of its own.

| Field of `weapon` | Type | Default | Meaning |
|---|---|---|---|
| `harm` | list of parts, at most 8 | required | Each with `kind`, `least`, `most` and `chance`, as in a [strike](ability-effects.md). |
| `hitChance` | formula | always | The chance to hit, from 0 to 1. |
| `criticalChance` | formula | 0 | The chance that a hit is critical. |
| `criticalFactor` | formula | 2 | What a critical blow multiplies the harm by. |
| `canBeCritical` | flag | true | Whether it can be critical at all. |
| `numbers` | object: name to formula | none | Other numbers, which abilities read by name. |
| `swings` | list, or a name | none | [The ways to strike with it](#swings), or the name [under which whoever strikes has them](#swings-by-who-strikes). |

- The formulas read whoever strikes, without a role. A shot keeps the numbers of the moment in which it left.
- Harm below 0 counts as 0.
- Which hands strike is said in [`items/hands.json`](#itemshandsjson). An item without `weapon` in such a hand strikes too, and does no harm.
- Somebody with a body can have a `weapon` too, such as a bite. It counts while they hold no weapon that strikes.
- With `"numbers": { "range": 2.2 }` an ability reads `user.weapon(range)`, such as for its own range, so that a spear reaches farther than a dagger. The names are your own, but one has to be there in some weapon or in an [`ore:weapon-number`](#the-rule-oreweapon-number). A weapon without it gives 0.
- With several weapons it is the number of the first, or with `"weapons": "alternate"` of the one whose turn it is. With `"weapons": "all"` the shortest `range` counts.

### The rule ore:weapon-harm

An item with it adds a part to the harm of the blows that are struck with that very item. A weapon in the other hand does not get it:

```json
{ "id": "fiery", "slot": "prefix", "fits": [["weapon"]], "rolls": { "amount": { "least": 3, "most": 6, "whole": true } },
  "gives": { "burns": { "rule": "ore:weapon-harm", "kind": "fire", "least": "roll(amount)", "most": "roll(amount) * 2" } } }
```

| Field | Type | Default | Meaning |
|---|---|---|---|
| `kind` | [harm kind](harm.md) | none | The kind of harm. |
| `least` | formula | required without `share` | What it adds to the least. Below 0 counts as 0. |
| `most` | formula | `least` | What it adds to the most. Below 0 counts as 0. |
| `share` | formula | none | The share of the `harm` of the weapon that it adds, such as 0.5 for half as much again. Below 0 counts as 0. |
| `chance` | number from 0 to 1 | 1 | How often the part comes with a blow. |

- A [modifier](item-modifiers.md#modifiers) gives it, or the `rules` of the item itself. What is worn in the weapon, such as a gem, gives it to that weapon.
- The formulas read whoever strikes, without a role. A shot keeps the part as it left.
- The bounds of all additions of a kind are added each for itself. If the most is below the least in the end, it counts as the least. So `"least": 3, "most": 0` makes 5 to 10 of 2 to 10, and 5 to 5 of 2 to 4.
- `share` counts only what is written for this `kind` in the `harm` of the weapon that strikes, also if a gem in it has the rule. Two rules with a `share` of 0.5 add as much again. The share of the least goes to the least and that of the most to the most, and `least` and `most` come on top.
- A weapon without harm of this `kind` has no share to give. If its part has a `chance`, the share is a part of its own that comes as often, drawn by itself.
- It is harm of the weapon like that in `harm`: `dealt` of the kind, armour and critical blows count, and it is added to a part of the same kind that always comes.
- A `strike` with `harm` of its own gets nothing, and neither does the bite of a body.
- A blow has at most 8 parts. A further one is left out.
- On an item that neither strikes nor is worn in one that does, it does nothing.

### The rule ore:weapon-number

An item with it adds to one of the `numbers` of that very item. This modifier gives a weapon life for each blow, and the reaction pays it:

```json
{ "id": "of_leeches", "slot": "suffix", "fits": [["weapon"]], "rolls": { "amount": { "least": 1, "most": 3, "whole": true } },
  "gives": { "leeches": { "rule": "ore:weapon-number", "of": "life_for_blow", "add": "roll(amount)" } } }
```

```json
{ "id": "leech", "on": "strikes", "targets": "enemy", "range": { "most": 30 },
  "do": [{ "gives": { "life": "user.life_for_blow + harm.weapon(life_for_blow)" }, "to": "user" }] }
```

| Field | Type | Default | Meaning |
|---|---|---|---|
| `of` | id | required | The number. The weapon does not need to have it in its `numbers`. |
| `add` | formula | required | What is added. Below 0 it takes away. |

- `user.weapon(name)` and [`harm.weapon(name)`](ability-reactions.md#the-harm-that-it-answers) give the number with all that is added. With a swing that has its own number, it is added to that one.
- In the example `user.life_for_blow` is an [attribute](attributes.md), which rings and armour raise with `attributes:change`.
- Who gives it, and whom the formula reads, is as for `ore:weapon-harm`.
- Nothing checks that something reads the number in `of`.

### Swings

A weapon that strikes from the side and from above gives each way its own times. One is drawn for each use:

```json
{ "harm": [{ "least": 6, "most": 10 }], "numbers": { "range": 2, "raise": 0.4, "rest": 0.5 },
  "swings": [{ "id": "side_swing", "weight": 2 }, { "id": "overhead_swing", "numbers": { "raise": 0.7, "rest": 0.9 } }] }
```

| Field | Type | Default | Meaning |
|---|---|---|---|
| `id` | id | required | The name. A body can have [clips](bodies.md) for it. |
| `weight` | number above 0 | 1 | How likely it is. |
| `numbers` | object: name to formula | none | Numbers in place of those of the weapon, which has to have them too. Not `range`. |
| `blows` | list, at most 8 | one blow | The [blows of the swing](#several-blows-in-one-swing). |

Only `windUp`, `lasts` and `recovery` of an ability read the numbers of a swing.

#### Several blows in one swing

Whoever has two swords can strike with the one and then with the other in a single use, at the moments that the clip shows:

```json
"swings": [{ "id": "left_right", "blows": [{}, { "after": "0.35 / (1 + haste)", "weapon": "second" }] }]
```

| Field of a blow | Type | Default | Meaning |
|---|---|---|---|
| `after` | formula, seconds | required, except for the first | When it comes, counted from the effect. The first comes at the effect. |
| `weapon` | `first`, `second` | what `weapons` of the [strike](ability-effects.md#strike) says | With which weapon. Without a second one that strikes, such a blow is left out. |
| `share` | number from 0 | 1 | The share of the harm that it does. The push stays whole. |

- `after` reads whoever strikes, without a role, as the use begins. It is above that of the blow before, and a blow comes at least one step after that.
- The use is paid once and lasts at least until the last blow. Then it recovers.
- At each blow each `strike` in `do` without `harm` happens, alone or in an `area` without `speed`, with its `when` and `chance`. All else happens once, at the effect, and so does a `strike` that reads the `item`. An ability without such a strike, or one that takes no time and is a reaction or immediate, ignores `blows`.
- A blow that is left out since there is no second weapon as the use begins takes no time, and those after it keep their `after`. If the second weapon goes only during the use, the time stays.
- Each is a blow in hand, and is avoided, critical and answered by itself.
- Range and sight are asked again for each, with the spare that the effect has. A `range` that reads `user.weapon(range)` is that of the weapon of this blow. The swing is drawn only as the wind-up begins, so whoever comes nearer goes by the shortest that the first blow of any swing has. A target out of reach is missed, and the next blow can still strike.
- Once the target is dead or gone the rest is left out, but a strike in an `area` goes on where the target was. An ability in a direction looks for its target anew at each blow.
- Whatever ends the use ends the rest of the blows. The rest is also left out once the weapon that has the swing is no longer the first in hand, or with `alternate` in no hand.
- With `"weapons": "alternate"` a blow without `weapon` strikes with the hand after the one that struck last, also after a blow that named it. A later blow that misses uses up the turn of its hand.

#### Swings by who strikes

With one and the same sword a person strikes once in a swing, and an ogre twice. The weapon names a kind of swing, and the definition of whoever strikes says in `weaponSwings` which swings that is for them:

```json
[{ "id": "person", "body": { "radius": 0.4, "height": 1.8 }, "weaponSwings": { "one_handed": [{ "id": "side_swing" }, { "id": "overhead_swing" }] } },
 { "id": "ogre", "inherits": "person", "weaponSwings": { "one_handed": [{ "id": "left_right", "blows": [{}, { "after": 0.4 }] }] } },
 { "id": "sword", "isItem": true, "takes": { "hand": 1 }, "weapon": { "harm": [{ "least": 6, "most": 10 }], "swings": "one_handed" } }]
```

- Each name in `weaponSwings` has a list as in [`swings`](#swings). A definition that inherits adds names and replaces the list of a name.
- A weapon with a list of its own keeps it for everybody.
- Whoever has no entry for the name strikes once, as with a weapon without `swings`. A name that nothing has in its `weaponSwings` is a problem at load.
- With several weapons the name of the first counts, or with `alternate` that of the one whose turn it is.
- The `weapon` of a body, such as a bite, can have a name too.
- A number in `numbers` has to be in some weapon with the name.
- The swing is drawn as the wind-up begins, and the use goes on with it whatever becomes of its user.

## items/hands.json

What a hand is, which weapons strike, and the stances. One object, required in a game with hands. See the [example](combat.md#a-guard-a-duelist-and-an-archer).

| Field | Type | Default | Meaning |
|---|---|---|---|
| `hands` | id | required | The kind of slot that is a hand in the [layouts](equipment.md#layouts). The first one of the set in use is the main hand. |
| `grips` | list of marks | none | The ways to hold an item. Its grip is the first of its `marks` that is among them. |
| `strikes` | list of grips | none | The grips that strike. Leave out the shield. |
| `stances` | list | none | The first that matches wins. |
| `stances[].main`, `stances[].off` | grip, `any`, `empty` | `any` | What the main hand holds, and every other hand. |
| `stances[].stance` | id | required | The name of the stance. |
| `fallback` | id | required | The stance when none matches. |

- Formulas ask with `has_stance(dual)`, or `target.has_stance(guard)`.
- Which of two weapons strikes is said by `weapons` of the [strike](ability-effects.md#strike).
- With two weapons that strike with `all`, each blow is avoided, critical and answered by itself.
- An item with none of the `grips` fits only `any`.
- `empty` also fits the other hand of whoever has only one, or holds one item in both.
- A weapon set that is not chosen neither strikes nor blocks.

## Piles

With `"stack": 20` up to 20 of an item are one pile, which takes one slot and one place. 45 arrows are piles of 20, 20 and 5.

- What stacks has no `rules`, `holds` or `equipment`. It can have `takes`, so a quiver slot holds a pile of arrows.
- What a table draws with a `level` is always single.
- Two piles join only if they are alike in all, also in their facts, and neither has a rule attached. The name that a level gives to a pile is lost when it joins another.
- What is set into a slot from the start is one pile at most.

## Slots and holders

- Somebody gets items from the start by [`holds`](entities.md#holds).
- What finds no room at the start falls to the ground beside the holder.
- How much room somebody has, the size of items in a grid and how long changing the set takes are set by the game.

## A click in the pack

A click on an item in the pack does the first of these that fits it, also if that is refused:

| Name | The item | What happens |
|---|---|---|
| `use` | has a [`use`](item-use.md) | It is used once, on the user or on a target. |
| `set_into` | fits into something that the user wears | It is set in there, such as a rune into a book. |
| `equip` | can be worn by the user | It is put on, in the slot that [`fills`](equipment.md#which-slot) names. |

A book that is gone once it is read is a `use` whose ability attaches `abilities:known`.

## Picking up

Whoever picks an item up walks to it and needs a free line to it. If a pile finds room only in part, the rest stays. Another order or a stun before they have it leaves it where it is.

## Handing over

Whoever hands an item over follows the other until they are in reach. A chest can get it too, and a store gets it as a gift.
