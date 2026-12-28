# Actions and commands

An action makes something happen. It gives a command, such as `walk`, attaches a rule to somebody, or changes facts. All commands are in the [list of commands](command-list.md).

```json
"do": [
  { "command": "walk", "who": "captain", "to": "gate", "speed": 2 },
  { "attach": { "rule": "ore:invulnerable" }, "to": "activator", "when": "not met_captain" },
  { "sets": [{ "fact": "met_captain", "to": true }, { "fact": "activator.mood", "to": "friendly" }] }
]
```

The captain walks to the gate, whoever set this off cannot be harmed if they have not met the captain, and two facts change.

Actions are written in `do` of a [trigger](triggers.md), of an outcome of a [quest](quests.md) and of an [ability](abilities.md), in the steps and `afterwards` of a [scene](scenes.md), and in [`things:affects`](thing-platforms.md#thingsaffects). [Talks](#commands-in-talks) give commands too.

## Fields

An action has exactly one of `command`, `attach` and `sets`.

| Field | Type | Default | Meaning |
|---|---|---|---|
| `command` | text | none | The name of a command. |
| any other field | as the command says | none | With `command`: a [parameter](#the-types-of-parameters) of it, by its name. |
| `attach` | [rule](rules.md) | none | A rule to attach: `rule` names it, and its other members belong to it. |
| `to` | role or thing of a level | none | With `attach`: who gets the rule. Some commands have a parameter `to` of their own. |
| `sets` | list of [changes](facts.md#a-change-of-a-fact), not empty | none | Facts to change, in their order. |
| `when` | condition | always | What has to hold when its turn comes. |
| `chance` | formula, 0 to 1 | 1 | How likely it is done, drawn once after `when` held. |

- An action is left out if its `when` fails or nobody has a role that it reads.
- Actions are done in their order, and each sees what those before it have changed. One that is refused does not stop the others. In a [scene](scenes.md) `ifFails` says that.
- An attached rule stays until it ends by itself. A scene ends the rules of its steps when it ends.

### Facts to change

`sets` is for facts of the world and of roles. For a thing of a level use [`set_fact`](command-list.md#facts-and-numbers). If nobody has the role of one change, the others are done. Only in a quest is the whole action left out then.

## The types of parameters

| Type | Written as |
|---|---|
| somebody | A role, such as `activator`, or the id of a thing of a level. |
| several | As somebody, or a list of them, see [below](#several-at-once). |
| place | As somebody, or a point `[x, y, z]`. In an [ability](ability-effects.md#commands) also `point` and `middle`. Or a place [before or between them](#places-before-somebody-or-between-two). |
| flag | `true` or `false`. |
| number | A number. |
| formula | A number or a [formula](formulas.md), such as `"10 + user.power"`. It reads the roles that are there, and is worked out when the command is given. |
| text | Any text, or one of the words that the list names. |
| id | The id of what the list names, such as an ability. |

- A formula that gives less than the least value of the parameter counts as that value. If it gives no finite number, such as after a division by 0, the command is left out with an error, and a talk ends.
- In a scene, only those who have a role of it take an order such as `walk`, and can be `who` of the commands [listed below](#a-thing-that-is-far-away).
- Everybody whom an action names has to be there, or it is not done.
- `to` in an action of a quest is a role and no thing.

### Places before somebody or between two

| Written as | Where |
|---|---|
| `{ "before": "captain", "meters": 2 }` | So far in front of them, or up to the wall. Below 0 it is behind them. |
| `{ "between": ["captain", "gate"], "share": 0.25 }` | On the line from the first to the second, after that share of it. Without `share` it is the middle. |

The place is found once, when the command is given. It is a point, so whoever is [put](command-list.md#walking-and-orders) there keeps their facing.

## Roles

| Where | Roles |
|---|---|
| trigger | `activator`, and with [`talkEnded`](triggers.md#the-end-of-a-talk) `speaker` and `listener` |
| scene | `activator`, and the roles that the scene lists |
| talk | `speaker`, `listener`, and roles of the game |
| ability | `user`, `target`, and [`held`](ability-effects.md#commands) |
| `things:affects` | `target`, `volume`, `maker` |
| quest | roles of the game |

A thing of a level cannot have the id of a role, nor `point` or `middle`.

## Several at once

A parameter of the type "several" takes a list: `{ "command": "hide", "who": ["captain", "gate"] }`. The command is done for each in turn. One who is refused or not there does not stop the others, and `retryAfter` and `ifFails` of a scene do nothing for them.

### Several who get an order

In the steps of a [scene](scenes.md), `who` of `walk`, `jump`, `face`, `animate`, `use` and every other command that gives an order to one can be a list too:

```json
{ "command": "walk", "who": ["captain", "fighter", "mage"], "to": "gate", "speed": 1.5 }
```

- Each does it as in a step of their own in `all`, with the `within`, `retryAfter`, `ifFails` and `untilMoment` of the step. It is done when the last one is. What fails for one is in the log with their name and stops nobody else.
- With `walk` and `jump` the first goes to the place, and the others as far from it, and on the same side, as they stand from the first when the step begins. Whoever would come behind a wall stops before it.
- These places do not turn with the way. Whoever walks beside the first to the north walks in front of or behind them once the road has turned east. Where that matters, give each a place of their own behind the bend.
- With `seconds` each goes as fast as their own way needs, so all arrive together. With `speed` all go at the same one.
- If the first is away, the next in the list takes the place.

## What waits for a command

A trigger waits for nothing. Scenes and talks go on once a command is done:

- `walk`, `face`, `jump`, `use`, `talk` and `animate` are done when the person has finished.
- All others are done at once. What they began, such as a throw, goes on.
- In a scene the first four fail after 30 seconds, unless the step has another `within`, or `noLimit`. `talk` and `animate` have no limit.
- A command that is refused ends a talk.

## A thing that is far away

A thing of a level is only in the world while somebody is [near](levels.md). A command that names it still works: `move far_gate open` opens the gate, and it is open when somebody comes. The same holds for `attach`.

- What was used up or removed for good does not come back for it.
- The thing sleeps, so a command that needs somebody awake is refused, such as `spawn_from`.
- It does not work for whoever is to take an order (`who` of `walk` and the like, of `animate`, `put`, `fill`, `end_cooldowns`, `gain_experience`, `share_experience` and `autocast`), for a place, for the `target` of `use`, the `source` of `harm`, both of `talk`, those whom `recruit` and `dismiss` name, the `into` of `rejoin`, or for what is only shown.
- Do not name dozens of far things in one action.

## A signal that waits

A `signal` reaches triggers and scenes at once, but not the rules of a thing that sleeps, such as [`ai:dormant`](ai-awareness.md#aidormant). With `whenAwake` it waits until the thing is awake:

```json
{ "command": "signal", "thing": "crypt_door", "by": "activator", "whenAwake": true }
```

- Send it to the one whom it is meant for. When a door hears it, a guard beside it may still sleep.
- Several for one thing are given in their order. If the thing is gone for good, nothing happens.
- A save keeps the signals that wait, but not those of a trigger with `resetsOnLoad`, which sends them again.
- For a scene the command is done as soon as the signal waits.
- `by` is found again by name. Without a name, or away by then, nobody has given it.
- `start` and `stop` wait by themselves. `move`, `lock`, `unlock`, `attach`, `set_fact` and `give_status` work on what sleeps.

## The dead

| Command | For the dead |
|---|---|
| `remove`, `hide`, `show`, `put`, `end_cooldowns`, `end_status`, `set_fact`, `signal`, `give_item`, `take_item`, and `spawn` and `drop_loot` at them | is done |
| `walk`, `face`, `jump`, `push`, `pull`, `lift`, `drop`, `animate`, `fill`, `give_status`, `harm`, `heal` | is refused |

`attach` gives them only a rule that works for the dead, such as `things:hidden`. To remove a body some time after a death use [`death`](entities.md#death), or a trigger with `died` and `delay`.

## Commands in talks

In the text of a [talk](talks.md) the arguments follow the name in the order of the [list](command-list.md), without their names:

```
<<walk captain gate 2>>
<<play_sound "old door" gate>>
```

A text with spaces stands in quotation marks. A quotation mark in a text is written `\"`. A list or a point is one argument: `[1,2,3]` without spaces, and names as `"[\"captain\", \"gate\"]"`.
