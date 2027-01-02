# Refusals

When something that was asked for does not happen, the engine gives a reason. Each has a kind, such as `abilities:too_far`, by which a game chooses its own words.

## Your own reasons

The `needs` of an [ability](abilities.md), a [thing](things.md) or an [item](items.md#needs) name a reason of the game, such as `needs_strength`:

```json
{ "id": "helm", "isItem": true, "takes": { "head": 1 }, "needs": [{ "if": "strength >= 30", "reason": "needs_strength" }] }
```

Many of the kinds below also tell a number, an item or a name, such as the seconds until an ability is ready.

## Rules, orders and walking

| Kind | Meaning |
|---|---|
| `ore:gone` | It does not exist, or no longer. |
| `ore:not-targetable` | They are hidden with `targetable` false. |
| `ore:controlled` | Somebody else controls them. |
| `ore:ended` | The rule was ended. |
| `ore:stronger-present` | They have a stronger one already. |
| `ore:same-as-present` | They have or do that already. |
| `ore:step-before-failed` | A step before it in the line has failed. |
| `ore:no-waiting-step` | The step to take out has begun and is no wait, or is gone. |
| `ore:too-many-steps` | Too many orders follow each other. |
| `ore:nothing-to-wait-for` | The step to wait for is not there. |
| `ore:waits-in-circle` | Two would wait for each other. |
| `ore:awaited-failed` | The step that they waited for has failed. |
| `ore:awaited-missed` | That step has missed its target. |
| `ore:awaited-lacks-state` | That step is done, without the state it was to bring. |
| `ore:awaited-gone` | Whoever they waited for is gone. |
| `ore:waited-too-long` | They have waited too long. |
| `ore:taken` | Somebody else has it. |
| `ore:dropped` | Too much was asked for at once. |
| `ore:unsettled` | No save now, since something still waits. |
| `ore:failed` | An error has stopped it. |
| `ore:held` | Something holds them, such as a stun. |
| `ore:stopped` | The state of its owner ends the rule, such as being down. |
| `ore:claim-lost` | What the rule held is lost. |
| `ore:asker-ended` | The rule that asked for it has ended. |
| `ore:asker-asleep` | The rule that it was to end with sleeps. |
| `ore:bound-gone` | What the rule was bound to is gone or dead. |
| `ore:owner-dead` | The owner of the rule is dead. |
| `ore:owner-away` | The owner is away. |
| `ore:owner-down` | The owner is down. |
| `ore:outside` | The owner has left the volume. |
| `ore:no-place` | Nobody can stand there. |
| `ore:no-room-for-all` | Not all of them find a place there. |
| `ore:no-way` | No way leads there. |
| `ore:stuck` | They come no further. |
| `ore:not-aloft` | Nothing holds them in the air, or the user holds nobody. |
| `ore:not-movable` | The lift that holds them has no `moveSpeed`. |
| `ore:moved` | Something else moves them, such as a throw. |
| `ore:put-elsewhere` | They were put somewhere else on the way. |
| `ore:walk-ended` | Something else ended the walk. |
| `ore:too-many-attackers` | Too many attack the target already. |
| `ore:nowhere` | The place to create something at is nowhere. |
| `ore:cannot-create-so-many` | A spawner cannot make that many now. |

## Life, groups and stances

| Kind | Meaning |
|---|---|
| `ore:dead` | The target is dead. |
| `ore:not-dead` | It is to be revived and is not dead. |
| `ore:away` | Somebody in it is away. |
| `ore:not-away` | It is to return and is not away. |
| `ore:not-up` | Whoever does it is down or dead. |
| `ore:could-not-stand` | The new life would be too low to stand, or the full life of whoever is to be revived is. |
| `ore:invulnerable` | Nothing can harm them now. |
| `ore:not-regaining` | The amount does not come back now. |
| `ore:no-amount` | They do not have this amount. |
| `ore:learns-nothing` | They have no `learns`, so they gain no experience and buy no ranks. |
| `ore:paid-already` | Their death has brought its experience already. |
| `ore:not-member` | They are not in the group. |
| `groups:other-stage` | The group is at another stage, such as a return without a defeat. |
| `stances:not-offered` | Their group does not offer the stance. |
| `ore:switching-set` | They are changing their weapons. |

## Items and trade

| Kind | Meaning |
|---|---|
| `ore:elsewhere` | The item is not there any more, or not with them. |
| `ore:does-not-join` | The two are not alike, or do not hold the same. |
| `ore:does-not-fit` | It cannot be worn there. |
| `ore:slot-taken` | Something else is worn there. |
| `ore:requirement` | The game does not let them wear it. |
| `ore:no-room` | There is no room for it. |
| `ore:not-enough` | They cannot pay, or the pile has fewer. |
| `ore:amount-full` | It would become an amount that is full. |
| `ore:does-not-trade` | They do not trade now. |
| `ore:price-changed` | The price is worse than the one shown. |
| `ore:not-for-sale` | The store does not sell it. |
| `ore:not-wanted` | The store does not buy it. |
| `ore:holds-others` | Something lies in it, such as in a bag. |
| `ore:item-empty` | Nothing is left in it. |
| `ore:item-in-use` | Somebody is about to use it. |
| `ore:item-full` | It is full already. |
| `ore:item-no-use` | It is to be charged and has no `use`. |
| `ore:item-gone` | It is gone, or they may not have it. |
| `ore:item-changed` | Something else has changed its modifiers meanwhile. |
| `ore:no-higher-rarity` | It is to be raised by a rarity, and there is none for it. |
| `ore:item-level-too-low` | Its item level is too low for the next rarity. The number is the level that it needs. |
| `ore:nothing-missing` | All that it would give is full. |
| `ore:not-enough-items` | Items to use up are missing. |
| `ore:not-in-use` | The weapon is not in their hand. |
| `ore:cannot-hold` | They cannot hold it. |

## Moving items by hand

| Kind | Meaning |
|---|---|
| `items:outside` | It sticks out of the grid. |
| `items:covers-several` | It covers several items. |
| `items:already-worn` | It is worn there already. |
| `items:no-swap` | Something lies there that it cannot swap with. |
| `items:no-grid` | There is no grid to put it in. |
| `items:no-use` | It cannot be used, set in or put on. |
| `items:needs-target` | It has to be aimed at something. |
| `items:several-come-off` | Too much would come off for it. |

## Abilities

| Kind | Meaning |
|---|---|
| `abilities:cannot_act` | The user is down, dead, away or held. |
| `abilities:wrong_target` | It is not for this target. |
| `abilities:cooling_down` | It is not ready yet. |
| `abilities:too_expensive` | It costs more than there is. |
| `abilities:not_full` | An amount that has to be full is not. |
| `abilities:group_changed` | The user has just changed their group. |
| `abilities:too_near` | The target is too near. |
| `abilities:too_far` | The target is too far away. |
| `abilities:no_sight` | Something is in between. |
| `abilities:no_place` | A thing of a level from which it [shoots](ability-shots.md#a-shot-from-a-place) is not there. |
| `abilities:no_room` | What it creates has no room there. |
| `abilities:no_way` | The user cannot get there. |
| `abilities:limit` | There is enough of what it creates. |
| `abilities:no_use` | A brain has no reason to use it now. |
| `abilities:only_reacts` | Only an event starts it. |
| `abilities:interrupted` | Harm or something else has ended it. |
| `abilities:bar_empty` | Nothing is on this place of the bar. |
| `abilities:bar_full` | The row of the bar is full. |
| `abilities:nothing_stored` | Nothing is stored under this number. |
| `abilities:not_known` | They do not have it now, such as while its book is off. |
| `abilities:not_learned` | They have it with none of their sets. |
| `abilities:prop-nowhere` | The [prop](props.md) has not been brought anywhere yet. |

## Growth, things and journeys

| Kind | Meaning |
|---|---|
| `growth:points` | The next rank costs more points. |
| `growth:unknown_cost` | The formula of its cost gives no number. |
| `growth:highest_rank` | It has its highest rank. |
| `growth:unavailable` | It cannot be bought. |
| `things:cooldown` | The thing is ready later. |
| `things:in-use` | Somebody uses it. |
| `things:locked` | It is locked. |
| `things:used-up` | It is used up. |
| `things:in-the-way` | Somebody is in the way. |
| `regions:travelling` | A journey is under way. |
| `regions:closed` | Nobody can travel there yet. |
| `regions:held` | A region is still needed that is never there [together with the new one](pieces.md#regions-over-each-other). |

## The party

| Kind | Meaning |
|---|---|
| `roster:none` | They are in no group with a [roster](party.md). |
| `roster:full` | The group is full. |
| `roster:reserve-full` | The reserve is full. |
| `roster:not-in-reserve` | They are not in the reserve. |
| `roster:stays` | They never leave the group. |
| `roster:last` | Nobody else in the group would be up. |
| `roster:no-home` | No level has a place for them. |

## Brains, talks and quests

| Kind | Meaning |
|---|---|
| `ai:no-autocast` | The ability has no `ai.autocast`. |
| `ai:no-enemy` | There is no enemy. |
| `dialogue:broken-off` | The talk was broken off. |
| `dialogue:no-way` | No way leads to where they can be seen. |
| `dialogue:nothing-to-say` | They have nothing to say. |
| `dialogue:attacked` | Somebody in it was attacked. |
| `dialogue:not-now` | The talk does not wait for that. |
| `dialogue:text-changed` | Its text goes on elsewhere than before, such as by a line that is not always there. |
| `dialogue:has-party` | No save: somebody of the party talks. |
| `quests:nobody` | The quest names somebody who is nobody. |
| `ore:replaced` | Another order took the place of that of a scene. |
| `narrative:no-name` | A signal can wait only for somebody with a name. |

## Scenes

| Kind | Meaning |
|---|---|
| `scenes:has-party` | No save: somebody of the party is in a scene, or away because of one. |
| `scenes:on_already` | It is on already. |
| `scenes:has_happened` | It has happened as often as its `times` allows. |
| `scenes:no-activator` | It needs an `activator` and has none. |
| `scenes:not-on` | It is not on. |
| `scenes:cannot-skip` | It cannot be skipped. |
| `scenes:gone` | The content no longer has it. |
| `scenes:stopped` | It was stopped. |
| `scenes:people-missing` | Its people were not found. |
| `scenes:busy` | Somebody in it is in another scene, or another scene has an actor of the same name. |
| `scenes:in-another` | Another scene has taken whoever does the step. |
| `scenes:waits` | It waits for its people, or for those who can still come. |
| `scenes:not-ready` | The places of its actors are not there yet, or somebody has still to leave the stage. |
| `scenes:stage-apart` | It plays in a region that is never there together with that of the party. |
| `scenes:no-origin` | It was to be played elsewhere and has no `origin`. |
| `scenes:no-ground` | Somebody cannot stand where they begin or where a step takes them, after it was [moved](scene-actors.md#a-scene-that-is-played-elsewhere). |
| `scenes:not-free` | Somebody in it is not free, as the game says. |
| `scenes:camera-taken` | Another scene has the camera. |
| `scenes:exception` | An error has stopped it. |
| `scenes:late` | A step took too long, or counted after its `effectTime`. |
| `scenes:given-back` | A step before has given back the camera or the control. |
| `scenes:step-failed` | A step has failed. |
