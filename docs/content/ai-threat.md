# Threats

A brain attacks whoever is the greatest threat to its actor, and of those who are nearly equal the nearer one, see [`prefers`](ai-choices.md#choices-against-enemies). A threat grows with what somebody does, such as a blow, and fades with time. Without any of these rules the threat is the life that was lost, and half of what was healed, and it halves in 10 seconds, unless the game says otherwise.

```json
{ "rule": "ai:threat", "kinds": { "ai:harm": "amount", "ai:healing": "amount * 2" }, "halvesIn": 20 }
```

An actor with this rule turns on healers, and remembers a threat for long.

## `ai:threat`

| Field | Type | Default | Meaning |
|---|---|---|---|
| `kinds` | formulas by kind | those of the game | How much of a threat something is, by [how it was noticed](ai-awareness.md#what-an-actor-knows). A kind that is left out is as the game says. |
| `halvesIn` | seconds above 0 | 10, or that of the game | In what time a threat halves. With `1e9` it never fades. |

The formulas read `amount`, the owner without a role, and the `source` who did it. That of `ai:healing` also reads the one who was `healed`. `amount` is the life lost or gained, and for `ai:friend` the share of it that the group tells. Below 0 counts as 0, and a blow that takes no life is no threat. The formula is read once, as something happens. For an area that heals several it is read for each who is in sight, and what comes of them is added up.

An actor has one, and another takes its place.

## `ai:threat-bonus`

Changes how much of a threat its owner, or whoever wears the item with it, is to others, or others to them. Somebody can have several.

```json
{ "rule": "ai:threat-bonus", "of": "made", "kinds": ["ai:harm", "ai:friend"], "factor": 3 }
```

| Field | Type | Default | Meaning |
|---|---|---|---|
| `of` | `made`, `felt` | required | `made` is what the owner is to others, and `felt` what others are to the owner. |
| `kinds` | list of kinds | all | What it is about. |
| `add` | number | 0 | What it adds. |
| `share` | number | 0 | What it adds as a share, such as 0.5 for half as much again. |
| `factor` | number, 0 or more | 1 | What it multiplies by. |
| `when` | condition | always | When it counts. It reads only `amount`, the `source` and the `target` who feels the threat. |

All that is added comes first, then the sum of the shares, then each factor. Members of a group feel a blow to another as `ai:friend`, so a bonus for `ai:harm` alone counts only for the one who was struck. An area that heals ten counts what `add` adds ten times.

## Changing a threat on purpose

The command `change_threat` sets a threat, such as for somebody who vanishes or for a taunt that lasts:

```json
[{ "command": "change_threat", "of": "user", "factor": 0 },
 { "command": "change_threat", "who": "target", "of": "user", "shareOfGreatest": 1.1 }]
```

| Parameter | Type | Default | Meaning |
|---|---|---|---|
| `who` | somebody | everybody who knows `of` | Who feels the threat. |
| `of` | somebody | everybody whom `who` knows | Whose threat it is. |
| `factor` | formula, 0 or more | 1 | What the threat is multiplied by. |
| `add` | formula | 0 | What is added after that. It can be below 0. |
| `shareOfGreatest` | formula, 0 or more | none | Raises the threat to at least this share of the greatest that `who` feels from anybody else. It never lowers it. |

- It needs `who`, `of` or both, and either `factor` and `add`, or `shareOfGreatest` alone with `of`.
- `ai:threat` and `ai:threat-bonus` do not change what is added.
- The factor comes first here, but last in `ai:threat-bonus`. A `factor` of 0 with an `add` sets the threat.
- A threat never goes below 0. Whoever is no threat any more is still known.
- Whoever did not know them learns of them if a threat above 0 comes of it.
