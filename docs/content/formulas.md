# Formulas

A formula works out a number, such as `20 + 3 * level`. A condition holds or does not, such as `met_smith and rats_killed >= 3`. Both are written as a text in a field that takes them.

```json
{ "item": "map", "when": "met_smith and not holds(map)", "weight": "max(1, min(level * 2, 10))" }
```

This entry of a [loot table](loot.md) counts for whoever has met the smith and has no map, and is likelier with their level.

## Fields

| Field | Written as | Gives |
|---|---|---|
| Formula | A text, or a number such as `-1.5`. | A number or a comparison. |
| Condition | A text. | A flag or a comparison. |
| Flag or condition | `true`, `false` or a condition. | As a condition. |
| Limited formula | A formula, or an object with any of `is`, `least` and `most`, each a formula: `{ "is": 14, "least": 1, "most": "level * 4" }`. | A number between the two bounds. |

A formula alone in the place of a limited one is its `is`, so it keeps an inherited `least` and `most`.

## Operators

From the strongest to the weakest. Those of one row work from left to right.

| Operator | Meaning |
|---|---|
| `( )`, numbers, names, functions | |
| `a ** b` | Power, as in `2 ** -1`. |
| `-a` | Negative. |
| `*` `/` | |
| `+` `-` | |
| `<` `<=` `>` `>=` `==` `!=` | Comparisons. |
| `not a` | Before a name, a function or parentheses. |
| `and` | |
| `or` | |
| `c ? a : b` | `a` if `c` holds, else `b`. |

- These need parentheses: `a ** b ** c`, `-a ** b`, `a < b < c`, `not a == b`, and `and`, `or` or another `?` inside the branches of `? :`.
- Numbers are `3`, `1.25`, `.5` or `1e3`. There is no `%` and no single `=`.
- Names are case-sensitive. At most 32 parentheses nest.

## Types

- A flag is no number: write `met_smith ? 5 : 0`. A number is no flag: write `rats_killed > 0`. A comparison with `<`, `<=`, `>` or `>=` is both.
- A choice is only compared with one of its own names, which stands second: `speaker.mood != angry`.
- `==` and `!=` compare two values of the same type, and both branches of `? :` have the same type.
- Division by 0 gives infinity.
- The left side comes first, and what decides nothing is not asked: the right side of `and` when the left one does not hold, that of `or` when it does, and the branch of `? :` that is not taken. So write what is cheap first, and [what costs much](#functions) last.

## Functions of values

Each value may be a whole formula.

| Function | Gives |
|---|---|
| `floor(a)` | The whole number at or below: `floor(-3.5)` is -4. |
| `ceil(a)` | The whole number at or above. |
| `min(a, b)` | The smaller of the two. |
| `max(a, b)` | The larger of the two. |
| `base(name)` | The value of an attribute without what rules add, as in `base(target.strength)`. |

## Names with a value

In the columns "whose", "any" means the owner of the formula or, with a role in front, somebody else: `life_share`, `target.life_share`.

| Name | Whose | Reads |
|---|---|---|
| each [fact](facts.md) | world, or a role | A fact of actors always has a role: `speaker.mood`, `owner.mood`. |
| each [attribute](attributes.md) | any | Its value. |
| `hour`, `day`, `day_part` | | What time it is in the world, only in a game with a [clock](clock.md#names). |
| `in_place` | a role | Flag: they stand where their [routine](ai-brain.md#in_place) has them, only in a game with routines. |
| `rank` | | The rank that is being bought, only in its costs and needs. |
| `value`, `item_level`, `rarity_rank`, `traded_for` | any | [What an item is worth](trade.md#what-an-item-is-worth), its level, the rank of its rarity, and [what was last paid](trade.md#buying-back) for one. |
| `life_share` | any | The life left, 1 for full and 0 for what has none. |
| `is_down` | any | Flag: down and not dead. |
| `seconds_since_down` | any | Since they last went down, infinity for never. |
| `life_coming`, and `mana_coming` for an amount `mana` | any | What healing or giving over time still brings. |
| `shield_left` | any | How much harm their [shields](harm.md#the-rule-oreabsorbs) still take. |
| `bearing` | | Where the `source` of a blow is seen from its `target`, from 0 in front to pi behind. |
| `behind` | | Flag: `bearing` is above 3/4 of pi, or the limit of the game. |
| `height`, `distance` | | How far the ground under the `source` is above that under the `target`, and how far these two points are apart, in metres. |
| `fall_height`, `fall_speed`, `impact_speed` | | A fall or an impact, only in [`combat/falls.json`](combat.md#combatfallsjson). |
| `harm.done`, `harm.life_lost`, `harm.kept_off`, `harm.critical` | | [The harm that an ability answers](ability-reactions.md#the-harm-that-it-answers). |
| `item.left`, `item.count`, `item.offered` | | [The item](item-use.md#the-ability-of-an-item) with which an ability is used. |
| `turn` | | The turn of a [chain](ability-effects.md), from 1. |
| `random` | | A number from 0 to 1, drawn anew for each of those who can be next, only in `prefers` of a [shot](ability-shots.md#shoot) or a [chain](ability-effects.md#chain). |
| `amount` | | What was done, only in [`ai:threat`](ai-threat.md). |
| `enemies_known` | any | How many living enemies they know and could aim at. |
| `seconds_to_shot`, `seconds_to_blow`, `seconds_to_impact` | any | Until the next shot, blow or [marked effect](ability-effects.md#signs-of-what-comes) of an enemy reaches them, or infinity. |
| `threat`, `threat_share`, `nearness`, `seconds_since_threat`, `threat_to_leader`, `attack_room`, `attacked_by_leader`, `in_sight` | | An enemy, only in [choices against enemies](ai-choices.md#choices-against-enemies). The last two are flags. |
| `members_up`, `fallen_share`, `seconds_since_fall` | | A group, only in [`stances:chosen`](stances.md#stanceschosen). |

- `bearing`, `behind`, `height` and `distance` need somebody as `source` and `target`, or in an ability as `user` and `target`. For a shot they read where it left, with the ground that was under its user then. A shot that was turned away, has bounced or was let go from its circle, or that begins at a target, at a place of a level or where another shot ended, has no such ground: `height` and `distance` then count from that point to the middle of the target. To a volume they count to its nearest point.
- In the costs and the highest rank of a purchase an attribute gives its base value, and in the needs its current one.
- `seconds_to_shot` knows nothing of walls and leaves out shots that circle. `seconds_to_blow` counts only a blow that they have noticed.
- `life_coming` and its like also count what goes beyond the maximum.

## Functions

The word in parentheses is an id, or a mark or name as the table says. An id that nothing has is a problem at load. Quotation marks around it are allowed.

| Function | Whose | Gives |
|---|---|---|
| `experience(attribute)`, `progress(attribute)` | any | [Experience](attributes.md#experience-in-formulas), and the part of the way to the next level, from 0 to 1. |
| `amount(amount)` | any | How much of an [amount](amounts.md#an-amount-in-a-formula) they or their group have, and 0 without it. |
| `value_in(amount)`, `traded_for_in(amount)` | any | As `value` and `traded_for`, in one amount. |
| `has_mark(mark)` | any | Flag: they have the [mark](entities.md#marks). |
| `holds(item)` | any | Flag: they have an item with this id or mark, worn, carried or in a bag. It does not tell how many. |
| `group_holds(item)` | any | Flag: as `holds`, for anybody of their group who is not away, or for them alone without a group. |
| `group_item_count(item)` | any | How many [`take_item`](command-list.md#items) with `fromGroup` finds. It leaves out what cannot be taken, such as a bag with something in it, which `group_holds` counts. |
| `group_unworn_count(item)` | any | The same with `leavesWorn`, so without what somebody wears. |
| `wears(item)` | any | Flag: they wear one, in a set that is in use. |
| `circling(ability)` | any | How many [shots of it circle](ability-shots.md#shots-that-circle) around them. |
| `has_stance(stance)` | any | Flag: they hold their weapons in this [stance](items.md#itemshandsjson). |
| `has_status(status)` | any | Flag: they have a [status](statuses.md#asking-for-one), or one of a kind. |
| `has_status_from(status, giver)` | any | Flag: as `has_status`, for one that the giver gave, who is a role or a thing. |
| `status_seconds(status)` | any | Until it ends: 0 without one, infinity without an end, and of several the longest. |
| `user.weapon(number)` | | [A number of the weapon](items.md#the-numbers-of-a-weapon) of the user of an ability. |
| `harm.weapon(number)` | | That number of the weapon that struck, in a [reaction](ability-reactions.md#the-harm-that-it-answers). |
| `quest_active(quest)`, `quest_done(quest)`, `quest_failed(quest)` | | Flags: a [quest](quests.md) runs, has ended well, has failed. |
| `has_played(scene)` | | Flag: the [scene](scenes.md) has played to its end, or was broken off, unless `countsIfBrokenOff` is false. |
| `moment(name)` | | Flag: a step of the same scene has said the moment. |
| `alive_from(thing)`, `made_by(thing)` | | How many of a [spawner](spawners.md) are alive, also those that are away, and how many it has made. |
| `is_open(thing)` | | Flag: a [mechanism](things.md) stands in its position `open`, also while its region is away. |
| `goes_to(thing, position)` | | Flag: it was sent there last, or stands there. It holds as soon as it is sent. |
| `distance(one, other)` | | Metres between two roles or things of a level, for a volume from its middle. In an ability one can be [`point`](ability-effects.md#the-point-in-formulas). |
| `explored(name)` | | How far the ground at a thing of a level or an [arrival](arrivals.md) was [explored](pieces.md#explored-ground), from 0 to 1. It is 0 for what has [no place](quests.md#where-a-task-leads) now. |
| `in_party(who)`, `in_reserve(who)`, `is_leaving(who)` | | Flags of a [party](party.md#asking-before-a-command). |
| `can_recruit(who, into)`, `can_dismiss(who)`, `can_go_home(who)`, `can_go_to_reserve(who, into)`, `can_rejoin(who, into)` | | Flags: the command would not be refused. |
| `free_places(who)` | | How many more members their group can have: infinity without a limit, and no answer without a [roster](party.md). |
| `roll(name)` | | A roll of a [modifier](item-modifiers.md#modifiers), only in what it `gives`. |
| `value(name)` | | A number of a [status](statuses.md), only in what it `gives`. |

`roll(name)` and `value(name)` in any other place fail only when they are read, and no check at load finds it.

A function can have no answer, such as the distance to somebody who is not there. Then the whole condition does not hold, whatever else is in it: `not (distance(captain, gate) < 5)` fails too while the captain is away. A side that is not asked does no harm: `level > 3 or distance(captain, gate) < 5` holds from level 4 on.

These cost much, since they go through many others or try a command out. In what is asked for each target, such as `only` or a weight, they stand last: `enemies_known`, `seconds_to_shot`, `seconds_to_blow`, `seconds_to_impact`, `attack_room`, `group_holds`, `group_item_count`, `group_unworn_count`, `can_recruit`, `can_dismiss`, `can_go_home`, `can_go_to_reserve` and `can_rejoin`.

## Roles

A role in front of a name says whose value it is: `target.strength`, `target.has_mark(beast)`. A name without a role is about the owner of the formula. `owner` is written only before a fact.

| Role | Who | Where |
|---|---|---|
| `user`, `target` | who uses it, and whom it is aimed at | [abilities](abilities.md). The `needs` of a [thing](things.md) have the `user`. |
| `maker` | whose deed it is | [abilities](abilities.md#whose-deed-it-is) with `"source": "maker"` |
| `held` | whom the user holds in the air | [commands of an ability](ability-effects.md#commands) |
| `item` | the item in use | abilities |
| `target`, `volume`, `maker` | who is inside, the volume, and who made it | [`things:affects`](thing-platforms.md#thingsaffects) |
| `source`, `target` | who strikes and who is struck | [harm](harm.md), [blows](combat.md) |
| `source` | who gave it | [statuses](statuses.md), harm and healing over time |
| `source`, `friend`, `user` | whom the mood is about, to whom of the group something happened, and in functions of two the actor | [moods](moods.md#events) |
| `other` | who else is in the impact | `combat/falls.json` |
| `killer` | who killed them | [loot](loot.md) of `drops` and `drop_loot` |
| `item`, `store`, `visitor` | what is traded, who trades, who comes | [trade](trade.md) |
| `healed` | who was healed | [`ai:threat`](ai-threat.md) |
| `activator` | who set it off | [triggers](triggers.md), [scenes](scenes.md) |
| `speaker`, `listener` | the two sides | [talks](talks.md) |

A game can add roles for quests, scenes and talks, such as the leader of a party. The page of each place says which roles it has.

These read only their owner: attributes and `attributes:change`, `most` and `regains` of an amount, the shares of a kind of harm, the `worth` of an entity, the `value` and `needs` of an item, and `while` of a rule. A `while` and a need cannot read `value`, `traded_for`, `value_in(...)` and `traded_for_in(...)`.

In the text of a talk `speaker.mood` is `$speaker_mood`, and `speaker.has_mark` is `speaker_has_mark`. What a mod defines has its name in front: `my_mod.met_king`, `holds(my_mod:sword)`.
