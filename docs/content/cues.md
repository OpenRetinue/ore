# Cues

A cue says what is seen and heard when something happens (`on`) or while something holds (`while`). Write cues in the folder `cues`. The names of clips, sounds and effects are those of the game, and no check at load finds a wrong one.

```json
[
  { "id": "spell_charge", "on": "ability.started", "of": "spell", "clip": "cast", "sound": "charge" },
  { "id": "fireball", "on": "ability.started", "of": "fireball",
    "effect": { "what": "sparks", "at": "hand", "stops": "fades" } },
  { "id": "frost", "on": "ability.started", "of": "frost", "sound": null, "effect": "snow" },
  { "id": "steel_on_wood", "on": "struck", "by": "slashing", "against": "wood", "sound": "chop" },
  { "id": "burning", "while": "rule:burning", "effect": "flames" }
]
```

Every ability with the mark `spell` plays the clip and the sound of `spell_charge`. The fireball adds sparks, and frost is silent.

## Fields

| Cue | Type | Default | Meaning |
|---|---|---|---|
| `id` | id | required | Its name. |
| `on` | moment | none | What happens. Exactly one of `on` and `while`. |
| `while` | name | none | What holds. |
| `of` | id or mark | any | Only with `on`: the ability or thing that the moment is of. |
| `by` | id, mark or family | any | Only with `on`: the kind of harm that does it. |
| `against` | id or mark | any | Only with `on`: whom it happens to. |
| `clip` | channel | not named | The clip of the body. With `while` it is repeated while the body stands. |
| `sound` | channel | not named | The sound. |
| `effect` | channel | not named | The effect. |

A cue names at least one channel. A channel is a name, `null` for silence, or an object. In a cue with `inherits`, a name alone keeps the `at` and `stops` of the parent.

| Channel | Type | Default | Meaning |
|---|---|---|---|
| `what` | text | required | The name of the clip, the sound or the effect. |
| `at` | text | none | Where on the body, such as a bone. |
| `stops` | `atOnce` or `fades` | `atOnce` | How an effect ends: it is removed, or nothing new is made and the rest runs out. |

## Moments

| `on` | When | Can name |
|---|---|---|
| `ability.started` | An ability starts, unless it has [`isImmediate`](abilities.md#fields). | `of` |
| `struck` | A blow hits, also a [staged](staged-blows.md#what-is-seen) one. | `by`, `against` |
| `harmed` | Harm that is no blow, such as poison, also if nothing of it was left. | `by`, `against` |
| `deflected` | Somebody [turns a shot away](ability-rules.md#abilitiesdeflects), or a [staged](staged-blows.md#what-is-seen) blow is blocked or returned. | `against` |
| `bounced` | A shot [bounces](entity-bodies.md#bounces), or a [prop that falls](props.md#a-prop-that-falls-as-a-body) strikes, off a wall or the ground. | `of` |
| `died` | Somebody dies. | `against` |

- `by` is the kind of the part of the harm of which most was left.
- A cue that names something that its moment does not have never plays.
- `deflected` and `bounced` are shown where the shot or the blow was.
- A game can add moments. An `on` that no moment has never plays, and it is an error at load only if the game lists its moments.

## Which cue is chosen

Each channel is chosen for itself, so a fireball has the sound of every spell and sparks of its own.

- The cue that names the closest `of` wins: first the id, then its marks or families in their order, then no `of`. If two are equal, `by` decides in the same way, then `against`, then the order of their ids.
- A channel that is left out is looked for in the next cue. `null` ends the search, and nothing is played.
- In a cue with `inherits`, `null` silences the channel of the parent too.
- A clip name is looked for in the [`reactions`](bodies.md#fields) of the body first, so each kind of body can have its own.

## What `while` reads

| `while` | Holds while |
|---|---|
| `rule:` and a rule | Somebody has that rule and it is awake: `rule:burning`, `rule:ai:sight`. |
| `status:` and a [status](statuses.md) or its kind | Somebody has it: `status:venom`, `status:poison`. |
| `placed:` and a name | A thing with the rule [`things:cue`](things.md#thingscue) is near. |

- A game can add names.
- Every cue of a name is shown, not only the closest.
- It ends when the state ends, or when the body is [hidden](things.md#thingshidden) or not shown any more. After a load it begins again.
- What begins and ends in the same moment is never shown.

## Cues of a place

```json
[{ "id": "torch", "while": "placed:torch", "effect": { "what": "flames", "stops": "fades" }, "sound": "crackle" }]
```

This is for whatever has the rule `things:cue` with `"what": "torch"`, also for a place without a body. If it is switched off, it ends as `stops` says. If it is too far away or gone, it ends at once. Each `what` of a `things:cue` needs such a cue.

## Sounds without a cue

The command [`play_sound`](command-list.md) plays a sound by its name, and no cue is needed.

```json
{ "command": "play_sound", "sound": "hammer", "at": "smith", "volume": 0.7, "pitch": [0.95, 1.05] }
```

- `volume` (0 or more) and `pitch` (above 0) are multiplied with what the game says of the sound, and 1 without them. A `volume` of 0.5 is about 6 decibels less, and a `pitch` of 2 is an octave higher and twice as fast.
- Written as `[least, most]`, one between them is drawn each time. A scene that is played again from the same state sounds the same.

The world does not keep it: what was asked for before a load, or while the player fast-forwards a scene, is not heard. For a sound that a scene changes or ends, see [sounds of a scene](sounds.md). For music that goes on, write a cue with `while` for a rule that lasts as long as the music.
