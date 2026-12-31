# AI

An actor acts by itself if it has a brain, which chooses from a list what to do, and a sight, by which it notices others. All of the AI is rules in the `rules` of an [entity](entities.md), in what a [spawner](spawners.md) `gives`, in a [stance](stances.md) or in a [status](statuses.md). It has no folder of its own.

```json
[{ "id": "wolf", "body": { "radius": 0.4, "height": 1.0 }, "amounts": ["life"],
   "rules": {
     "known": { "rule": "abilities:known", "abilities": ["bite"] },
     "sight": { "rule": "ai:sight", "range": 20, "angle": 2.4 },
     "home": { "rule": "ai:home" },
     "brain": { "rule": "ai:brain", "reactionSeconds": 0.2, "reactionSpreadSeconds": 0.3, "choices": [
       { "choice": "ai:flee", "within": 6, "speed": 6, "belowLife": 0.25, "way": { "distance": 8, "leastDistance": 3, "safeDistance": 12 } },
       { "choice": "ai:keep-near", "distance": 15, "speed": 4 },
       { "choice": "ai:abilities", "within": 20 },
       { "choice": "ai:keep-near", "distance": 2, "speed": 3 }] } } }]
```

The wolf runs when it is badly hurt and an enemy is near. It goes back when it is 15 m from home, bites whom it sees, and otherwise stays near home. The first choice that has something to do wins.

## The rules

| Rule | What it does |
|---|---|
| [`ai:brain`](ai-brain.md#aibrain) | Decides what to do. |
| [`ai:home`](ai-brain.md#aihome) | Where the actor belongs. |
| [`ai:routine`](ai-brain.md#airoutine) | Where the actor belongs at which hour. |
| [`ai:guard-thing`](ai-brain.md#aiguard-thing), [`ai:guard-summoner`](ai-brain.md#aiguard-summoner) | Whom the actor guards. |
| [`ai:sight`](ai-awareness.md#aisight) | Notices others. |
| [`ai:shared-awareness`](ai-awareness.md#aishared-awareness) | The members of a group tell each other of enemies. |
| [`ai:calls-for-help`](ai-awareness.md#aicalls-for-help) | Tells friends near by of a blow. |
| [`ai:dormant`](ai-awareness.md#aidormant) | Lies there until something wakes it. |
| [`ai:signal-on-sight`](ai-awareness.md#aisignal-on-sight) | Gives a signal, such as a camera does. |
| [`ai:knows-starter`](ai-awareness.md#aiknows-starter) | Knows whoever set off its spawner. |
| [`ai:threat`](ai-threat.md#aithreat), [`ai:threat-bonus`](ai-threat.md#aithreat-bonus) | How much of a threat others are. |
| [`ai:mood`](moods.md#aimood) | Feels fear, rage and the like. |
| [`ai:forced-target`](moods.md#aiforced-target) | Attacks only whoever gave it, as after a taunt. |
| [`ai:target-bonus`](ai-choices.md#aitarget-bonus) | Makes some enemies more worth attacking. |
| [`ai:finds-pack`](groups.md#aifinds-pack) | Those who are alone form packs. |
| [`ai:faces-enemy`](groups.md#aifaces-enemy) | Turns a formation towards the enemy. |

## The choices of a brain

| Choice | What it does |
|---|---|
| [`ai:abilities`](ai-abilities.md#aiabilities) | Uses the abilities that the actor knows, to fight, heal or call others. |
| [`ai:attack-threat`](ai-choices.md#aiattack-threat) | Attacks as the game says. |
| [`ai:keep-near`](ai-choices.md#aikeep-near) | Follows, or goes back to where the actor belongs. |
| [`ai:flee`](ai-choices.md#aiflee) | Runs from an enemy. |
| [`ai:avoid-telegraphs`](ai-choices.md#aiavoid-telegraphs) | Walks out of the signs of enemies on the ground. |
| [`ai:investigate`](ai-choices.md#aiinvestigate) | Looks where an unseen attacker was. |
| [`ai:follow-orders-only`](ai-choices.md#aifollow-orders-only) | Does nothing. |

## What the game decides

These things are set in code, so ask whoever writes it:

| What | Without a setting |
|---|---|
| Who is an enemy of whom, and who can notice whom | The game always says it. |
| How long somebody out of sight is remembered | 3 seconds |
| In how many seconds a threat halves | 10 |
| How many others an actor knows at most. One more takes the place of somebody out of sight | 128 |
| How many friends hear an alarm of somebody who notices an enemy | None, and at most 16 if the game has alarms. |
| How far from where it belongs an actor goes for an attack (the leash) | Any distance |
| How long an actor ignores a target that it let go or could not attack | 5 seconds |
| After how long a target that could not be attacked counts again if there is no other enemy | As long as it is ignored |
| Whether a brain may replace an order of the player | No |

## Common mistakes

- **It does nothing:** a brain needs an `ai:sight`, or a friend who tells of enemies, and `ai:abilities` needs abilities from [`abilities:known`](ability-rules.md#abilitiesknown).
- **It never goes home:** without a home, a leader or somebody to guard, `ai:keep-near` has nothing to go to.
- **It heals only in a fight:** an ability for friends without an `if` in its [`ai`](abilities.md#ai) is used only while an enemy is known.
- **All react in the same moment:** give the brain a `reactionSpreadSeconds`, such as 0.2, or a [`newsDelay`](ai-brain.md#news-of-a-friend).
