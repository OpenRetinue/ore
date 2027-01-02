# Triggers

A trigger does something in a level without an order: when this happens, and if that holds, do these. Write triggers in the folder `triggers`.

```json
[
  { "id": "ambush", "on": [{ "inside": ["plate", "far_plate"], "who": "party" }, { "signal": "lever" }],
    "when": "ready", "times": 1, "delay": 1,
    "sets": [{ "fact": "coins", "add": 1 }],
    "do": [{ "command": "start_by", "thing": "hole", "by": "activator" }] }
]
```

One second after somebody of the party stands in one of the plates and the lever has been used, it starts the spawner `hole`. It does so once, and only if the fact `ready` is set.

## Fields

| Trigger | Type | Default | Meaning |
|---|---|---|---|
| `id` | id | required | Its name, also as a signal for other triggers. No thing of a level has it. |
| `on` | list of causes, up to 32 | none | What has to happen or be so. All of them are needed, in any order. |
| `when` | condition | none | What has to hold besides. Without `on`, the trigger fires when it begins to hold. |
| `times` | whole number, above 0 | no limit | How often it fires. |
| `delay` | seconds, above 0 | none | The time from firing to acting. |
| `cooldown` | seconds, above 0 | none | The time after firing in which it cannot fire again. Not shorter than `delay`. |
| `repeats` | boolean | false | Whether it fires again after each `cooldown` while everything goes on to hold. Only with `cooldown`. |
| `startsOff` | boolean | false | Whether it waits for the command `turn_on`. |
| `resetsOnLoad` | boolean | false | Whether the load of a save at a waypoint makes it new. See [below](#a-trigger-that-comes-again-after-a-load). |
| `sets` | list of [changes of facts](facts.md#a-change-of-a-fact) | none | What it changes first. |
| `do` | list of [actions](commands.md) | none | What it does then, in this order. |

A trigger needs `on` or `when`, and `sets` or `do`.

## Causes

A cause has exactly one of these members. `inside` and `empty` take one id or a list and hold for a time. The others happen, and count until the trigger fires.

| Cause | Of | When | Activator |
|---|---|---|---|
| `inside` | volumes | Somebody is inside one of them. | Who is inside, unless somebody makes another cause happen |
| `empty` | volumes | Nobody is inside any of them, and at least one is there and on. | Nobody |
| `entered` | volume | Somebody enters it. | Who entered |
| `left` | volume | Somebody walks out of it or is moved out. For other reasons, see [below](#who-comes-goes-and-is-there-already). | Who left |
| `foundInside` | volume | Somebody is inside already when the trigger begins or is turned on. It happens for each of them. | Who is inside |
| `died` | thing | It dies. | Who killed it |
| `harmed` | thing | It loses life by a blow or other harm, also when it dies of that. Not by `kill` or a change of its full life. | Who did it |
| `struck` | thing | A blow hits it, also if it takes no life. Not other harm, such as that of a fire. | Who struck |
| `signal` | thing or trigger | The thing is used or gives a [signal](commands.md#a-signal-that-waits), or the trigger has fired. | Who gave it, or that of the other trigger |
| `refused` | thing | Somebody comes to use it and cannot, such as since it is locked. | Who tried |
| `spawned` | [spawner](spawners.md) | It creates somebody. Not for its own who [come back](spawners.md#how-it-runs). | Who was created |
| `spawnedDied` | spawner | One of its own dies, also while the spawner is stopped, away or dead. Not if they are removed alive, or once the spawner is removed. | Who killed them |
| `cleared` | spawner | None of its own is left and no more will come. With `respawnsAfter`, each time. | Nobody |
| `talkEnded` | thing | A [talk](talks.md) that they began or listened to is over. See [below](#the-end-of-a-talk). | The other one |
| `taken` | item | Somebody takes it from the ground. See [below](#an-item-that-is-taken). | Who took it |
| `hour` | number, from 0 to below 24 | It is this hour of a day, or time has passed beyond it at once. Only in a game with a [clock](clock.md#the-cause-hour). | Nobody |

Add `who` to `inside`, `empty`, `entered`, `left` or `foundInside` to count only people of one kind, such as `"who": "party"`. The game names the kinds.

`died`, `harmed` and `struck` need something with life, so a volume needs a [life of its own](entity-bodies.md#a-volume-with-life).

## Names that it can read

- Facts of the world, and those of the activator: `ready`, `activator.mood`, `activator.strength`, `activator.life_share`. A fact of somebody always needs the role before it.
- `activator.has_mark(mark)`, `activator.wears(item)` and `activator.holds(item)`.
- `has_played(scene)`, `alive_from(spawner)`, `made_by(spawner)`, `is_open(thing)`, `goes_to(thing, position)`, `distance(one, other)`, `quest_active(quest)`, `quest_done(quest)` and `quest_failed(quest)`, see [formulas](formulas.md#functions). A condition with `distance` does not hold while one of the two is not there.
- What needs a source and a target cannot be read: `bearing`, `behind`, `height` and `distance` without brackets.
- With `talkEnded` there are the roles `speaker` and `listener` too.
- If nobody can set the trigger off, since it has no `on` or only `empty`, `cleared` and `hour`, there is no `activator`.
- If nobody has made the last cause happen, such as an `hour`, the `activator` is somebody `inside`, or else whoever made another cause happen since it last fired.

To act only when a door begins to open, use its `signal` with `"when": "goes_to(north_gate, open)"`.

## Commands

| Command | Meaning |
|---|---|
| `turn_on trigger` | Turns it on. It looks at once whether everything holds. |
| `turn_off trigger` | Turns it off. It forgets what has happened. What has fired is still done, and `times` counts on. |
| `signal thing by` | Gives a signal of the thing, with `by` as the activator. With `whenAwake` it [waits](commands.md#a-signal-that-waits) until the thing is awake. |

## How it fires

- Something that happens counts only if the trigger is on, is not cooling down, and `when` holds at that moment. `when` is asked again as it fires.
- A change of a fact, a quest or the [part of the day](clock.md#names) is noticed at once, and any other change in `when` within half a second.
- `delay` and `cooldown` both count from the firing. With a `delay`, it does not fire again before it has acted. Without one it can fire again while it acts, if what it does fulfils it once more, and `times` or a `delay` prevents that.
- Its own signal comes after its last action.
- Without `repeats`, it fires again only after something in it has stopped to hold or has happened again.
- Each action sees what the one before has changed. If one is refused, the rest goes on. One that needs an activator who is not there is left out.
- It does not wait for its actions: `walk` starts and the next action follows. For a sequence, play a [scene](scenes.md).
- If several triggers wait for the same thing, each reads its `when` before any of them acts. Then they act in the order of their ids, and whatever one sets off comes before the next. So a `turn_off` by the first comes too late for the second this time.
- One blow gives `struck`, `harmed` and `died` together, in this order.
- Two triggers that fire each other need a `delay` in one of them, or the engine stops them.
- Whoever is in a volume as the world begins is inside and has not entered. Whoever is in one that is made or turned on later enters it.
- An aura takes in nobody who sleeps. They enter it when they wake.
- Whoever leaves on a journey has left the volume. It is not `empty` while they are on the way to a place inside it.
- A volume that is off is neither `inside` nor `empty`.
- A room stays as it was while nobody is near. People who sleep there are still inside, and it does not become empty because it is away. What a trigger remembers stays too. While all that it waits for is away, it does nothing.
- A room that a spawner fills is `empty` until the first one comes. Use `cleared` for it. It is not `empty` while its spawner still has some of its own to bring back.

## Who comes, goes and is there already

These three triggers keep the fact `sheltered` of everybody true while they are in the hut, also of those who are there from the start:

```json
[
  { "id": "hut_found", "on": [{ "foundInside": "hut" }], "sets": [{ "fact": "activator.sheltered", "to": true }] },
  { "id": "hut_entered", "on": [{ "entered": "hut" }], "sets": [{ "fact": "activator.sheltered", "to": true }] },
  { "id": "hut_left", "on": [{ "left": "hut", "reasons": ["outside", "turnedOff"] }], "sets": [{ "fact": "activator.sheltered", "to": false }] }
]
```

`reasons` says which ways out count for `left`, one or a list:

| Reason | Meaning |
|---|---|
| `outside` | They walked out or were put elsewhere, or the volume moved or has another shape. The only one without `reasons`. |
| `died` | They died inside. |
| `notCounted` | The volume does not count them any more for another reason. |
| `away` | They left the world for a while, such as on a journey, or the volume fell asleep around them. |
| `turnedOff` | The volume was turned off. |
| `removed` | The volume was removed. |

- Whoever is removed themselves is told of by no `left`. The volume can become `empty` by it, as by any other reason.
- `foundInside` counts those who sleep there too. It looks once, so whoever is in a volume that is made or turned on after that has `entered` it.
- `foundInside` happens again after each `turn_on` of a trigger that was off, and after the load of a save at a waypoint, where the world begins anew. After the load of a full save it does not.
- If several are found or leave at once, the trigger fires for each. They are taken one after another, so whatever it does for the first, such as to turn itself off or to change a fact in its `when`, counts for the next. With a `delay`, a `cooldown` or `times`, some of them are left out.

## The end of a talk

- A talk that is broken off counts too. Let the talk set a fact if you need to know how far it went. One that ends before its first line does not count.
- Only the speaker and the listener count, not others who take part.
- A talk in a scene counts as well, and the trigger acts while the scene goes on.
- A `when` that reads the speaker or the listener does not hold before a talk has ended, so other causes count only after that.
- The talk of a scene that is skipped counts too.

## An item that is taken

- It counts also when the item goes into a bag or [becomes an amount](item-use.md#items-that-become-an-amount). From one pack to another or out of a chest does not count.
- An item that is laid down and taken again counts again. Use `"times": 1` to act once.
- If only some of a pile are taken, that counts, and the rest counts again.
- What somebody has as a save is loaded does not count.

## A trigger that comes again after a load

With `resetsOnLoad`, the load of a save at a waypoint makes the trigger forget how often it has fired, what has happened, and whether it is on. One that waited for its `delay` does not act. A full save keeps all of it.

- The facts that it has set stay, unless they have [`resetsOnLoad`](facts.md#a-fact-that-is-new-after-a-load) too. One with `add` is added to again.
- The dead of the level stay dead. If the `inAll` of a spawner is used up, the trigger starts it and nobody comes.
- A spawner goes on where it was, so an ambush that comes again whole needs `resetsOnLoad` on the trigger and on its [spawner](levels.md#a-thing-that-is-new-after-a-load). One that stays won has it on neither.
- A scene that it has begun [goes on](scene-runs.md#after-a-load) beside it, unless the scene has `"afterLoad": "ends"`. Then the trigger plays it again when it fires. Do not give that to a scene whose trigger waits for something that never comes again, such as a death, or the scene is lost.
- If a scene with `"afterLoad": "ends"` sets a fact at its beginning that keeps the trigger from firing again, give that fact `resetsOnLoad` too, or the rest of the scene is lost.
- With `startsOff` it is off again, so the trigger that turns it on needs `resetsOnLoad` too.
- If everything holds as the world begins, it fires at once.
