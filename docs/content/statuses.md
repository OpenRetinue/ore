# Statuses

A status is something with a name that somebody has for a while, such as a blessing, a curse or a poison. It gives them rules, and says what happens when another of its kind comes. The files are lists of statuses in the folder `statuses`.

What needs no name does without: [harm over time](harm.md#the-rules-oreharm-over-time-and-oreheal-over-time) has its own `seconds`.

## A venom of which the stronger one stays

`statuses/venom.json`

```json
[{ "id": "venom", "kind": "poison", "seconds": 8, "again": "keepsStronger", "strength": "value(harm)",
   "values": { "harm": "2 + source.level / 2" },
   "gives": { "harm": { "rule": "ore:harm-over-time", "kind": "poison", "amount": "value(harm)" } } }]
```

`abilities/venom.json`

```json
[{ "id": "sting", "targets": "enemy", "range": { "most": 1.5 },
   "do": [{ "attach": { "rule": "statuses:active", "status": "venom" }, "to": "target" }] },
 { "id": "antidote", "targets": "self",
   "do": [{ "command": "end_status", "who": "user", "status": "poison" }] }]
```

The venom harms more the higher the level of whoever gave it. The antidote ends every status of the kind `poison`.

## Fields

| Field | Type | Default | Meaning |
|---|---|---|---|
| `id` | id | required | The name. |
| `gives` | rules by name | none | What they have meanwhile. |
| `seconds` | formula | none | How long it lasts, at least one step. Without it, until something ends it. |
| `values` | formulas by name | none | Numbers that `gives`, `seconds` and `strength` read as `value(name)`. The values do not read each other. |
| `kind` | id | its own `id` | Statuses of one kind meet each other. Others go on side by side. A status that inherits has a kind of its own unless its parent writes `kind`. |
| `again` | text | `renews` | What it does when it meets another of its kind. |
| `strength` | formula | 0 | How strong it is, for `keepsStronger`, which needs it written. |

| `again` | Meaning |
|---|---|
| `renews` | It replaces the present one, stronger or not, with its whole time and its own numbers. So a weak curse ends a strong one. The same status keeps its beats, so a poison that is renewed often still harms, and it counts for the new giver. The `shots` and `times` of what it gives count anew. |
| `keepsStronger` | It is refused if the present one is stronger, by the strength of its beginning. Otherwise as `renews`. |
| `restartsTime` | The present one stays with its numbers and its giver, and its time begins anew. |
| `adds` | Both go on, each with its own time. |
| `refuses` | It is refused. |

- `seconds`, `values` and `strength` are worked out once, at the beginning. They read whoever has the status without a role, and whoever gave it as `source`. Without a giver, or once they are gone, what reads `source` is 0. A number that is not finite counts as 0 too.
- Other formulas in `gives` are read as ever: `"add": "level"` changes with the level.
- `value(name)` works only in `attributes:change`, `ore:harm-over-time`, `ore:heal-over-time`, `ore:absorbs` and `ore:shares-harm`. In any other rule it fails only when it is read, and no check at load finds it.
- Harm and healing in `gives` have no `seconds`, `stack` or `again`, and [`ore:hold`](combat.md#orehold) no `seconds`: they last as long as the status.
- A status ends early once nothing is left of what it gave, such as a stun that was resisted. One that also harms goes on without the stun, and a renewal does not try the stun again. So what acts only once does not belong into `gives`. A status without `gives` is only a name, and stays.
- It ends when its owner dies. While they are away its time stands still. A save at a waypoint does not keep it.

## Giving and ending one

- The rule `statuses:active` with the field `status` gives one, wherever a rule can be attached.
- The commands `give_status {who} {status}` and `end_status {who} {status}`. `end_status` also takes a kind.
- The `source` is the user of the ability, also for what they give themselves, or the maker of the volume. In a talk, a trigger or a volume that a level places it is nobody.

## Asking for one

- `has_status(venom)` or `target.has_status(poison)`, with a status or a kind.
- `target.has_status_from(venom, user)` asks for one from a giver, who is a role or a thing of a level.
- `status_seconds(venom)` is the time left: 0 without one, infinity without an end, and of several the longest.
- In a talk: `<<if speaker_has_status("blessing")>>`.
- In a [cue](cues.md#what-while-reads): `"while": "status:venom"`.
- A trigger or a quest looks twice a second, and `when` of a stance once a second. The `while` of a rule and the `needs` of an item cannot ask for it.

## An aura

An aura is a volume that gives a short status again and again. Whoever stands in this light has a shield of 5, which comes back after it is used up and ends within a second outside:

`statuses/aura.json`

```json
[{ "id": "in_the_light", "seconds": 1, "again": "restartsTime",
   "gives": { "guard": { "rule": "ore:absorbs", "amount": 5 } } }]
```

`entities/aura.json`

```json
[{ "id": "light", "volume": { "shape": { "kind": "sphere", "size": [10, 10, 10], "facing": 0 } },
   "rules": { "light": { "rule": "things:affects", "every": 0.5, "counts": ["friend", "self"],
     "do": [{ "attach": { "rule": "statuses:active", "status": "in_the_light" }, "to": "target" }] } } }]
```

## Abilities that a brain does not waste

The [`ai`](abilities.md#ai) of an ability can ask for the statuses of the `target`, so a brain uses it only where it is of use.

`statuses/brains.json`

```json
[{ "id": "slow_venom", "kind": "poison", "seconds": 8,
   "gives": { "harm": { "rule": "ore:harm-over-time", "kind": "poison", "amount": 1 } } },
 { "id": "blessing_of_life", "kind": "blessing", "seconds": 60,
   "gives": { "heal": { "rule": "ore:heal-over-time", "amount": 1 } } },
 { "id": "stunned", "seconds": 2,
   "gives": { "held": { "rule": "ore:hold", "condition": "stunned" } } }]
```

`abilities/brains.json`

```json
[{ "id": "cure", "targets": ["self", "friend"], "range": { "most": 8 }, "windUp": 0.5, "cooldown": { "seconds": 1 },
   "ai": { "if": "target.has_status(poison)", "weight": "2 - target.life_share", "apart": 0 },
   "do": [{ "command": "end_status", "who": "target", "status": "poison" }] },
 { "id": "bless", "targets": ["self", "friend"], "range": { "most": 8 }, "windUp": 0.5, "cooldown": { "seconds": 1 },
   "ai": { "if": "user.enemies_known >= 2 and not target.has_status(blessing)", "apart": 0 },
   "do": [{ "attach": { "rule": "statuses:active", "status": "blessing_of_life" }, "to": "target" }] },
 { "id": "venomous_bite", "targets": "enemy", "range": { "most": 1.5 }, "windUp": 0.3, "cooldown": { "seconds": 1 },
   "ai": { "if": "target.status_seconds(slow_venom) < 2", "apart": 0 },
   "do": [{ "attach": { "rule": "statuses:active", "status": "slow_venom" }, "to": "target" }] },
 { "id": "stunning_blow", "targets": "enemy", "range": { "most": 1.5 }, "windUp": 0.3, "cooldown": { "seconds": 1 },
   "ai": { "if": "not target.has_status(stunned)", "apart": 0 },
   "do": [{ "attach": { "rule": "statuses:active", "status": "stunned" }, "to": "target" }] }]
```

- With a weight of `1 - target.life_share`, `cure` would never go to somebody with full life, as a weight of 0 is not chosen.
- `ore:hold` alone has no name that a formula could ask for, so the stun is a status. If its hold is resisted, the status ends at once, and the brain tries again.
- The time in `venomous_bite` is longer than the wind-up and the way, or the venom ends in between.
- With `"apart": 0` no second one of the group does the same to the same target. A shot in flight is not counted, so two archers can still poison the same enemy.

## A fright that passes

Raiders run for four seconds when they are badly hurt or when one of them falls nearby. The status gives a brain with a higher `priority`. Each flight costs one `nerve`, so it happens at most twice in a fight. The nerve comes back once nothing has frightened them for a minute.

- The `cooldown` of `panic` counts from the beginning of a flight, so a blow during the flight costs no more `nerve`.
- Whoever has nowhere to run stands still until there is a way or the status ends.
- Whoever runs so far that their region falls asleep keeps the status, which goes on only once somebody is near again.

`amounts/raiders.json`

```json
[{ "id": "nerve", "most": 2, "regains": 2, "pause": 60 }]
```

`statuses/raiders.json`

```json
[{ "id": "frightened", "seconds": 4, "again": "restartsTime",
   "gives": { "flight": { "rule": "ai:brain", "priority": 2, "choices": [
     { "choice": "ai:flee", "within": 15, "speed": 5, "way": { "distance": 8, "leastDistance": 3, "safeDistance": 12 } },
     { "choice": "ai:follow-orders-only" }] } } }]
```

`abilities/raiders.json`

```json
[{ "id": "slash", "targets": "enemy", "range": { "most": 1 }, "windUp": 0.4, "recovery": 0.4, "repeats": true,
   "do": [{ "strike": { "harm": [{ "least": 3, "most": 5 }] } }] },
 { "id": "panic", "targets": "self", "isImmediate": true, "costs": { "nerve": 1 }, "cooldown": { "seconds": 8 }, "ai": { "weight": 0 },
   "do": [{ "attach": { "rule": "statuses:active", "status": "frightened" }, "to": "user" }] },
 { "id": "badly_hurt", "on": "harmed", "targets": "self", "needs": [{ "if": "user.life_share < 0.3", "reason": "raiders:unhurt" }],
   "do": [{ "command": "use", "who": "user", "ability": "panic", "target": "user" }] },
 { "id": "last_cry", "on": "dies", "targets": "self",
   "do": [{ "area": { "sphere": 15, "counts": "friend",
     "do": [{ "command": "use", "who": "target", "ability": "panic", "target": "target", "chance": 0.7 }] } }] }]
```

`entities/raiders.json`

```json
[{ "id": "raider", "body": { "radius": 0.4, "height": 1.8 }, "amounts": ["life", "nerve"], "rules": {
     "sight": { "rule": "ai:sight", "range": 15 },
     "known": { "rule": "abilities:known", "abilities": ["slash", "panic", "badly_hurt", "last_cry"] },
     "brain": { "rule": "ai:brain", "choices": [{ "choice": "ai:abilities" }] } } }]
```

## Fear of a killer

Bandits who see one of them killed run from the killer for five seconds, and from nobody else. The dying one marks the killer with a status, which a player would see among their own.

- Only those who have the killer in sight run. Without `in_sight` in `only` whoever knows the killer but does not see them stands still.
- Every brain that asks for the status shares the fear.

`statuses/bandits.json`

```json
[{ "id": "slew_a_bandit", "seconds": 5, "again": "restartsTime" }]
```

`abilities/bandits.json`

```json
[{ "id": "slash", "targets": "enemy", "range": { "most": 1 }, "windUp": 0.4, "recovery": 0.4, "repeats": true,
   "do": [{ "strike": { "harm": [{ "least": 3, "most": 5 }] } }] },
 { "id": "mark_the_killer", "on": "dies", "targets": "enemy", "range": { "most": 40 },
   "do": [{ "attach": { "rule": "statuses:active", "status": "slew_a_bandit" }, "to": "target" }] }]
```

`entities/bandits.json`

```json
[{ "id": "bandit", "body": { "radius": 0.4, "height": 1.8 }, "amounts": ["life"], "rules": {
     "sight": { "rule": "ai:sight", "range": 15 },
     "known": { "rule": "abilities:known", "abilities": ["slash", "mark_the_killer"] },
     "brain": { "rule": "ai:brain", "choices": [
       { "choice": "ai:flee", "only": "in_sight and target.has_status(slew_a_bandit)", "within": 15, "speed": 5,
         "way": { "distance": 8, "leastDistance": 3, "safeDistance": 12 } },
       { "choice": "ai:abilities" }] } } }]
```
