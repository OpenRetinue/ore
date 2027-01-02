# Scenes

A scene is something that people of a level act out: who takes part, what they do, and what is true afterwards. Write scenes in the folder `scenes`, and start one with the command `play` from a [trigger](triggers.md), a [talk](talks.md) or a [quest](quests.md).

```json
[
  { "id": "gate", "roles": { "captain": {}, "guard": { "optional": true }, "activator": {} },
    "takesControl": "activator", "waits": 5, "times": 1,
    "steps": [
      { "all": [
        { "command": "walk", "who": "captain", "to": "left", "speed": 2 },
        { "command": "walk", "who": "guard", "to": "right", "speed": 2 }
      ] },
      { "command": "talk", "speaker": "captain", "listener": "activator", "text": "Speech" },
      { "command": "move", "thing": "north_gate", "position": "open" }
    ],
    "afterwards": [{ "command": "put", "who": "captain", "at": "left", "after": "skipped" }] }
]
```

The captain and the guard walk to their places together, the captain talks to whoever set the scene off, and the gate opens. If the player skips it, the captain is put in place.

More about scenes:

- [How a scene starts, goes and ends](scene-runs.md)
- [Who takes part in a scene, and where](scene-actors.md)
- [Gaze, hands and scripts in a scene](scene-bodies.md)

## Fields

| Scene | Type | Default | Meaning |
|---|---|---|---|
| `id` | id | required | Its name. |
| `origin` | table | none | From where its places are counted, so that it can be [played elsewhere](scene-actors.md#a-scene-that-is-played-elsewhere). |
| `roles` | table of roles | none | Who takes part, at most 128. The key is `activator`, a role that the game names, or the id of a thing of a level. |
| `takesControl` | role | none | The whole group of this role takes no orders of the player, also whoever joins it or gets up later. The role is not optional. |
| `takesCamera` | role | none | The group of this role sees what [`look`](camera-shots.md), [`fade` and `light`](lights.md) show. The role is not optional. |
| `cameraReturns` | [flight](camera-shots.md#fields) | a cut | How the view goes back at the end. Only with `takesCamera`. |
| `priority` | whole number | 0 | Which scene gets a person or a camera that two want. With the same, the one that has them. A scene that loses only its camera goes on unseen. |
| `waits` | seconds, above 0 | none | For how long it tries if somebody is not free. Without it, it is refused at once. |
| `times` | whole number, above 0 | no limit | How often it can happen. |
| `perActivator` | boolean | false | Whether it can be on once for each activator. See [once for each activator](scene-runs.md#once-for-each-activator). |
| `emptyStage` | table | none | Everybody without a part is away while the scene is on. See [an empty stage](scene-actors.md#an-empty-stage). |
| `skippable` | boolean | true while it has control, or with `emptyStage` | Whether the player can skip it. |
| `countsIfBrokenOff` | boolean | true | Whether it has happened if it was broken off. |
| `afterLoad` | `goesOn`, `beginsAgain` or `ends` | `goesOn` | What becomes of it [after the load](scene-runs.md#after-a-load) of a save at a waypoint in which it was on. |
| `whileAway` | `breaksOff` or `waits` | `breaksOff` | What becomes of it when somebody it needs [goes away](scene-runs.md#a-scene-that-waits-for-its-people). |
| `steps` | list of steps | required | What happens, one after the other. |
| `afterwards` | list of [actions](commands.md) | none | What is done at the end, however it ends. |

| Role | Type | Default | Meaning |
|---|---|---|---|
| `optional` | boolean | false | Whether the scene does without them, also if they are lost later. See [an optional role that nobody fills](scene-runs.md#an-optional-role-that-nobody-fills). |
| `held` | boolean | true | Whether they do only what the scene says. |
| `what` | id of an [entity](entities.md) | none | Makes somebody for this role, who is gone when the scene is over. See [actors of a scene](scene-actors.md#actors-of-a-scene). |
| `at` | point | required with `what`, but for a prop | Where they stand at the beginning. |
| `facing` | radians | 0 | How they face there, as for a [thing of a level](levels.md#fields). |
| `on` | [place on a body](props.md#places-on-a-body) | none | Only for a prop: on whom it is at the beginning. |
| `standsFor`, `of` | name of a slot, and a role | none | Makes a prop in place of `what`, which stands for [what somebody wears](props.md#a-weapon-that-somebody-wears). |

An action in `afterwards` can have `after`: `finished`, `skipped`, `brokenOff` or a list of these. Without it, it is done after all.

## Steps

Each step has exactly one of these.

| Step | Type | Meaning |
|---|---|---|
| `command` | [command](commands.md) and its arguments | Gives a command and waits until it is done, as each command says. Whoever gets an order has a role in the scene. |
| `attach`, `to` | rule, role or `controlled` | Gives a rule until the scene ends. `controlled` is everybody of `takesControl`. The scene goes on at once, also if the rule is refused. At most 64 without `untilMoment`. |
| `sets` | changes of facts | Changes [facts](facts.md#a-change-of-a-fact). |
| `wait` | seconds, above 0 | Waits. |
| `look` | see [camera shots](camera-shots.md) | Shows something. |
| `fade` | see [fade and light](lights.md) | Lays a colour over the picture, or takes it away. |
| `light` | see [fade and light](lights.md) | Changes the light. |
| `lamp` | see [lamps](lamps.md) | Lights a lamp in the world, changes it or puts it out. |
| `audio` | see [sounds](sounds.md) | Begins a sound with a name, changes it or fades it out. |
| `audioLevel` | see [sounds](sounds.md#levels-of-kinds) | Turns whole kinds of sounds down, or back up. |
| `script` | see [a script of the game](scene-bodies.md#a-script-of-the-game) | Lets code of the game change the pose of somebody of the scene. |
| `gaze` | see [who looks at whom](scene-bodies.md#who-looks-at-whom) | Has people of the scene look at somebody or something. |
| `reachFor` | see [a hand that stays on something](scene-bodies.md#a-hand-that-stays-on-something) | Has people of the scene hold a hand to somebody or something. |
| `cameraReturns` | flight | Gives the camera back before the end, and with it the picture without a fade and the usual light. |
| `until` | condition | Waits until it holds. |
| `signal` | thing id | Waits for a signal of the thing. One from earlier in the scene counts, once for each line of steps. |
| `moment` | name | Says that a moment is there. Some step has to wait or ask for it. |
| `untilMoment` | name | Waits for that moment. |
| `release` | role | Lets them go: they obey their mind or the player again, and what the scene attached to them ends. With the role of `takesControl` the whole group goes, but not those held in another role. |
| `hold` | role | Takes them back, or takes one with `"held": false`. |
| `all` | list of steps | Does them together, and goes on when all have ended, also if some failed. |
| `first` | list of steps | Does them together, and goes on when one is done. The others are stopped. A line whose last step failed does not count as done. |
| `steps` | list of steps | Does them one after the other, as one line in `all` or `first`. |
| `repeat`, `while` | list of steps, condition | Does them again and again while the condition holds, or without end. |
| `timeline`, `cast` | see [timelines](timelines.md) | Does each entry at its second. |
| `if`, `then`, `else` | condition, lists of steps | Does one or the other. |
| `chance`, `then`, `else` | formula, lists of steps | Does `then` as often as the chance says, from 0 to 1. |

These go with a step:

| Member | Type | Default | Meaning |
|---|---|---|---|
| `when` | condition | none | The step is left out if it does not hold. |
| `chance` | formula | always | How likely the step is done, from 0 to 1. It is drawn once, after `when`, and not again for a retry. |
| `untilMoment` | name | none | With `command` or `attach`: ends what it does when the moment comes, as if it had finished. If the moment is there already, the step is left out. An `attach` then waits for the moment, and its `to` is not `controlled`. |
| `within` | seconds, above 0 | see below | After how long it fails. |
| `noLimit` | boolean | false | Whether it may take as long as it likes. Not with `within`. |
| `noReport` | boolean | false | Whether a long wait is meant, and is not reported. Only for a step without a limit. |
| `ifFails` | `goOn`, `end` or `put` | `goOn` | What follows a failure. `end` breaks the scene off. `put` is only for `walk`: whoever finds no way (`ore:no-way`) is put there, if the scene holds them. After any other failure it is as `goOn`. |
| `retryAfter` | seconds, above 0 | none | With `command`, or `attach` with `untilMoment`: tries again after a refusal, or when a walk is stuck (`ore:stuck`). |
| `retries` | whole number, 1 or more | 3 | How often it tries again. |

`within` and `noLimit` go with `command`, `until`, `signal`, `untilMoment` and `hold`. Without them:

- 30 seconds for `walk`, `face`, `jump`, `use`, `until`, `signal` and a step `untilMoment`.
- No limit for `talk`, `animate` and other commands, and for a command or `attach` with `untilMoment`.
- The `waits` of the scene for `hold`. Without `waits` it fails at once.

A step that waits without a limit is reported in the log once after 120 seconds, and goes on waiting.

`within` counts anew for each try. `wait`, `look`, `fade`, `light`, `lamp`, `audio`, `audioLevel`, `script`, `gaze`, `reachFor`, `cameraReturns`, `moment`, `all`, `timeline`, and an `attach` without `untilMoment` never fail, so `ifFails` does nothing on them.

A [brain](ai-brain.md) in `attach` needs another `priority` than that of their own, or their own does not come back.

Conditions in steps read facts of the world, those of `activator` and of the roles that the game names, such as `activator.mood`, and [functions](formulas.md#functions). Facts of a thing of a level cannot be read by its id. A condition that reads a role which nobody has does not hold.

## Lines that wait for each other

```json
{ "all": [
  { "steps": [{ "command": "walk", "who": "captain", "to": "left", "speed": 2 }, { "moment": "arrived" }] },
  { "command": "walk", "who": "guard", "to": "right", "speed": 1, "untilMoment": "arrived" }
] }
```

The guard walks until the captain is there, and stops. A scene has at most 128 moments. `moment(arrived)` asks for one in a condition of a step.

For the same order to several, such as a walk side by side, write a [list as `who`](commands.md#several-who-get-an-order).

Somebody who talks can [play a clip](talks.md#clips-during-a-talk), or [turn or walk](talks.md#turns-and-walks-during-a-talk), in another line, and the talk goes on.

## Steps that repeat

- `while` is asked before each round. A round that has begun is done to its end.
- With each round, the moments said in it are taken back, and what it attached ends. Attach what should last before the `repeat`. A `signal` in a round waits for one since the round before.
- `moment(arrived)` in `while` reads the round before.
- A step after a `repeat` without `while` never comes, so put it into a `first` with what ends it.
- For a guard on a round who can be talked to, set `held` to `false`, and write `hold` with `noLimit` and then `release` before each `walk`.
