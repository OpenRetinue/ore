# Levels

A level is the set of things that stand in the world from the start: gates, levers, chests, spawners, trigger volumes, people. Write each of them as a record in the folder `levels`.

```json
[
  { "id": "north_gate", "what": "gate", "at": [0, 0, 12], "facing": 1.5708,
    "rules": { "mechanism": { "startsAt": "open" } } },
  { "id": "plate", "at": [5, 0, 0],
    "volume": { "shape": { "kind": "box", "size": [2, 2, 2], "facing": 0 }, "offset": [0, 1, 0], "onGround": true } }
]
```

This places a gate made from the entity `gate` that starts open, and a place that notices who stands in it.

The file or the first folder names the level: `levels/castle.json` and all files in `levels/castle/` are the level `castle`. A level belongs to the region with the same name, see [pieces](pieces.md).

## Fields

| Thing | Type | Default | Meaning |
|---|---|---|---|
| `id` | id | required | Its name in commands, conditions, triggers and spawners. No other thing of any level, no role and no trigger has it. |
| `at` | `[x, y, z]` | required | Where it stands or lies, in metres, at most 8192 from the origin on each axis. Y is up. |
| `what` | entity id | none | What it is made from. Exactly one of `what` and `volume`. |
| `volume` | object | none | A place that is made from no entity, with the fields of the [volume of an entity](entity-bodies.md#volume). |
| `facing` | number | 0 | Where it faces, in radians. 0 is +Z, and 1.5708 is +X. |
| `amount` | whole number | 1 | Only for an item: how many lie there as one [pile](items.md#piles), at most its `stack`. |
| `rules` | object | none | Changes to the rules of `what`, or all rules of a `volume`. See [below](#rules). |
| `piece` | piece id | the piece that holds `at` | The piece that it belongs to. See [below](#piece). |
| `respawns` | boolean, or `{ "chance": 0.2 }` | false | Whether it is made again after it has died, was used up or was removed, once somebody comes near after nobody was. With a `chance`, above 0 and at most 1, this is drawn once each time that it is gone. If it is not drawn, it is gone for good. |
| `resetsOnLoad` | boolean | false | Whether the load of a save at a waypoint makes it new. Not for an item. See [below](#a-thing-that-is-new-after-a-load). |

- The middle of a volume is `at` plus `offset`, turned by `facing`. A box on the ground needs half of its height in `offset`.
- For a box, the `facing` of its shape is added to that of the thing.
- If somebody takes some of an `amount`, the rest lies there later.
- With `inherits`, the `rules` written in the parent stay, also if the child names another `what`.
- With `"onGround": true` whoever [hovers](movement.md#orehover) is not inside a volume, such as for spikes.

## Rules

The keys of `rules` are names of your choice, and the values are rules. Most of them are in [things](things.md), [platforms](thing-platforms.md), [spawners](spawners.md) and [arrivals](arrivals.md).

- With `what`, they are laid over the rules of the entity: a key that it has is changed member by member, `null` removes a rule or a member, and a list replaces the list. A new key needs `rule`.
- With `volume`, they are all the rules that it has.
- They are given in the order in which the keys stand. One that is changed keeps its turn.
- Somebody who can join the party loses the rules given here when they [join](party.md#joining). Give them only what belongs to their place here, such as a home or a guard, and write their talk in their entity.

## Piece

Name the `piece` of a thing where floors overlap. Without it, the thing is in the piece whose box holds `at`, and a thing in no piece is never made in a game with regions. The piece has to be one of the region of the level, and `at` has to lie within its sides. Its height is not asked if you name it. If several pieces hold `at`, one of the region with the name of the level comes first.

## What a game does with a level

In a game with regions, things are made when somebody of the party comes near. When all are gone they fall asleep, unless they fight somebody who is awake. After a time they are removed, to be made again later.

- **As it was left:** the position of a door or lever, whether a volume is off, what a chest or a person holds, states and rules that last, and the life of what has no body, such as a damaged door.
- **The living** come back with full life, at their place in the level.
- **The dead** lie where they died with what they hold, and what is broken stays broken. Once the body has been removed, they are gone for good, unless the thing `respawns`.
- **An item** that somebody took is gone from its place. If it is laid down, it lies there. A pile that has joined another is gone, unless it `respawns`, and what is laid down of the joined pile has no name.
- **Used up or removed** is gone for good, unless it `respawns`.
- **What no level places** is kept only if it has a name. It stays where it was, with what it holds, and the time that has passed counts for its states. The living come back with full life. Whoever a spawner made goes back to it, and what an ability made is gone.
- **Whoever joins the party** by [`recruit`](party.md#joining) belongs to no level any more. If they are left behind, they stay there, whatever `respawns` and `resetsOnLoad` say.
- **A spawner** is never removed, see [how it runs](spawners.md#how-it-runs).
- A volume is made after all that the level places in it, and is there only together with them. It is awake at once if somebody is near, while the others wake a few at a time, so a trigger can go off before they are awake.
- A rule on a volume hears of whoever came in while it slept as soon as it wakes.

Commands and conditions such as `move north_gate open` and `is_open(north_gate)` work also [while a thing is away](commands.md#a-thing-that-is-far-away).

## A thing that is new after a load

With `resetsOnLoad`, the load of a save at a waypoint makes a thing as the level has it: closed, whole, alive, and with all that it holds at first. A full save keeps it as it is.

- `respawns` works within one game, when somebody comes back. `resetsOnLoad` works only with a load, and leaving the region and coming back changes nothing. A thing can have both.
- What it has done stays: facts, other things that it moved, and items taken from it. A chest with it can be emptied again after each load.
- What a player has put into it is gone, and is not back where it came from either. A chest in which players keep things does not have it.
- A spawner begins as if never started, and those that it had made are gone. Whoever of them has joined the party stays.
- A trap that goes off by a trigger needs `resetsOnLoad` on the [trigger](triggers.md#a-trigger-that-comes-again-after-a-load) too.
