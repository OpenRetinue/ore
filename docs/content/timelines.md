# Timelines

A timeline says what happens at which second. It is a step of a [scene](scenes.md). Write timelines in the folder `timelines`, or in place in the scene.

`timelines/ambush.json`

```json
[
  { "id": "ambush", "seconds": 6, "entries": [
    { "effectTime": 3, "command": "walk", "who": "hero", "to": "gate" },
    { "time": 0, "look": "archer", "from": "gate" },
    { "effectTime": 4, "moment": "hit", "command": "use", "who": "archer", "ability": "shot", "target": "hero" },
    { "time": "hit - 1", "look": "hero", "from": "gate" },
    { "time": "hit + 0.1", "command": "animate", "who": "hero", "clip": "stagger", "seconds": 1.2 }
  ] }
]
```

`scenes/road.json`

```json
[
  { "id": "road", "roles": { "captain": {}, "bandit": {} }, "takesCamera": "captain",
    "steps": [
      { "timeline": "ambush", "cast": { "hero": "captain", "archer": "bandit" } },
      { "command": "talk", "speaker": "bandit", "listener": "captain", "text": "Demand" }
    ] }
]
```

The captain is at the gate after 3 seconds. The arrow of the bandit arrives at second 4, whatever the bow and the flight take, and the captain staggers. If the shot is moved to second 5, the camera and the stagger move with it.

## Fields

| Timeline | Type | Default | Meaning |
|---|---|---|---|
| `id` | id | required in a file | Its name. |
| `seconds` | number, above 0 | required | How long it lasts. What still goes on then is ended, and the next step of the scene begins. |
| `entries` | list of entries | required | What happens, in any order. |

| Step `timeline` | Type | Default | Meaning |
|---|---|---|---|
| `timeline` | id, or `seconds` and `entries` in place | required | What is played. |
| `cast` | table: name to role | each name stands for itself | Who plays whom: for a name in the timeline, a role of the scene or a thing of a level. Each has to be in the timeline. |

An entry is a [step](scenes.md#steps) with these:

| Entry | Type | Default | Meaning |
|---|---|---|---|
| `time` | seconds, or a formula of [moments](#moments) | required without `effectTime` | When it begins, from 0 and before `seconds`. |
| `effectTime` | the same | none | When it [counts](#when-an-entry-counts). |
| `moment` | name | none | A name for that second: `effectTime`, or `time` without it. |

- Seconds are counted from the beginning of the timeline, and rounded to a step of the world.
- `look`, `fade`, `light`, `lamp`, `audio`, `audioLevel`, `script`, `gaze` and `reachFor` need no `seconds` beside them in an entry, since nothing waits for it.
- `who` can be a [list](commands.md#several-who-get-an-order), so that several walk side by side. With `effectTime` all arrive at that second.
- An entry waits for no other. For several steps one after the other, write `steps` in it.
- A later entry that gives the same person another order takes the place of the earlier one, such as a second `walk`. If anything else gives them an order meanwhile, the log has a warning.
- A `put` ends a walk of the same person, such as at a cut to another place.
- What has to wait, such as a talk that the player clicks through, stands between two timelines.
- A failure in an entry is in the log with file and line, and stops no other entry, unless it has `ifFails` with `end`.
- After the load of a save at a waypoint it goes on at its second. An entry that was on begins anew, and a walk with `effectTime` still arrives in time.

## When an entry counts

| Entry | `effectTime` is when | What follows from it |
|---|---|---|
| `walk` | they arrive | How fast they go. It begins at `time`, or at 0, and has no `speed` or `seconds`. |
| `use` | the blow lands, or the shot arrives | When it begins. |
| `jump` | they land | When it begins, with its `windUpSeconds` before the takeoff. |
| `animate` | the clip is at its `hitAt` | When it begins. |
| `look` with `flight` | the camera is there | When it begins. |
| `bring` | the prop is there | When it begins. It needs `seconds`. |
| `fade`, `light`, `lamp`, `audio`, `audioLevel`, `script` | the picture, the lamp, the sound or the weight of the script is as it says | When it begins. |

Anything else counts as it begins and has only `time`. Only `walk` has both. A game can say of its own commands when they count, and that they walk.

- A shot is foreseen from where both stand and how the target walks then. If the target turns away after the wind-up has begun, it may miss.
- With `outcome` a scene [decides how the blow ends](staged-blows.md).
- Of several shots the first counts. A shot at `nearest`, one that circles or one with an `acceleration` counts as it leaves.
- `when` and `chance` are asked as the entry begins.
- Another order ends a blow that has not landed, also one in the same step. So let whoever strikes walk on a little later: `"hit + 0.2"`.

This is found at load:

- An entry that would begin before 0, or count after `seconds`.
- An ability whose wind-up is longer than the time until it counts, if the wind-up is a number.
- A walk or a jump of somebody whom another one still moves then. A walk without `effectTime` does not count here. The `seconds` and the wind-up of a jump count, if they are numbers. Its recovery does not.

This is in the log as it is played:

- An entry that counts late, with how late and what takes the time, such as another ability that comes before it.
- An ability whose target is out of reach.
- A walk that arrives late. Whoever was held up goes at most twice as fast as they began.

## Moments

A moment is a second of the plan. It is the same before and after it has come, and does not move if something comes late.

- `time` and `effectTime` read the moments of its own timeline: `"hit + 0.3"`, `"max(hit, shout) + 1"`. They read no facts.
- A step with `untilMoment` ends at a moment of its timeline: `{ "time": 0, "command": "walk", "who": "guard", "to": "left", "speed": 1, "untilMoment": "hit" }`.
- `moment(...)` in conditions is for the steps of a scene.

## Where somebody was

```json
{ "time": "hit + 2", "command": "walk", "who": "guard", "to": { "of": "hero", "when": "hit" }, "speed": 2 }
```

- `{ "of": "hero", "when": "hit" }` is where the hero was at that moment. Each place of a command, `look` and `from` of the [camera](camera-shots.md#places-that-are-found-once), and `at` of a [`gaze`](scene-bodies.md#who-looks-at-whom), a [`reachFor`](scene-bodies.md#a-hand-that-stays-on-something), a [`lamp`](lamps.md) or an [`audio`](sounds.md), and the `places` of a [`script`](scene-bodies.md#a-script-of-the-game), can be one.
- It is only for a timeline, in an entry that begins at that moment or later. If the hero was not there then, the entry fails.

## A timeline in another

```json
{ "id": "parade", "seconds": 5, "entries": [
  { "time": 0, "timeline": "salute", "cast": { "guard": "first_guard" }, "moment": "first" },
  { "time": "first + 0.4", "timeline": "salute", "cast": { "guard": "second_guard" }, "moment": "second" },
  { "time": "second.hand_up", "command": "play_sound", "sound": "drum" }
] }
```

- The outer one reads the moments of the inner one behind its `moment`, or behind its id if it is there once: `salute.hand_up`. The inner one cannot read those of the outer one.
- The `cast` of the inner one names those of the outer one.
- No timeline is within itself. A name has at most three parts, so one reads two timelines deep.

## After a skip

Whoever a timeline moves stands where the last `walk`, `jump`, `put` or movement of the game's own for them in the scene leads, or within 3 metres of it if that place is taken. What [`afterwards`](scenes.md#fields) says comes after that.

- Those who are moved together keep their places to each other.
- A movement in `if`, `first` or `repeat`, or with `when`, `chance` or `untilMoment`, does not count.
- Whoever was let go, is away or has died stays where they are.
- Blows that were still to come are not struck.
- `knock_down` is no movement of these. `put` whoever fell where they should be, in `afterwards`.
