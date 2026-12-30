# Groups

A group is an entity with `"isGroup": true`, such as a party or a pack of wolves. Somebody is in one group at a time. The rules here say who belongs to it, how it walks and when it is defeated.

```json
[{ "id": "wolf_pack", "isGroup": true },
 { "id": "den_wolf", "inherits": "wolf", "rules": { "pack": { "rule": "groups:belongs", "to": "den_pack", "what": "wolf_pack" } } }]
```

The first of these wolves makes the group `den_pack`, and the others join it. More about groups:

- [Stances](stances.md): how a group behaves.
- [The party](party.md): who can join and leave.
- [`ai:shared-awareness`](ai-awareness.md#aishared-awareness): what members tell each other.

The member who joined first leads, unless the game names another. While a leader is down or away, the longest member who is up stands in, or whom the game says.

## `groups:belongs`

Makes its owner a member of the group with a name. It stands in an entity, on somebody in a level or in `gives` of a [spawner](spawners.md).

| Field | Type | Default | Meaning |
|---|---|---|---|
| `to` | id | required | The name of the group. One name is one group in the whole world, so two camps need two names. |
| `what` | entity id | required | The entity of the group, from which the first one makes it. |

- The group ends when its last member leaves it or is removed, also with a region that is left. The dead are members while their bodies lie. Whoever comes later makes it anew, and it knows nothing of the one before.
- Whoever leaves the group or joins another one is not brought back, also not when their region is made again. Whoever was in it when the region was left joins it again.
- If something that is no group has the name, nobody joins, and only the log says so.
- Somebody has one of these rules, and a new one takes the place of the one before.

## `ore:member`

Makes its owner a member of a `group` until it ends. Content does not write it: `groups:belongs`, `ai:finds-pack` and the command `recruit` give it. The down, the dead and those who are away stay members. When a region is left, its people are no longer members, except in the group of the player. They join anew by `groups:belongs` or `ai:finds-pack`.

## `ai:finds-pack`

Whoever has it and is in no group looks for others to form a pack with, such as wolves who roam.

```json
{ "rule": "ai:finds-pack", "what": "wolf_pack", "within": 12, "most": 5, "with": "has_mark(wolf)", "leads": "has_mark(alpha)" }
```

| Field | Type | Default | Meaning |
|---|---|---|---|
| `what` | entity id | required | The group that a pack is made from. |
| `within` | metres | required | How near the others have to be. |
| `most` | whole number, 2 or more | required | How many belong to a pack at most. The dead do not count. |
| `with` | condition | anybody | What has to hold for the other, asked of them without a role. If the other has a `with` too, it has to hold for the owner. |
| `leads` | condition | whoever came first | What has to hold for the owner to lead. Whoever joins takes the lead if it holds for them and not for the leader. |
| `every` | seconds | 1 | How often the owner looks about while they are alone. |
| `firstAfter` | seconds | at random within `every` | When the first look comes after the owner is made or gets the rule. With 0 it comes in the next step, or up to 0.4 seconds later if more than 64 look then. The second look comes at random within `every` after `firstAfter`. |
| `rejoinsAfter` | seconds | 5 | How long the owner stays alone after they have left a group. |

- They join the pack of the nearest member they see, if it has room and is made from the same `what`. A pack goes before somebody alone who is nearer. Without one they make a pack with the nearest who is alone and looks for the same `what`. Nobody joins an enemy or somebody behind a wall.
- Two packs that meet stay two.
- When their region is made again, they look anew and may find others.

## `ore:formation`

A rule of a group. It gives the members places around their leader, and [`ai:keep-near`](ai-choices.md#aikeep-near) leads them there.

```json
[{ "id": "party", "isGroup": true, "rules": { "formation": { "rule": "ore:formation",
     "places": [{ "right": 1, "behind": 1 }, { "right": -1, "behind": 1 }, { "right": 0, "behind": 2 }] } } }]
```

| Field | Type | Default | Meaning |
|---|---|---|---|
| `places` | list of places | required | The places of the followers, each with `right` and `behind` in metres from the leader. Below 0 is left or in front. |
| `startDistance` | metres | 3 | How far a leader who is on no walk moves before the places are laid anew. |
| `startAngle` | radians | 0.2618 | How far the direction has to turn before they are laid anew. |

- While the leader walks, the places lie where the walk will end. While they are steered, the places lie around them. They do not turn when the leader turns on the spot.
- The members share the places so that they walk least. A formation does not know who carries a shield.
- Whoever has no place, or cannot stand there, follows where the leader has walked.
- On the deck of a [platform](thing-platforms.md) the places go along. Neither its departure nor its arrival lays them anew: while the leader stands, whoever was walking to a place on the deck keeps it, and the place of each other follower is where they stood as it left. If the leader walks on the deck, those who ride too get places there, and the others stay where they are. On a deck without ground all stay. If the platform is removed while the leader is on it, the places are laid anew, also at a stop.

## `ore:keep-place`

An order to go to the own place in the formation. `ai:keep-near` gives it, and it ends there. It follows the place when that is laid anew, waits while none is laid, such as right after a journey, and fails without a formation or a way. It also ends when its owner leads the group, when a platform parts its owner from the leader, and when one leaves with its owner, unless they are walking to a place on its deck.

| Field | Type | Default | Meaning |
|---|---|---|---|
| `speed` | metres per second | required | The speed. |
| `precedence` | whole number | 0 | As for [`ore:walk`](movement.md#orewalk). |

## `ai:faces-enemy`

A rule of a group with a formation. While the leader is on no walk, it turns the places towards the enemy, so that those with a `behind` below 0 stand in front of the leader. It fits into `group` of a [stance](stances.md):

```json
[{ "id": "shield_wall",
   "group": {
     "formation": { "rule": "ore:formation", "places": [{ "right": -1, "behind": -2 }, { "right": 1, "behind": -2 }, { "right": 0, "behind": 2 }] },
     "faces": { "rule": "ai:faces-enemy" } },
   "members": { "brain": { "rule": "ai:brain", "priority": 1, "choices": [
     { "choice": "ai:abilities", "within": 6 },
     { "choice": "ai:keep-near", "distance": 1, "speed": 5 }] } } }]
```

| Field | Type | Default | Meaning |
|---|---|---|---|
| `every` | seconds | 1 | How often the group looks where the enemy is. |

The enemy is the greatest threat to the leader, and of those who are nearly equal the nearer one, or else the nearest whom any member knows. So the leader needs an `ai:sight` or somebody who tells them.

- The group turns to another enemy only if their score, the one [without `prefers`](ai-choices.md#choices-against-enemies), is higher by 0.27. While nobody is a threat, they have to be nearer by at least 27 %.
- Without an enemy the places stay until the leader goes on.
- It moves only the places. Whoever has an attack above their `ai:keep-near` goes on with that.

## `ore:controlled`

Its owner fights for the side of whoever gave it, such as under mind control. It belongs into a [status](statuses.md) and has no fields. An example is [mind control](how-to-people.md#mind-control).

- The game has to ask for whose side somebody is, or they go on fighting their old enemies.
- They stay in their group and cannot lead it. The player cannot give them orders, unless the game allows it. Without a brain they stand still, so give them one in the same status.
- Orders that a player gave them end as it begins and as it ends, and with them what a brain has put between.
- A wind-up or a chase against somebody who is no right target any more ends at once, as it begins and as it ends.
- If the controller is controlled too, the side is that of whoever controls them. A control of oneself ends at once.
- Whom they have summoned does not change sides. A summoned creature who is controlled still ends with its caller.
- What they kill counts for the controller when experience is earned.
- [`groups:defeat`](#groupsdefeat) still counts them as up.
- It ends when the controller dies or leaves the world, and its status with it.

## `groups:defeat`

A rule of a group, which is defeated when none of its members can go on.

```json
[{ "id": "party", "isGroup": true,
   "rules": { "defeat": { "rule": "groups:defeat", "seconds": 3, "counts": "has_mark(person)" } } }]
```

| Field | Type | Default | Meaning |
|---|---|---|---|
| `seconds` | number | 0 | How long somebody still has to get up. It counts on while the group sleeps. |
| `isFinal` | flag | false | Whether the defeat comes though somebody gets up meanwhile. |
| `counts` | condition | everybody | Which members keep the group going, asked of the member without a role. |

- Who does not count, such as a mule, does not keep the group going alone. While it is up and somebody who counts is only down, nothing is lost yet.
- What comes after a defeat, such as a way back to a camp, is up to the game. Without that the group stays defeated.
- A group without anybody who counts is not defeated. A group whose last member leaves is removed, and so is not defeated.
- Every save keeps the defeat and the time that is left, also one at a waypoint.
