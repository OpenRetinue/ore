# The party

A group such as the party has a roster if its entity has the rule `roster:limits`. Then somebody can join it, leave it or wait in its reserve, by commands in talks, triggers and scenes.

## `roster:limits`

`entities/party.json`

```json
[
  {
    "id": "party",
    "isGroup": true,
    "rules": { "roster": { "rule": "roster:limits", "limit": "4 + owner.more_places", "stays": "owner.is_hero", "reserve": 8 } }
  }
]
```

`facts/party.json`

```json
[
  { "id": "more_places", "type": "number", "of": "actor" },
  { "id": "is_hero", "type": "flag", "of": "actor" }
]
```

This party has room for four, and for more as its fact `more_places` grows, which `set_group_fact` changes. The hero cannot leave.

| Field | Type | Default | Meaning |
|---|---|---|---|
| `limit` | formula | any number | How many members there can be, asked of the group as `owner` and rounded down. The down, the dead and those far away count. |
| `stays` | condition | nobody | Who cannot be dismissed, asked of the member as `owner`. |
| `reserve` | formula | any number | How many there can be in [the reserve](#the-reserve). With 0 there is none. |
| `restores` | flag | false | Whether everybody comes out of the reserve with full life and all other amounts as new. |

If the limit sinks, nobody has to go. The three formulas cannot use `free_places` or a function that begins with `can_`.

## Joining

`recruit {who} {into} {to}` takes somebody into the group of `into`, who is anybody in it. `to` is `party`, the default, or `reserve`.

- They leave the group that they were in, and get what the [stance](stances.md) of the new one gives.
- They no longer belong to their level or their [spawner](spawners.md). A nest counts them as gone, so it fills up again and can count as cleared.
- It happens at once, also in the middle of a talk or a fight.
- The down, the dead and those who are away cannot join.
- Whoever has no name of a level gets one, such as `wolf_1`. Content cannot write it, so only a role, such as the speaker of a talk, leads to them.
- Somebody who is about to leave is taken back, whatever the limit.
- The `rules` that a [level](levels.md#rules) lays over their entity are lost with a save at a waypoint, in the reserve, or when their region goes. What a companion has to keep belongs into the entity.

## Being a member

Members stay members wherever they are, also asleep in another region, and take one of the places. A dead member stays one while the body lies. After a save at a waypoint is loaded, all arrive together.

## Leaving

`dismiss {who} {to}`

| `to` | Where they go |
|---|---|
| `world` | Nowhere: they stay where they stand, also when the party comes back later. This is the default. |
| `reserve` | Into [the reserve](#the-reserve), with all that they hold. Refused if it is full. |
| `home` | At once to their place in their level, with all that they hold. They belong to the level again, so its `respawns` and `resetsOnLoad` count. Refused for whoever no level places, and for the down and the dead. |

- It waits while a talk, a scene or a stun holds them, and they are a member until then. The talk goes on at once. All is checked again when the time comes, and if it is refused then, they stay and only the log says why.
- Meanwhile another `dismiss` replaces the first, and `recruit` takes it back. A save at a waypoint forgets it, and a full save keeps it.
- The last member who is up cannot leave, nor can whoever `stays` names.
- The down and the dead can be left where they lie, and somebody far away where they are.
- An order that they have goes on. What the stance of the group gave them ends.

## The reserve

The reserve holds those who belong to the party and are not with it, such as in a camp. They are not in the world, and every save keeps them.

- **In:** `dismiss {who} reserve` for a member, and `recruit {who} {into} reserve` for anybody else. Both wait while something holds them.
- **Out:** `rejoin {who} {into}`. They appear beside `into` and need a free place in the group. If there is no room within 5 m, they stay in the reserve. The game can set another distance.
- Only `rejoin` and the functions below can name somebody in the reserve. For somebody whom no level places, such as `wolf_1`, the game has to do it.
- Time stands still for them: an effect goes on later with the time that it had left.
- Life and amounts stay as they were, unless the group `restores`. The down and the dead come back with full life in any case.
- Whom they have summoned goes if the ability says `user` in [`until`](abilities.md#leaves), and otherwise stays. A pet that is a member is dismissed on its own.
- No level places them while they are there. A fact with `resetsOnLoad` is reset in the reserve too.
- An item with a name comes back without it if something in the world has that name by then.
- Who fought them, and the threat that they were, is forgotten.
- The reserve ends with the group, once its last member is gone. Nobody in it can come back then.

## Asking before a command

A refused command ends the talk that gave it, so ask first in the talk or in the `when` of a [trigger](triggers.md). `who` and `into` are a role or a thing of a level.

| Function | Meaning |
|---|---|
| `in_party(who)` | They are in a group with a roster. |
| `in_reserve(who)` | They are in the reserve of a group. |
| `is_leaving(who)` | They go, or go into the reserve, as soon as nothing holds them. |
| `can_recruit(who, into)` | `recruit {who} {into}` would work. |
| `can_dismiss(who)` | `dismiss {who}` would work. |
| `can_go_home(who)` | `dismiss {who} home` would work. |
| `can_go_to_reserve(who, into)` | They could go into the reserve, as a member or not. |
| `can_rejoin(who, into)` | `rejoin {who} {into}` would work. |
| `free_places(who)` | How many more their group can have, and infinity without a `limit`. It has no answer without a roster. |

The game can refuse more, such as to leave in a fight. The functions with `can` include that. The kinds of refusal are in [refusals](refusals.md).

```yarn
title: Korva
---
listener: You look like you could use another pair of hands. #line:korva_hello
-> Come with us. <<if can_recruit("listener", "speaker")>> #line:korva_join #closed:party_full
    <<recruit listener speaker>>
-> Not now. #line:korva_not_now
===
```
