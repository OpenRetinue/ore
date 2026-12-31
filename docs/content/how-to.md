# How do I ...

Each answer has the smallest content that works, and links to the page that explains it.

**[Things of a level](how-to-things.md)**

- [A barrel that breaks and drops loot](how-to-things.md#a-barrel-that-breaks-and-drops-loot)
- [A chest](how-to-things.md#a-chest)
- [A wall that can be broken](how-to-things.md#a-wall-that-can-be-broken)
- [A door with a key](how-to-things.md#a-door-with-a-key)
- [Rubble that is cleared, and a bridge that falls](how-to-things.md#rubble-that-is-cleared-and-a-bridge-that-falls)
- [A rock that sinks, and a wall that rises](how-to-things.md#a-rock-that-sinks-and-a-wall-that-rises)
- [A pillar that rises where a plate was](how-to-things.md#a-pillar-that-rises-where-a-plate-was)
- [A trap](how-to-things.md#a-trap)
- [A ghost that sets off no traps](how-to-things.md#a-ghost-that-sets-off-no-traps)
- [A trap that somebody lays](how-to-things.md#a-trap-that-somebody-lays)
- [An ambush with waves](how-to-things.md#an-ambush-with-waves)
- [A gate that closes at night](how-to-things.md#a-gate-that-closes-at-night)
- [A bed to sleep in until morning](how-to-things.md#a-bed-to-sleep-in-until-morning)
- [Difficulty](how-to-things.md#difficulty)

**[People and creatures](how-to-people.md)**

- [A merchant's guard](how-to-people.md#a-merchants-guard)
- [Companions who wait for their leader to attack](how-to-people.md#companions-who-wait-for-their-leader-to-attack)
- [A healer who heals by themselves while the player leads them](how-to-people.md#a-healer-who-heals-by-themselves-while-the-player-leads-them)
- [A companion who waits in the camp](how-to-people.md#a-companion-who-waits-in-the-camp)
- [An enemy who goes for healers and the weak](how-to-people.md#an-enemy-who-goes-for-healers-and-the-weak)
- [An enemy who lies there until somebody comes](how-to-people.md#an-enemy-who-lies-there-until-somebody-comes)
- [A summoned creature that goes with its owner](how-to-people.md#a-summoned-creature-that-goes-with-its-owner)
- [Mind control](how-to-people.md#mind-control)
- [A smith who buys and sells](how-to-people.md#a-smith-who-buys-and-sells)
- [A smith who works by day and sleeps at night](how-to-people.md#a-smith-who-works-by-day-and-sleeps-at-night)
- [A monster with skills from the skill tree](how-to-people.md#a-monster-with-skills-from-the-skill-tree)

**[Attacks and spells](how-to-abilities.md)**

- [A spell that slows time](how-to-abilities.md#a-spell-that-slows-time)
- [A totem that heals those around it](how-to-abilities.md#a-totem-that-heals-those-around-it)
- [A poison](how-to-abilities.md#a-poison)
- [An effect that goes on to the next](how-to-abilities.md#an-effect-that-goes-on-to-the-next)
- [A combo of two characters](how-to-abilities.md#a-combo-of-two-characters)
- [A guard that breaks](how-to-abilities.md#a-guard-that-breaks)
- [An effect that comes later](how-to-abilities.md#an-effect-that-comes-later)
- [A barrage of meteors, with signs on the ground](how-to-abilities.md#a-barrage-of-meteors-with-signs-on-the-ground)
- [A leap that strikes where it lands](how-to-abilities.md#a-leap-that-strikes-where-it-lands)
- [A push off a cliff](how-to-abilities.md#a-push-off-a-cliff)
- [A lift and a slam](how-to-abilities.md#a-lift-and-a-slam)
- [Telekinesis](how-to-abilities.md#telekinesis)
- [A shield skill](how-to-abilities.md#a-shield-skill)
- [A shield and a spell that turn shots away](how-to-abilities.md#a-shield-and-a-spell-that-turn-shots-away)
- [A dome that keeps shots out](how-to-abilities.md#a-dome-that-keeps-shots-out)
- [A ward on an ally that takes harm](how-to-abilities.md#a-ward-on-an-ally-that-takes-harm)
- [One who takes harm for the others](how-to-abilities.md#one-who-takes-harm-for-the-others)
- [A shield bearer who steps in for an ally](how-to-abilities.md#a-shield-bearer-who-steps-in-for-an-ally)
- [A knight who raises a shield in time](how-to-abilities.md#a-knight-who-raises-a-shield-in-time)

**Here**

- [A quest with a reward](#a-quest-with-a-reward)
- [Why does nobody walk there?](#why-does-nobody-walk-there)

## What the examples share

A hero, a wolf that is their enemy, coins, and the numbers of an actor. A game with these files loads every example, if its [setup](../programming/setup.md) has the calls for what the example uses.

The [demo game](../../examples/DemoGame/README.md) has an `actor`, a `hero`, a `wolf`, `max_life` and `level` of its own. To try an example there, leave these out and add the rest.

`attributes/shared.json`

```json
[{ "id": "max_life", "is": 100 },
 { "id": "armour", "is": 0 },
 { "id": "level", "is": 1, "grows": { "experience": [0, 100, 300] } }]
```

`entities/shared.json`

```json
[{ "id": "actor", "body": { "radius": 0.4, "height": 1.8 }, "amounts": ["life"] },
 { "id": "hero", "inherits": "actor", "learns": true },
 { "id": "wolf", "inherits": "actor", "attributes": { "max_life": 30 } },
 { "id": "coin", "isItem": true }]
```

## A quest with a reward

`facts/quest.json`

```json
[{ "id": "asked_by_smith", "type": "flag" }, { "id": "wolves_killed", "type": "number" }]
```

`quests/quest.json`

```json
[{ "id": "wolf_hunt", "startsWhen": "asked_by_smith",
   "tasks": [{ "id": "kill_wolves", "count": "wolves_killed", "to": 3 }],
   "outcomes": [{ "id": "done", "after": ["kill_wolves"],
     "rewards": [{ "kind": "gold", "amount": 50 }],
     "do": [{ "command": "share_experience", "who": "party", "attribute": "level", "amount": 100 }] }] }]
```

- A quest reads facts and is told nothing. A talk or a trigger sets `asked_by_smith`, and the game counts the wolves.
- `gold` is a kind of reward of the game. See [quests](quests.md).

## Why does nobody walk there?

Most often a step is higher than the game allows, 0.4 m if it sets nothing else, or a slope is steeper than 45 degrees.

- **A narrow opening:** a door needs a little more than the width of the walker, 1 m with the usual settings.
- **A wall** that the game gives as ground is walked on. Whoever builds the level gives it no walkable layer.
- **[Terrain](terrains.md)** changes how fast somebody walks and does not decide who may.
- **A thing** in the way: see [`things:blocks`](things.md#thingsblocks).
