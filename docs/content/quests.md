# Quests

A quest has tasks to do and outcomes in which it can end. It moves by facts alone, and no command starts it. Write quests in the folder `quests`.

```json
[
  { "id": "work_for_the_smith", "startsWhen": "promised_smith",
    "tasks": [
      { "id": "collect_ore", "count": "ore", "to": 3 },
      { "id": "bring_ore", "after": ["collect_ore"], "when": "gave_ore" }
    ],
    "outcomes": [
      { "id": "forged", "after": ["bring_ore"],
        "sets": [{ "fact": "ore", "add": -3 }],
        "do": [{ "command": "play", "scene": "smith_forges" }] },
      { "id": "too_late", "when": "smith_left", "fails": true }
    ] }
]
```

The quest begins when the fact `promised_smith` is set, asks for three pieces of ore and then to bring them, and fails if the smith leaves first.

## Fields

| Quest | Type | Default | Meaning |
|---|---|---|---|
| `id` | id | required | Its name. |
| `startsWhen` | `true` or a condition | required | When it begins. With `true` it is open from the start. |
| `tasks` | list of tasks | required, can be empty | What there is to do. |
| `outcomes` | list of outcomes | required | How it can end. At least one does not fail. If several are reached at once, the first counts. |

A game can add fields of its own to a quest.

| Task | Type | Default | Meaning |
|---|---|---|---|
| `id` | text | required | Its name in the quest. Unlike other ids, upper and lower case count, also in `after`. |
| `after` | list of task ids | none | The tasks that have to be done before this one opens. |
| `when` | condition | none | The task is done when this holds. Either `when`, or `count` and `to`. |
| `count` | formula | none | What to count. |
| `to` | number, above 0 | none | The task is done when `count` is at least this. |
| `optional` | boolean | false | Needed on a task that no outcome needs, directly or through the `after` of another. |
| `at` | list of ids | none | [Where it leads](#where-a-task-leads), such as for a marker on a map. |

| Outcome | Type | Default | Meaning |
|---|---|---|---|
| `id` | text | required | Its name in the quest. |
| `after` | list of task ids | none | The tasks that have to be done. It needs `after`, `when` or both. |
| `when` | condition | none | What has to hold. |
| `fails` | boolean | false | Whether the quest has failed with it. |
| `sets` | list of [changes of facts](facts.md#a-change-of-a-fact) | none | Facts of the world that change with the end. Each has `fact`, and either `to` or `add`. |
| `rewards` | list of rewards | none | What it gives. |
| `do` | list of [actions](commands.md) | none | What happens then, in this order: `command`, `attach` with `to`, or `sets`, each with `when` and `chance` if you like. |

The kinds of reward come from the game. Each entry names its kind, usually in `kind`, with the fields of that kind beside it: `{ "kind": "gold", "amount": 20 }`.

## Where a task leads

```json
{ "id": "bring_ore", "after": ["collect_ore"], "when": "gave_ore", "at": ["smith", "smithy_back_door"] }
```

- `at` names things and people of a [level](levels.md), [arrivals](arrivals.md), or roles that the game names for quests. A role comes before a thing of the same name.
- A name that is none of these is a problem when the game loads, and so is one that is both a thing and an arrival.
- The place follows whoever moves. It counts only while the task is open.
- A thing in a region that is not loaded has a place too: where it was left, and for a person or a platform of a level where the level places it.
- Who is dead or on a journey, what is gone for good and what somebody carries has no place. If all of them have none, the task has none.
- Somebody [hidden](things.md#thingshidden) has a place, and the game is told that they are hidden.

## What the conditions can read

- Conditions, counts and `sets` read only the world: its facts, the names that the game gives, such as `day`, and [functions](formulas.md#functions) such as `is_open(gate)`. There is no role in them. For something about a person, let a trigger or a talk set a fact of the world.
- What needs a source and a target cannot be read: `bearing`, `behind`, `height` and `distance` without brackets.
- The actions in `do` can also use the roles that the game names for quests, such as `party`. An action that names a role which nobody has is left out as a whole, also if only its `when` or one of its `sets` names it.
- The `to` of an `attach` is a role and no thing of a level.

| Function | Holds when |
|---|---|
| `quest_active(id)` | The quest has begun and has not ended. |
| `quest_done(id)` | It has ended with an outcome that does not fail. |
| `quest_failed(id)` | It has ended with an outcome that fails. |

## How a quest moves

- A change of a fact or of another quest is noticed at once, and any other change within half a second.
- A task stays done, also if its condition stops holding or the count falls.
- A task whose condition holds already is done as soon as it opens. So a quest can begin and end at once.
- Tasks that are open when the quest ends are shown as dropped. Those that never opened stay hidden.
- A quest that has ended never begins again.
- First come the `sets`, then `do`, then the `rewards`. An action that is refused does not stop the others.
- A quest that starts with `quest_done(a)` sees all that the end of `a` has done.
- Saves keep the ids of quests, tasks and outcomes. A task with a new id is not done in old saves. A quest whose outcome is gone stays ended. A quest can name its [former ids](format.md#former-ids).
