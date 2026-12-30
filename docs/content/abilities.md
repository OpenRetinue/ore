# Abilities

An ability is what somebody does to somebody or at a point: a blow, a shot, a spell, a leap, a heal, a summon. The files are lists of abilities in the folder `abilities`. Who has which is said by the rule [`abilities:known`](ability-rules.md#abilitiesknown).

```json
[{ "id": "fireball", "targets": ["enemy", "point"], "range": { "most": 15 }, "marks": ["fire"],
   "windUp": 0.5, "recovery": 0.5, "costs": { "mana": 20 }, "cooldown": { "seconds": 2 },
   "do": [{ "shoot": { "what": "ball" } }],
   "onHit": [{ "area": { "sphere": 3, "counts": "enemy", "do": [{ "strike": { "harm": [{ "kind": "fire", "least": 20 }] } }] } }] }]
```

A ball flies at an enemy or a point and burns all enemies within 3 m of where it ends.

More: [effects](ability-effects.md), [shots](ability-shots.md), [reactions](ability-reactions.md), [rules](ability-rules.md).

## Fields

| Field | Type | Default | Meaning |
|---|---|---|---|
| `id` | id | required | The name, also of its cooldown. |
| `targets` | one or list | required | The [kinds of target](#targets). One is enough. |
| `refuses` | one or list | none | Kinds that it is not for, although one of `targets` fits. |
| `range` | object | none | `most` (formula, required) and `least` (formula) metres along the ground. Needed unless it is for `self` only. |
| `range.from` | `edges`, `middles` | `edges` | Between which points `range` and `runsIn.to` are [measured](#how-a-range-is-measured). |
| `range.spare` | formula, metres | 0.8, or as the game says | How much farther than `most`, or than `runsIn.to`, the target may be once the use has begun. It reads the `user`. |
| `range.settlesAt` | number from 0 to 1 | 1, or as the game says | The share of `windUp` at which range and sight are [asked for the last time](#a-miss). |
| `needsSight` | flag or condition | false | Nothing that hides or [stops shots](things.md#thingsblocks) may be in between. A condition reads the `user`, see [sight for some users](#sight-for-some-users). |
| `seenFrom` | `shot`, `eyes` | `shot` | With `needsSight`: from where, the point [where the shot leaves](ability-shots.md#where-a-shot-leaves) or the eyes. |
| `attachmentPoint` | text | none | The [point](entity-bodies.md#attachment-points) of the user at which it is done, and from which its shots leave. |
| `do` | list of [effects](#effects) | none | What happens, in this order. |
| `onHit` | list of effects | none | What happens where each shot ends. Goes with `shoot`. |
| `leaves` | object | none | [What stays](#leaves) after `do`. |
| `needs` | list of `{ "if", "reason" }` | none | Conditions on the `user` and the `target`, each with the [reason](things.md#what-the-fields-read) that is told when it fails. |
| `costs` | object | none | [Amounts](#costs-and-cooldown) that it costs. |
| `takes` | list of [items](item-use.md#items-that-are-used-up) | none | Items that it uses up, such as an arrow. |
| `spends` | one or list of amounts | none | Amounts that have to be full and are spent whole. |
| `cooldown` | object | none | How long until [the next use](#costs-and-cooldown). |
| `paysAt` | `effect`, `start` | `effect` | When it is paid for. With `effect` a use that is broken off before costs nothing. With `start` nothing is given back. |
| `windUp`, `recovery` | formula, seconds | 0 | [Times](#times) before the effect, and after it. |
| `lasts` | formula, seconds | 0 | How long the user goes on after the effect, such as with a beam. Goes with `action` in an `until`. |
| `takesPlace` | flag | false | The user takes a place of their own around the target, as for a blow. Whoever is nearer than `range.most` already strikes from where they stand, if they [stand free](order-rules.md#oreapproach). |
| `standsStill` | flag | false | With `takesPlace`, the user follows a target that walks on, also during the use. With this flag they stay where they are from the wind-up to the end of the recovery, so they may [come nearer before the wind-up begins](#standing-still-for-a-blow). Without `takesPlace` they stand still anyway, and the flag changes nothing. |
| `attackWeight` | formula | 1 | What it counts in the [limit of attackers](#how-many-attack-at-once). |
| `runsIn` | object | none | A run before the wind-up: `speed` in metres per second, and `to`, how many metres from the target it ends. Both are required. |
| `repeats` | flag | false | The user goes on until another order. It needs some time or a cooldown. |
| `moveEnds` | flag | true | Whether a walk ends it before the recovery. With false the user [walks during it](#what-ends-a-use). |
| `moveEndsUntil` | number from 0 to 1 | 1, or as the game says | The share of `windUp` from which on a walk or a stop [waits for the effect](#what-ends-a-use) in place of ending it. Not with `"moveEnds": false`. |
| `endedBy` | list of ids | none | The `marks` of other abilities that [end it](#what-ends-a-use) at any stage. |
| `harmEnds` | flag | false | Harm to the user ends it before the effect and during `lasts`. |
| `missEnds` | flag | true | Whether a target that is out of reach or sight at `range.settlesAt` [ends it at once](#a-miss). |
| `stoppedBy` | one or list | none | Conditions of the game, such as `silenced`, that end it and keep it from beginning. |
| `marks` | list of ids | none | Names by which rules, choices of a brain and [avoidance](combat.md#avoidance) mean it. |
| `trains` | attribute id | that of the weapon | What its user [gains experience](attributes.md#earning-experience) in. |
| `isCosmetic` | flag | false | It is only seen, such as a salute, and goes without `do` and `leaves`. |
| `isImmediate` | flag | false | It interrupts nothing, such as a potion in a fight. Nobody walks for it, so the target has to be in reach. Goes without times, `repeats`, `runsIn`, `takesPlace`, `standsStill`, `on`, `endedBy` and `every` of a shot. |
| `usableWhileHeld` | flag | false | With `isImmediate`: also for whoever is held, such as stunned, but not for whoever is down or dead. `stoppedBy` still counts. |
| `source` | `user`, `maker`, `killer` | `user` | [Whose deed it is](#whose-deed-it-is). `killer` is for a [death](ability-reactions.md#deaths). |
| `on` | one or list of events | none | Events that start it in place of an order: `struck`, `harmed`, `strikes`, `kills`, `dies`, `emptied`, `filled`. See [reactions](ability-reactions.md). |
| `of` | amount | none | With `on` of `emptied` or `filled`: [which amount](ability-reactions.md#amounts-that-run-out-or-fill-up). |
| `hits` | object | every blow that lands | With `on`: [which blows](ability-reactions.md#reactions). |
| `chance` | formula | 1 | With `on`: how likely it starts. |
| `ai` | object | see below | [When a brain uses it](#ai). |

### Targets

| Kind | Who |
|---|---|
| `enemy` and others of the game | As the game says. |
| `self` | The user. |
| `anybody` | Everybody and everything with life but the user. |
| `point` | A point on the ground. |
| `direction` | Only which way. Range and sight are not asked, and nobody walks. |
| `dead` | Alone any dead, and `["friend", "dead"]` dead friends. Without it the dead are left out. |

- In a `direction` a shot flies on until it hits or expires. Any other ability takes the nearest fitting target in reach on that way when it has its effect. If nobody is there, what needs a target is left out, and the use is paid for all the same. With `point` in the same list, `point` counts.
- `needs` that read the `target` do not hold for a point, and refuse an order in a direction.
- Brains and reactions do not aim in a direction.
- A target may be higher or lower by 2 m or by the range, whichever is more.

### How a range is measured

- With `edges` it goes from the edge of the user to that of the target. The width of each is that of the body, unless the game gives [another one](../programming/setup.md#abilities).
- With `middles` it goes from middle to middle, so that 10 m are the same for a small and for a large target.
- Of a box, such as a door, the nearest point counts in place of its edge or its middle. A point on the ground has no width.
- Whoever touches the target is near enough, however short the range is. `least` still counts for them.

### Costs and cooldown

A cost is a formula, as in `"costs": { "mana": 20 }`, or an object. Life cannot be a cost.

| Field | Type | Default | Meaning |
|---|---|---|---|
| `costs.x.amount` | formula | required | How much of the [amount](amounts.md). |
| `costs.x.of` | `user`, `group` | `user` | Who pays. |
| `cooldown.seconds` | formula | required | How long. |
| `cooldown.of` | `user`, `group` | `user` | Who waits. |
| `cooldown.shared` | list of ids | none | Other names that wait as long. All abilities with such a name wait for it. |

Whoever is in no group waits alone, but cannot pay with an amount of the `group`.

### Times

The three times are worked out when the use begins, and below 0 counts as 0. They read the `user`, as in `user.weapon(pause) / (1 + user.haste)`, and the `target` unless the ability can aim at a point or in a direction.

### Life of one use

1. **Order:** the target, `needs`, cooldown, costs and `range.least` are checked.
2. **Approach:** the user walks until the target is in range and, with `needsSight`, in sight. Then they run with `runsIn`.
3. **Wind-up.**
4. **Effect:** all but `range.least` is checked once more, with `range.spare` added to the range, or to `runsIn.to` if there is one. Range and sight are left out if they were settled before. It is paid for, the cooldown begins, and `do` and `leaves` happen.
5. **`lasts`**, or until the last shot of `every` has left and the last [blow of the swing](items.md#several-blows-in-one-swing) has come. If what has `action` in `leaves.until` ends before, the recovery begins at once, or after those.
6. **Recovery:** the user can walk, and the next ability waits.

### Standing still for a blow

A user with `standsStill` cannot follow during the use, so before the wind-up they work out where the target will be if it keeps moving as it does now. They look ahead to the moment at which [range and sight are asked for the last time](#a-miss): the end of `windUp`, or with `range.settlesAt` that share of it. With 0 they do not look ahead. If the target would be out of reach by then, they first come nearer. They begin the wind-up in any case once they touch the target, or once they can get no nearer, such as behind others or after a target that is as fast as they are. A target that stands or comes towards them is struck as soon as it is in range.

### A miss

Range and sight are asked for the last time at `range.settlesAt`: with 1 at the effect, with 0.5 halfway through the wind-up, and with 0 as it begins. A target that is out of reach or out of sight then is missed: nothing happens, nothing is paid and no cooldown begins. With `paysAt` of `start` both have happened before.

- By default the use ends there, and an order goes after the target again at once.
- With `"missEnds": false` it goes on through the wind-up into `lasts` and `recovery`, and the order goes on after that. The event `AbilityMissed` comes in place of `AbilityUsed`, and after the recovery the use ends with the reason `Failed`. Of a swing with several blows none comes then. If only a later blow misses, `AbilityNextBlow` tells it, and the use goes on.
- What has settled can still fail to hit: a shot strikes whatever it meets on its way, an area whoever is in it at the effect, and a blow can be [avoided](combat.md#avoidance).
- Any other refusal at the effect, such as by `needs`, `costs` or a protection, ends the use. So does a target that dies or leaves during the wind-up.

### What ends a use

| Order | Before the recovery | In the recovery |
|---|---|---|
| A walk, a stop | Ends it, or waits with `moveEndsUntil`. | The user walks. |
| An ability with a mark of `endedBy` | Ends it. | Ends it. |
| Any other ability | Waits. | Waits. |
| One with `isImmediate` | Both go on. | Both go on. |

- With `"moveEnds": false` a walk ends only the run, and the user walks while the rest goes on. A stop ends the use all the same. For a user who stands until the effect, take `"moveEndsUntil": 0`.
- With `moveEndsUntil` a walk or a stop that comes from that share of the wind-up on waits until the effect or the miss, and then ends what is left of `lasts`, of the shots of `every` and of the blows of a swing. With 0.5 the user can break off a swing in its first half. A [reaction](ability-reactions.md) is ended at any time before the recovery.
- An order that is refused, such as for its cooldown, ends nothing. A target out of reach is no refusal: the user goes there.
- A new order takes the place of all before it, also of one that waits or `repeats`.
- What was paid is not given back, and a cooldown that has begun goes on.
- Two abilities that end each other let their user skip both recoveries. A cooldown prevents that.

### How many attack at once

If the game limits the attackers of one target, each counts there for their `attackWeight` once near, and waits while the sum would be above the limit. With 0 they never wait for it, but with `takesPlace` still for a free place. The weight is worked out as the approach begins. With `takesPlace` it counts until the order ends, and otherwise until the user is in reach. Nothing is reserved, so somebody with a high weight can wait for long while lighter ones come in. A brain reads what is left as [`attack_room`](ai-choices.md).

### Sight for some users

`"needsSight": "not user.is_led"` lets a guard shoot only at whom they see, while a hero whom the player sends shoots into the crates in the way. It is asked at each check.

## Whose deed it is

With `"source": "maker"` blows, harm, healing and statuses count for whoever gave the user the ability or created the user, such as for a totem or a mark that bursts:

```json
{ "id": "mark_bursts", "on": "dies", "source": "maker", "targets": "self",
  "do": [{ "area": { "sphere": 4, "counts": "enemy",
    "do": [{ "strike": { "harm": [{ "kind": "shadow", "least": "user.power + 2 * maker.level" }] } }] } }] }
```

- `enemy` and the other kinds of the game are as the maker sees them. `self` and `anybody` are as the user does.
- Formulas can read the `maker`. Of one who is gone each name is 0, and nobody is an `enemy`.
- No reaction answers it, such as the `kills` of the maker.
- A maker who is dead still has their numbers and their side. What strikes after they are gone counts for nobody.
- The user still pays, and range, cooldown and the weapon are theirs. What it creates is made by the user.
- If the maker was created too, whoever created them counts. For an ability of one's own, or from an item, it is the user. So it is for what a spawner or a level creates.

## Effects

Each entry of `do` and `onHit` has exactly one of the first eleven:

| Field | Type | Meaning |
|---|---|---|
| [`strike`](ability-effects.md#strike) | object | A blow at the target. |
| [`shoot`](ability-shots.md#shoot) | object | Shots. |
| [`area`](ability-effects.md#area) | object | Effects on all in a sphere, a cone or a lane. |
| [`chain`](ability-effects.md#chain) | object | Effects that go on from one to the next. |
| [`delayed`](ability-effects.md#delayed) | object | Effects that come later, once or several times. |
| [`harms`](ability-effects.md#harms) | object | Harm over time that is no blow. Needs `to` and `over`. |
| [`gives`](ability-effects.md#gives) | object | Amounts to give or take. Needs `to`. |
| [`releases`](ability-shots.md#letting-them-go) | ability id | Lets go the shots that circle. |
| `command` | text | A [command](ability-effects.md#commands), with its arguments beside it. |
| `attach` | rule | A rule for the one in `to`. |
| `sets` | list | [Facts](facts.md) to change. |
| `to` | `user`, `target` | Who gets `gives`, `harms` or `attach`. For `attach` also a thing of a level. |
| `over` | formula, seconds | With `gives` or `harms`: over how long. |
| `every` | number above 0, by default 1 | With `over`: about how many seconds are [between two beats](ability-effects.md#beats). |
| `beatsAtStart` | flag, by default false | With `over`: whether the first beat comes at once. |
| `again` | text, by default `adds` | With `over`: how it meets what is [still coming](harm.md#the-rules-oreharm-over-time-and-oreheal-over-time). For `gives` `adds`, `extends` or `joins`, for `harms` `adds`, `renews`, `refuses` or `keepsStronger`. |
| `when` | condition | Asked when its turn comes. It does not hold if somebody that it reads is missing, also with `not`. |
| `chance` | formula | How likely it is done, from 0 to 1. In an `area` it is drawn for each target. |

- Each effect sees what those before it have done, such as a death or a changed fact, and what others did about that. Of two effects that exclude each other, put the one first whose condition the other cannot make true.
- Where the ability is aimed is settled at the start, also if an effect moves somebody.
- If the user dies in between, the rest is still done. If they are gone, what needs them is left out.
- An effect that needs a target is left out where there is none.

## Leaves

What stays after the effect: an entity, such as an aura, a trap or a creature, or a rule. The first of its ends counts.

```json
"leaves": { "create": "wolf", "until": "user", "limit": 2, "placement": { "least": 3, "most": 8 } }
```

| Field | Type | Default | Meaning |
|---|---|---|---|
| `create` | entity id | none | What it creates at the target or the point. |
| `attach` | rule | none | A rule in place of `create`. |
| `to` | `user`, `target` | `user` | Who gets the rule. |
| `carriedBy` | `user`, `target` | none | Who carries a volume that is created. |
| `within` | number | 5, unless the game says otherwise | How many metres off somebody with a body may stand if the place is taken. |
| `placement` | object | none | [How far off](#some-way-off) it comes. |
| `until` | one or list | none | Ends: `user` or `target` when they die or are removed, `action` with `lasts`. |
| `seconds` | formula | none | How long it stays. |
| `after` | formula | none | How many seconds after the effect it comes. |
| `limit` | formula | none | How many the user can have out, rounded and 1 at least. |
| `atLimit` | `refuses`, `replacesOldest` | `refuses` | What a use does at the `limit`. |
| `isToggle` | flag | false | A second use turns it off, for free. |

- Without `until`, `seconds` and `isToggle` it is refused. If it should stay for good, write `"until": []`.
- What it creates faces the way that the user looks.
- Without free ground the use is refused before the wind-up, and nothing is paid. If the place is taken during the wind-up, the use is paid and nothing comes.
- `user` in `until` also counts when they leave the world. `seconds` goes on when they are dead or gone.
- With `after` it counts for `limit` from the effect on, and an end of `until` keeps it from coming. Otherwise it comes also if the user is dead. It comes where the target is by then.

### Some way off

| Field of `placement` | Type | Default | Meaning |
|---|---|---|---|
| `least` | formula | 0 | The least metres from the target or the point. |
| `most` | formula | required | The metres with nothing in the way. |
| `directions` | number or list | 8 | How many directions all round, 1 to 32, or a list of angles in degrees, where 0 is ahead and which turn as `facing` does. |
| `relativeTo` | `user`, `world` | `user` | What the angles count from: the look of the user, or +Z. |

One of the directions with a clear way of at least `least` metres is drawn. If there is none, the use is refused. With `after` the place is drawn at the effect and kept, also if the target goes on.

## Ai

Hints for a [brain](ai-abilities.md), not for orders of a player.

| Field | Type | Default | Meaning |
|---|---|---|---|
| `if` | condition | always | When it is of use, such as `target.life_share < 0.5`. |
| `weight` | formula | 1 | How often it is chosen against others, and which target is best. With 0 never. |
| `chance` | formula | 1 | How likely it is considered at a [beat](ai-abilities.md#a-beat-with-a-chance). Reads the `user`. A choice without `every` does not ask for it. |
| `aimsAt` | `enemy`, `self` | `enemy` | For a `point`: under whom it is aimed. |
| `reaches` | whole number | 1 | How many its `area` has to reach. |
| `picks` | `best`, `first` | `best` | The target with the most reached and the highest `weight`, or the [first of the brain](ai-abilities.md#the-first-target-and-not-the-best). |
| `apart` | number | none | Not for a target within so many metres of one for whom another of the group uses it. |
| `autocast` | flag | false | Whether a player can [switch it on](ai-abilities.md#what-a-player-switches-on). Not with `on`. |

A toggle that is on, and an ability whose `limit` is reached, are not chosen.

## What the formulas read

- The roles are `user` and `target`. `distance`, `bearing`, `behind` and `height` are between the two, and `distance` and `height` count from the ground under one to that under the other.
- Only the `user` is read by `range`, `cooldown`, `costs`, `takes`, `limit`, `placement`, `attackWeight`, and the sizes and counts of areas, shots and chains. `chance` beside `on` also reads the harm that it answers.
- An effect in `do` can read the [`item`](item-use.md#items-in-use) that is used, and a reaction [the harm that it answers](ability-reactions.md#the-harm-that-it-answers).

### Numbers that rules change

[`abilities:change`](ability-rules.md#abilitieschange) changes these by name. The game can add others.

| Name | The number |
|---|---|
| `range` | `range.most` |
| `cost` | Each cost. |
| `cooldown` | The seconds of the cooldown. |
| `wind_up`, `recovery` | The two times. |
| `area` | The radius of each area, or the length of a lane. |
| `shots` | How many shots leave. |
| `turns` | How many turns a chain has. |

Rules cannot bring costs and cooldowns below a fifth of what is written, unless the game says otherwise.
