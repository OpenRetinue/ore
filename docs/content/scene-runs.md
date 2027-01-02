# How a scene starts, goes and ends

The course of a [scene](scenes.md), from the command `play` to what is true afterwards.

## How a scene starts

- `play scene` starts it. The `activator` is whoever set off the trigger or speaks in the talk, unless you name one: `"activator": "captain"`. `stop_scene scene` stops it, with `activator` only that of one.
- Everybody with a role that is held has to be there, up, and free of other scenes and of what the game says, such as a talk. A higher `priority` takes them from another scene. A scene begins without an optional role that nobody can fill.
- A role with `"held": false` does not have to be free, nor even be there yet if a `hold` names it later.
- For whoever is held, what others had ordered them ends, and so does an ability that they wind up.
- A scene with actors or an empty stage gets ready first: the ground of the actors and of `at` is loaded and the actors are made, unseen. This takes some steps, or as long as the region needs to load. It gives up after `waits`, or 10 seconds without it, and leaves nothing behind.
- It is refused at once with `scenes:stage-apart` if an actor or `at` lies in a region that is [apart](pieces.md#regions-over-each-other) from that of the party.
- It is refused with `scenes:on_already`, `scenes:has_happened` (after `times`) or `scenes:no-activator` (it needs one and nobody set it off, whatever `waits` says).

### Once for each activator

With `"perActivator": true` each activator has a run of their own, such as each creature of a nest that leaps to its spot. Give it `waits` if a role is a fixed person, since one scene at a time holds them. All runs count for `times`, also those that are on. Runs without an activator count as those of one. For a scene that a death sets off, leave `activator` out of the `roles`, since the dead cannot fill one. With the cause `died` of a trigger the activator is the killer, so of two that one hand kills at once only the first gets a run.

### An optional role that nobody fills

- Every step for them is left out if they are dead, gone for good or not free, or if nobody is meant, such as no activator.
- If they are [far away](commands.md#a-thing-that-is-far-away), only orders are left out: a command in which somebody takes an order, such as `walk`, also if they are only its goal, any other command that takes time, and `attach` with `untilMoment`. Any other command, `attach` or `sets` reaches them as by their name: `show gatekeeper` works from another region, and the gatekeeper is seen when the party comes.
- What is refused for them then is left out without a warning, and `ifFails` and `retryAfter` do nothing.
- The same holds for whoever goes away during the scene, and for whoever comes back or gets free before its end, since they take no part in it. It holds in `afterwards` for whoever is still away.
- What the scene attached to them or hid of them ends with the scene, as for everybody.
- Somebody with a role that the game names is reached only while they are in the world, asleep. The id of a thing always works.

## How a scene goes and ends

- It ends `finished`, `skipped` or `brokenOff`. It is broken off if somebody who is needed dies or goes away (not who only has the camera), by `ifFails` with `end`, or by `stop_scene`.
- Whoever was let go with `release`, or taken out with `remove`, is not needed any more. `release` the role of `takesControl` before you `remove` them.
- At the end everybody is free, what was attached ends, and whoever was hidden is shown. Then comes `afterwards`, without `controlled` and without moments. An order to somebody who is away is left out. A scene that never got its people does none of it, unless it was skipped while it waited. A `hide` in `afterwards` stays.
- After a skip, whoever a [timeline](timelines.md#after-a-skip) moves is put where it leads, before `afterwards`.
- The game can let the player fast-forward a scene. Every step is done then, and `skippable` does not matter.
- A scene needs its people near: if their region falls asleep, it is broken off and does not begin again, unless it [waits for them](#a-scene-that-waits-for-its-people). It goes on without those who are optional or were let go. A scene that sends the party away lets those who stay behind go first.
- A save at a waypoint is refused while a scene holds somebody of the party, has their camera, or needs as its `activator` one of them without a name of a level, and while somebody of the party is away for an empty stage. Any other scene [goes on after the load](#after-a-load), unless its `afterLoad` says otherwise, but one whose needed `activator` has no such name is lost. It waits until its people are there. The log warns if nobody has the name of one of them, and after 60 s in which none of them was away or in a place that is not loaded. In a full save it goes on, but if its steps or roles have changed since, it is broken off.
- `has_played(scene)` holds once it has ended.

## A scene that waits for its people

With `"whileAway": "waits"` a scene is put aside when somebody it needs goes away, such as when their region falls asleep or is unloaded. It goes on where it was once all of them are back and free. Use it for guards on their round or somebody at work, whose scene is played once.

```json
{ "id": "round", "whileAway": "waits", "roles": { "guard": {} }, "steps": [
  { "repeat": [{ "command": "walk", "who": "guard", "to": "gate" }, { "wait": 5 }, { "command": "walk", "who": "guard", "to": "well" }, { "wait": 5 }] }] }
```

- The steps that were on begin anew, as [after a load](#after-a-load).
- Meanwhile nobody is held, and what the scene attached or hid is as without it. All of this comes back as it goes on.
- Whoever the scene held and was made anew is put where they stood. Somebody made anew whom it had let go stands where the level has them, and everybody else stays where they are.
- While it waits it is on: `play` is refused, and `stop_scene` breaks it off. Signals that come meanwhile do not count.
- It is broken off if somebody it needs dies or is gone for good, with its `afterwards`.
- It waits for somebody who was let go only when a step holds them, attaches something to them, names them in a command, or reads or sets a fact of theirs. A step whose `when` does not hold waits for nobody.
- An `if`, `while` or `until` does not wait for whoever it asks about.
- It goes on without an optional person who goes away alone. If it waits for others, they take part again, and it waits up to 10 s longer for them.
- A save keeps it with its place. At a waypoint its `afterLoad` counts as for every scene that is on.
- It cannot have `takesControl`, `takesCamera`, `emptyStage` or an actor with `at`, and somebody in it is not optional.

## After a load

A scene that was on in a save at a waypoint goes on where it was, unless it has [`afterLoad`](#a-scene-that-does-not-go-on). Only the steps that were on begin anew, with their whole time, such as a `wait` or a walk. A timeline goes on at its second.

- Whoever the scene held stands where they stood, if there is room, and its actors are made there. Everybody else is where the level has them.
- What was attached, hidden or shown is so again, except what had ended before the save. Whoever was let go is free, and nobody waits for whoever was removed.
- A `use` whose ability is past its wind-up counts as done. Blows and shots still to come are left out.
- A prop or a shot of a `use` in flight does not hit any more.
- A talk begins anew, so what it gives and the facts that it sets come again. So does a command of the game that the scene waits for.
- `afterwards` comes at the end as usual.
- A scene begins from its first step if its steps, roles, signals or moments are others than in the save. Other numbers in a step, such as its seconds, do not matter.
- It waits also for optional people who had a part, but only 10 s once somebody is there whom it held. Whoever had a role that the game names keeps it if they have a name.
- While it waits for its people it is on: `play` is refused, and `stop_scene` breaks it off.
- If somebody who is needed is dead or gone for good, the scene is dropped, without `afterwards`. The log says so.

### A scene that does not go on

`afterLoad` says what becomes of the scene instead. Everybody is where the level has them then.

- With `beginsAgain` it begins from its first step. Use it for a fight that is written as a scene, whose facts have `resetsOnLoad` too.
- With `ends` it is not on, and begins only when something plays it again. What it had attached, hidden or held is free, and its `afterwards` does not come. Use it for an ambush whose trigger has [`resetsOnLoad`](triggers.md#a-trigger-that-comes-again-after-a-load) and can fire again, such as one with `inside`.

How often the scene has happened stays, unlike for a trigger. One that `ends` has left out of the save has not happened. A scene that another one has played follows its own `afterLoad`.
