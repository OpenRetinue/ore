# Who takes part in a scene, and where

A [scene](scenes.md) can make its own actors, clear its stage and be played at another place.

## Actors of a scene

```json
{ "id": "ambush", "takesCamera": "activator", "emptyStage": { "at": [40, 0, 0], "within": 30 },
  "roles": {
    "activator": {},
    "captain": { "what": "captain", "at": [40, 0, 0], "facing": 1.5708 },
    "raider": { "what": "raider", "at": [46, 0, 2] }
  },
  "steps": [
    { "command": "walk", "who": ["captain", "raider"], "to": [43, 0, 0], "speed": 2 },
    { "command": "talk", "speaker": "captain", "listener": "raider", "text": "Halt" }
  ] }
```

A role with `what` is played by an actor whom the scene makes, wherever the party is. Their ground is loaded and stays awake for them.

- The role is the name of the actor, for all that takes the id of a thing: steps, `cast`, shots, conditions and `distance`. It cannot be the id of a thing of a level, nor `activator`, and an entity for an item cannot play one. One without a body is a [prop](props.md), which others hold or throw.
- However the scene ends, the actors are gone before `afterwards`, with their bodies, what they hold or lay down, and what they have summoned, shot or left. What somebody else has taken from them stays, and so does what they did to others and to facts.
- They are [there for the moment only](entities.md#entitiestransient): in no save at a waypoint, worth no experience, and they drop nothing. [Triggers](triggers.md) and quests hear of their death as of any other.
- An actor made from the entity of a hero or a companion is not that person: they are in no party or other group, take no orders of the player and have no camera. To use the real one, write the role without `what`.
- Such a scene has no `perActivator`. While another scene has an actor of the same name, it is refused with `scenes:busy`, or waits as `waits` says.

## An empty stage

| `emptyStage` | Type | Default | Meaning |
|---|---|---|---|
| `at`, `within` | point, metres | everywhere | Only who is within so many metres of the point is away. Both or neither. |
| `things` | boolean | false | Items on the ground, volumes such as doors and traps, and bodies that [block](things.md#thingsblocks) the way are away too. Platforms stay. |

`"emptyStage": {}` clears the whole world. Whoever is away is not seen, hit or in the way, does nothing, and comes back to the same place with the same life, statuses and enemies.

- Those stay whom a step names, the actors with what they make, and everybody whom another scene holds with the same or a higher `priority`. The role of `takesCamera` or `takesControl` alone keeps nobody on the stage, so the party is away too, if it is within `within`. A pet leaves unless a step names it.
- Whoever turns up during the scene is sent away as well, such as somebody who wakes or is spawned.
- All leave in the step in which the scene begins, so with a cut nobody is seen to vanish. Of more than 100 the farthest from the party leave some steps before. Begin such a scene [on black](lights.md), which hides them.
- At the end the party, everybody with a role, all whom `afterwards` names, those with a role in a scene that it plays, and the 8 nearest of the others are back before `afterwards`. The rest follow in the next steps, 8 in each, the nearest first. End on black if a large crowd stands in view.
- Give `waits` to a scene that a trigger or a quest plays at that moment with somebody of a large crowd, or it is refused if they are not back yet.
- If another scene with an empty stage is on by then, whoever that one does without stays away until it ends. Only the people whom `afterwards` itself names are back for a step, so that it reaches them.
- If the party travels meanwhile, those of it who are away come along.
- Shots in flight and what abilities have still to do wait too and go on afterwards. Statuses stand still. Cooldowns, spawners and moving things go on by the time of the world.
- Orders, wind-ups and talks of those who leave end, and minds decide anew when they are back. Pets and mind control stay.
- Whoever stays and stands in a volume that is away has left it, and enters it again at the end.

## A scene that is played elsewhere

```json
{ "id": "duel", "origin": { "at": [40, 0, 0], "facing": 1.5708 },
  "roles": {
    "captain": { "what": "captain", "at": [40, 0, 0], "facing": 1.5708 },
    "raider": { "what": "raider", "at": [46, 0, 2] }
  },
  "steps": [{ "command": "walk", "who": "raider", "to": [42, 0, 0], "speed": 2 }] }
```

| `origin` | Type | Default | Meaning |
|---|---|---|---|
| `at` | point | `[0, 0, 0]` | A point of the scene where it was written. |
| `facing` | radians | 0 | Which way it looks from there. 0 is along Z, 1.5708 along X. |

`play` takes an `origin` and moves and turns the scene so that its own comes to lie there:

| Command | Where it is played |
|---|---|
| `{ "command": "play", "scene": "duel" }` | Where it was written. |
| `{ "command": "play", "scene": "duel", "origin": "altar" }` | At the altar, turned as the altar faces. |
| `{ "command": "play", "scene": "duel", "origin": [10, 0, 5], "facing": 3.1416 }` | At the point, turned that way. Without `facing` it keeps its own. |

- Use an origin for a scene that is played in several places or at whoever sets it off, and not for one that belongs to its place, such as at a gate or a table of the level.
- People take the ground up to 1 metre above or below their point, while cameras, props and points in the air keep their height above the origin.
- All points and facings in the scene and its timelines are moved, also `afterwards`, [named shots](camera-shots.md) and the [`from` of a sun](lights.md). Names, metres from somebody, places before or between people, and points in the fields of a rule that `attach` gives are as they are without it.
- The place is found once, when the scene is asked for, and is kept in a save.
- A talk or another scene that it starts is not moved along. For a scene, write `"origin": [44, 0, 0]` in its `play`: the point and the facing are counted as all in the scene that gives it.
- It is refused with `scenes:no-ground` if somebody cannot stand where they begin or where a step takes them, and a scene with actors or an empty stage gives up for that reason once their ground is loaded. Points whose ground is not loaded are not looked at, nor whether a way leads there.
