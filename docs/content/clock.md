# The hour and the day

A world can have a clock. Conditions read what time it is, triggers wait for an hour, and commands let time pass. The game switches it on with [`AddWorldClock`](../programming/world.md#the-hour-and-the-day), and says how long a day takes, at which hour a new world begins and what the parts of the day are called. Without that call none of this exists.

```json
[{ "id": "gate_closes", "when": "day_part == night", "do": [{ "command": "move", "thing": "gate", "position": "closed" }] },
 { "id": "cock_crows", "on": [{ "hour": 5.5 }], "do": [{ "command": "signal", "thing": "cock", "by": "cock" }] }]
```

The gate closes as the night begins, and the cock crows each day at half past five. The game has a part of the day with the name `night`.

People with a day of their own have the rule [`ai:routine`](ai-brain.md#airoutine), which says where they belong at which hour.

## Names

| Name | Type | Reads |
|---|---|---|
| `hour` | number | The hour with its fraction, from 0 to below 24. Half past nine in the evening is 21.5. |
| `day` | number | The day. The first is 1, and the next begins at midnight. |
| `day_part` | choice | The part of the day, such as `morning` or `night`. Only in a game that has such parts. |

- `day` and `day_part` are [facts](facts.md) that only the clock sets. A change of one of them in content is a problem as the game loads.
- What waits for `day` or `day_part`, such as a trigger, a quest or a [`while`](rules.md#a-rule-under-a-condition), notices a change at once. Nobody is told that `hour` has changed, so a trigger or a quest with it in a condition notices it within half a second, and a `while` cannot read it. For a moment of the day use the [cause `hour`](#the-cause-hour).
- `hour >= 21 or hour < 6` holds at night, over midnight. `day_part == night` says the same in one word.

## Commands

| Command | Meaning |
|---|---|
| `pass_time hours` | So many hours pass at once, more than 0. |
| `pass_time_until hour` | Time passes at once until it is this hour, today or tomorrow. If it is that hour now, a whole day passes. |
| `set_hour hour` | It is this hour of the same day, earlier or later, and nothing of the time between happens. For the start of a chapter or for a scene. |
| `start_clock`, `stop_clock` | The clock runs on, or stands still. |

- `pass_time` and `pass_time_until` work also while the clock stands still. It then stands at the new hour.
- They move the clock and nothing else. Cooldowns, effects, spawners and the `delay` of a trigger do not go on by them.
- `day` and `day_part` have their new values at once, and none of those between.
- A game can refuse to let time pass, such as in a fight.

## The cause `hour`

`{ "hour": 21.5 }` among the [causes](triggers.md#causes) of a trigger happens each day at this hour, from 0 to below 24. Nobody sets it off, so there is no `activator`.

- If `pass_time` goes beyond the hour, it happens too, but once, however many days have passed. Several hours then come in the order in which they were due last, in the steps after the jump. When they come, `hour`, `day` and `day_part` show the time after the jump.
- The hour at which a new world begins happens first on the second day.
- `set_hour` makes no hour happen, and also forgets those of a jump that have not come yet.
- It happens also while everything that the trigger names is away. What it does then follows the rules for [a thing that is far away](commands.md#a-thing-that-is-far-away).
- It counts until the trigger fires, as other causes do. With `{ "inside": "crypt" }` beside `{ "hour": 0 }`, the trigger fires as soon as somebody comes into the crypt after a midnight.
- For what is so at night and not by day, such as a closed gate, use `when` with `day_part`. It is right also after `set_hour` and in a new world that begins at night.

## How it runs

- The clock counts the steps of the world, so it stands still in a pause and goes slower in [slow time](slow-time.md).
- A day is a whole number of steps. An hour begins with the first step that is not before it.
- A save keeps the hour, the day and whether the clock runs. A load makes no hour happen that has happened before.
