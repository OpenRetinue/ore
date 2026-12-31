# Rules

A rule is something that an entity has and that acts by itself, such as a poison, a lock or a brain.

```json
[
  { "id": "guard", "rules": {
      "sight": { "rule": "ai:sight", "range": 12 },
      "safe": { "rule": "ore:invulnerable", "while": "not ritual_done" } } },
  { "id": "blind_guard", "inherits": "guard", "rules": { "sight": { "range": 2 }, "safe": null } }
]
```

## Fields

| Field | Type | Default | Meaning |
|---|---|---|---|
| `rule` | name | required | Which rule it is, from the [table](#all-rules) or of the game. |
| `while` | [condition](formulas.md) | none | The rule acts only while this holds. |

The other fields are those of the rule.

## Where a rule is written

| Field | Of | Form |
|---|---|---|
| `rules` | an [entity](entities.md), or a thing of a [level](levels.md) | table by name |
| `gives` | a [status](statuses.md), a [modifier](item-modifiers.md) or a step of an [item set](item-sets.md) | table by name |
| `gives` | an [attribute](attributes.md) or a [spawner](spawners.md) and its waves | list |
| `group`, `members`, `leader`, `summoned` | a [stance](stances.md) | tables by name |
| `attach` | an [action](commands.md), with `to` | one rule |
| `attach` | what an ability [leaves](abilities.md#leaves), with `to` | one rule |
| `attach` | the rule `growth:on-level` | list |

- The names in a table serve to change or remove a rule in a definition that inherits. For another kind of rule, remove the old one with `null` and use a new name.
- The rules begin in the order in which they are written, those of the parents first.

## A rule under a condition

- While `while` fails, the rule sleeps: what it started ends, and its time stands still. It then goes on with what it remembers. A mechanism and a platform keep their place, and a thing stays locked.
- **This is the way for whatever a scene changes for good.** The scene sets the fact `ritual_done`, and the guard can be harmed from then on, also if they were not in the world at the time.
- It reads [facts](facts.md) of the world, and attributes, marks and facts of the owner, as `owner.calmed`. The owner of a rule of an item is its wearer, or the item itself while nobody wears it, for a rule that acts then too, such as [`things:cue`](things.md#thingscue). It cannot read what changes without notice, as for the [needs of an item](items.md#needs).
- `sets` cannot give a fact to somebody who may be away. The command `set_fact` can.
- What the rule itself gives does not count for its own condition.

## How long a rule lasts

A rule that an entity is made with lasts until the entity is removed. One that is attached in play lasts until its owner dies. The page of a rule says when it ends earlier.

## All rules

These are for content to write. The game can add more, and lacks those of parts that it does not use.

| Rule | Page |
|---|---|
| `abilities:bar` | [ability-rules](ability-rules.md#abilitiesbar) |
| `abilities:change` | [ability-rules](ability-rules.md#abilitieschange) |
| `abilities:deflects` | [ability-rules](ability-rules.md#abilitiesdeflects) |
| `abilities:guarded` | [ability-rules](ability-rules.md#abilitiesguarded) |
| `abilities:known` | [ability-rules](ability-rules.md#abilitiesknown) |
| `abilities:replaces-next-use` | [ability-rules](ability-rules.md#abilitiesreplaces-next-use) |
| `ai:brain` | [ai-brain](ai-brain.md#aibrain) |
| `ai:calls-for-help` | [ai-awareness](ai-awareness.md#aicalls-for-help) |
| `ai:dormant` | [ai-awareness](ai-awareness.md#aidormant) |
| `ai:faces-enemy` | [groups](groups.md#aifaces-enemy) |
| `ai:finds-pack` | [groups](groups.md#aifinds-pack) |
| `ai:forced-target` | [moods](moods.md#aiforced-target) |
| `ai:guard-summoner` | [ai-brain](ai-brain.md#aiguard-summoner) |
| `ai:guard-thing` | [ai-brain](ai-brain.md#aiguard-thing) |
| `ai:home` | [ai-brain](ai-brain.md#aihome) |
| `ai:keeps-set` | [ai-brain](ai-brain.md#aikeeps-set) |
| `ai:knows-starter` | [ai-awareness](ai-awareness.md#aiknows-starter) |
| `ai:mood` | [moods](moods.md#aimood) |
| `ai:routine` | [ai-brain](ai-brain.md#airoutine) |
| `ai:shared-awareness` | [ai-awareness](ai-awareness.md#aishared-awareness) |
| `ai:sight` | [ai-awareness](ai-awareness.md#aisight) |
| `ai:signal-on-sight` | [ai-awareness](ai-awareness.md#aisignal-on-sight) |
| `ai:target-bonus` | [ai-choices](ai-choices.md#aitarget-bonus) |
| `ai:threat` | [ai-threat](ai-threat.md#aithreat) |
| `ai:threat-bonus` | [ai-threat](ai-threat.md#aithreat-bonus) |
| `amounts:fill` | [amounts](amounts.md#the-rule-amountsfill) |
| `attributes:change` | [attributes](attributes.md#the-rule-attributeschange) |
| `entities:spawner` | [spawners](spawners.md) |
| `entities:transient` | [entities](entities.md#entitiestransient) |
| `groups:belongs` | [groups](groups.md#groupsbelongs) |
| `groups:defeat` | [groups](groups.md#groupsdefeat) |
| `growth:on-level` | [attributes](attributes.md#the-rule-growthon-level) |
| `growth:share` | [attributes](attributes.md#growthshare) |
| `items:draw-stock` | [trade](trade.md#filled-anew) |
| `items:store` | [trade](trade.md#the-rule-itemsstore) |
| `ore:absorbs` | [harm](harm.md#the-rule-oreabsorbs) |
| `ore:animate` | [order-rules](order-rules.md#oreanimate) |
| `ore:approach-style` | [order-rules](order-rules.md#oreapproach-style) |
| `ore:controlled` | [groups](groups.md#orecontrolled) |
| `ore:face` | [movement](movement.md#oreface) |
| `ore:fling` | [movement](movement.md#orefling) |
| `ore:formation` | [groups](groups.md#oreformation) |
| `ore:gather` | [order-rules](order-rules.md#oregather) |
| `ore:harm-bonus` | [harm](harm.md#the-rule-oreharm-bonus) |
| `ore:harm-over-time` | [harm](harm.md#the-rules-oreharm-over-time-and-oreheal-over-time) |
| `ore:heal-over-time` | [harm](harm.md#the-rules-oreharm-over-time-and-oreheal-over-time) |
| `ore:hold` | [combat](combat.md#orehold) |
| `ore:hover` | [movement](movement.md#orehover) |
| `ore:invulnerable` | [harm](harm.md#the-rule-oreinvulnerable) |
| `ore:jump` | [movement](movement.md#orejump) |
| `ore:jump-to` | [order-rules](order-rules.md#orejump-to) |
| `ore:let-fall` | [movement](movement.md#orelet-fall) |
| `ore:lift` | [movement](movement.md#orelift) |
| `ore:move-to` | [order-rules](order-rules.md#oremove-to) |
| `ore:push` | [movement](movement.md#orepush) |
| `ore:ragdoll` | [movement](movement.md#oreragdoll) |
| `ore:remove` | [order-rules](order-rules.md#oreremove) |
| `ore:shares-harm` | [harm](harm.md#the-rule-oreshares-harm) |
| `ore:slow-time` | [slow time](slow-time.md) |
| `ore:steer` | [movement](movement.md#oresteer) |
| `ore:turn-to` | [order-rules](order-rules.md#oreturn-to) |
| `ore:walk` | [movement](movement.md#orewalk) |
| `ore:weapon-harm` | [items](items.md#the-rule-oreweapon-harm) |
| `ore:weapon-number` | [items](items.md#the-rule-oreweapon-number) |
| `regions:exit` | [arrivals](arrivals.md#fields) |
| `regions:keeps-awake` | [pieces](pieces.md#regionskeeps-awake) |
| `roster:limits` | [party](party.md#rosterlimits) |
| `stances:chosen` | [stances](stances.md#stanceschosen) |
| `stances:offered` | [stances](stances.md#stancesoffered) |
| `statuses:active` | [statuses](statuses.md#giving-and-ending-one) |
| `things:affects` | [thing-platforms](thing-platforms.md#thingsaffects) |
| `things:blocks` | [things](things.md#thingsblocks) |
| `things:cooldown` | [things](things.md#thingscooldown-and-thingsend-cooldowns) |
| `things:cue` | [things](things.md#thingscue) |
| `things:cycle` | [things](things.md#thingscycle) |
| `things:end-cooldowns` | [things](things.md#thingscooldown-and-thingsend-cooldowns) |
| `things:ground` | [thing-platforms](thing-platforms.md#thingsground) |
| `things:hidden` | [things](things.md#thingshidden) |
| `things:mechanism` | [things](things.md#thingsmechanism) |
| `things:platform` | [thing-platforms](thing-platforms.md#thingsplatform) |
| `things:spills` | [thing-platforms](thing-platforms.md#thingsspills) |
| `things:usable` | [things](things.md#thingsusable) |

The engine gives these itself, and content has no need to write them:

| For | Rules |
|---|---|
| [abilities](ability-rules.md#other-rules) | `abilities:action`, `abilities:chain`, `abilities:comes-later`, `abilities:death-effect`, `abilities:delayed`, `abilities:lasts`, `abilities:left`, `abilities:made`, `abilities:shot`, `abilities:shot-reaction`, `abilities:shown-apart`, `abilities:spreading-area`, `abilities:staged-prop`, `abilities:staged-prop-scale`, `abilities:staged-shot`, `abilities:staged-use`, `abilities:stands-for`, `abilities:telegraphed`, `abilities:use` |
| [brains and what they know](ai.md) | `ai:awareness`, `ai:calls-of-all`, `ai:change-threat`, `ai:guard`, `ai:ignored`, `ai:investigates`, `ai:known`, `ai:moods` |
| [talks](talks.md) | `dialogue:conversation`, `dialogue:takes-part` |
| [scenes](scenes.md), [triggers](triggers.md) and [quests](quests.md) | `narrative:end-scene`, `narrative:in-scene`, `narrative:play-again`, `narrative:play-scene`, `narrative:quests`, `narrative:run-scene`, `narrative:scene-line`, `narrative:scene-stage`, `narrative:trigger`, `narrative:triggers` |
| [spawners](spawners.md) | `entities:spawn`, `entities:spawn-loss`, `entities:spawned`, `ore:spawned-death` |
| what somebody [holds](entities.md#holds), [drops](entities.md#drops) and what becomes of [the dead](entities.md#death) | `entities:hold-at-start`, `entities:hold-again`, `entities:drop-loot`, `ore:dropped`, `ore:vanishing` |
| [items](items.md), [their modifiers](item-modifiers.md) and [trade](trade.md) | `items:pick-up`, `items:hand-over`, `items:make`, `items:made`, `items:kept-stock`, `ore:switching-set` |
| [things](things.md) | `things:occupied`, `things:ride`, `things:show`, `things:use` |
| [the hour and the day](clock.md) | `clock:world` |
| [explored ground](pieces.md#explored-ground) | `exploration:world`, `exploration:explorer` |
| [movement](movement.md) and [orders](order-rules.md) | `ore:aloft`, `ore:limp`, `ore:approach`, `ore:keep-place`, `ore:wait`, `ore:awaits`, `ore:jump-recovery` |
| [`ore:hold`](combat.md#orehold) | `ore:held` |
| [groups](groups.md), [the party](party.md) and [stances](stances.md) | `ore:member`, `roster:leaving`, `stances:given` |
| [experience](attributes.md#earning-experience) | `growth:earn` |
