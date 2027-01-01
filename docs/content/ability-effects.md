# Effects of abilities

What an [ability](abilities.md) does in `do` and `onHit`. The fields that every effect can have, such as `when` and `chance`, are under [effects](abilities.md#effects), and [shots](ability-shots.md) have their own page.

```json
{ "id": "bash", "targets": "enemy", "range": { "most": 2 }, "windUp": 0.4,
  "do": [{ "strike": { "harm": [{ "kind": "blunt", "least": 5, "most": "10 + user.strength" }], "push": 200 } }] }
```

A blow for 5 or more, which pushes its target away.

What `do` of an `area` with `speed`, a `chain` or a `delayed` and `onHit` of a shot read of the `user` is kept from when it began or the shot left. What they read of the `target` is read as it happens, and left out if it reads the `user` too and they are gone.

Blows of an `area` with `speed`, a `chain` or a `delayed` count as ranged, and nothing in them can read the `item`. Neither the ability nor the effects after them wait for them.

## strike

| Field | Type | Default | Meaning |
|---|---|---|---|
| `harm` | list of parts, up to 8 | that of the weapon | The harm. With it, the numbers of the weapon do not count. |
| `weapons` | `first`, `alternate`, `all` | `first` | Without `harm`: the main hand, the next hand each time, or one blow with each. |
| `push` | formula | 0 | The push away from the user or the middle of the area, in kilogram metres per second. |
| `hitChance` | formula | 1 | With `harm`: the chance to hit. |
| `criticalChance` | formula | 0 | With `harm`: the chance to be critical. |
| `criticalFactor` | formula | 2 | With `harm`: what a critical blow multiplies the harm by. |
| `canBeCritical` | flag | true | Whether it can be critical at all, whatever rules add. |

| Part of `harm` | Type | Default | Meaning |
|---|---|---|---|
| `kind` | id | none | The [kind of harm](harm.md). |
| `least` | formula | required | The least that is drawn. |
| `most` | formula | `least` | The most. |
| `chance` | number | 1 | How likely the part is there at all. |

- A bound below 0 counts as 0, and a `most` below `least` counts as `least`.
- With `all` each blow is avoided and answered by itself, and the rest is left out once the target is dead. If a rule refuses one blow, the next weapon strikes all the same.
- A shot has the numbers of the first weapon.
- Without `harm` it happens at each blow of a [swing with several](items.md#several-blows-in-one-swing), which can name the weapon.

## area

Does its effects to all whom it touches.

| Field | Type | Default | Meaning |
|---|---|---|---|
| `sphere` | formula | required without `length` | The radius in metres. |
| `length`, `width` | formula | none | A [lane](#a-lane) in place of a sphere, in metres. |
| `height` | formula | the `width` | How high the lane is. |
| `around` | `target`, `user` | `target` | The middle. `target` is also the point, or where a shot ended. |
| `angle` | degrees | 360 | How wide a [cone](#a-cone) opens. Only with `sphere`. |
| `counts` | one or list of [kinds](abilities.md#targets) | required | Whom it reaches. Not `point`. |
| `needsSight` | flag | false | Nothing that [stops shots](things.md#thingsblocks) may be between the middle and them. |
| `atEdge` | number | 1 | The share of harm and push that is left at the edge, from 0 to 1. |
| `speed` | number | all at once | How fast its edge moves out, in metres per second. |
| `do` | list of effects | required | What happens to each, who then is the `target`. |

- Sizes read the `user` only.
- `atEdge` falls evenly from the middle on, by the middle of the body. In a lane it goes by the distance from its beginning.
- Whom it reaches is settled once, at its start. Then each gets the whole list before the next one.
- With a `speed` the area stays where it began. `counts` and `needsSight` are asked as the edge passes, so whoever is behind a wall by then or outruns it is spared, and whoever appears behind the edge is reached too.
- An area around a `user` who is gone is left out.

### A cone

```json
{ "area": { "around": "user", "sphere": 6, "angle": 60, "counts": "enemy", "needsSight": true,
            "do": [{ "strike": { "harm": [{ "kind": "fire", "least": 20 }] } }] } }
```

- Around the user it opens toward the target or the point, and at the user themselves to where they look. Around the target, or in `onHit`, it goes on in the same direction.
- Somebody counts if the middle of their body is within the angle.

### A lane

A box that begins at the middle of the area and goes on where a cone would open to, as with `"around": "user", "length": 10, "width": 1`. It tilts toward a target that is higher or lower. Whoever touches it with any part of their body counts, also beside the user where it begins. It goes through walls, unless it has `needsSight`.

## chain

The target has the first turn, then somebody near them, and so on. See [how to](how-to-abilities.md#an-effect-that-goes-on-to-the-next).

```json
{ "chain": { "most": 4, "within": 6, "counts": "enemy",
             "do": [{ "strike": { "harm": [{ "kind": "lightning", "least": "40 * (1 - 0.2 * (turn - 1))" }] } }] } }
```

| Field | Type | Default | Meaning |
|---|---|---|---|
| `most` | formula | required | How many turns in all, from 1 to 32. |
| `within` | formula | required | How many metres away the next one may be. |
| `counts` | one or list of kinds | required | Who can be next. The user only with a kind such as `self`. |
| `when` | condition | none | What else has to hold for the next one, who is the `target` in it. |
| `needsSight` | flag | false | Nothing that stops shots may be on the way. |
| `from` | `last`, `first` | `last` | Around whom the next one is looked for. |
| `nearestTo` | `last`, `first` | `last` | To whom the next one is the nearest. |
| `prefers` | object: name to formula | the nearest | The highest sum goes first, as in `{ "wounded": "1 - target.life_share" }`. It can read `random`, a number from 0 to 1 that is drawn for each. |
| `again` | flag | false | Whether somebody can have several turns, but not two in a row. |
| `seconds` | formula | 0.2 | The time from one turn to the next. |
| `speed` | number | none | In place of `seconds`: metres per second. |
| `do` | list of effects | required | What happens to each. |

- Formulas in it can read `turn`, which is 1 for the first.
- Without `when`, somebody who lacks nothing counts too.
- Whoever dies on the way gets nothing, but the turn is used up. It goes on from where they were.
- It ends when nobody can be next. For a point, or a shot that struck nobody, it does nothing.
- If the user dies, the turn that is on its way is the last. So on `dies` it has one turn.
- It is not in an `area` or another `chain`, and nothing is shot in it.

## delayed

Its effects come some time later, whatever the user does meanwhile. See [how to](how-to-abilities.md#an-effect-that-comes-later).

```json
{ "delayed": { "every": 0.5, "times": 20, "do": [{ "strike": { "harm": [{ "kind": "shadow", "least": 3 }] } }] } }
```

| Field | Type | Default | Meaning |
|---|---|---|---|
| `after` | formula, seconds | `every`, or the `seconds` of the sign | The time until it comes first. |
| `every` | formula, seconds | none | The time from one to the next. Goes with `times`. |
| `times` | formula | 1 | How many times, up to 1000, or 32 if something in it reads `turn`. |
| `until` | one or list | none | What ends the rest: `user`, `target` when they die or are gone, `user` also while away, `action` with the use, which needs `lasts`. |
| `scatter` | formula, metres | none | Each time at a random place this far around the target or the point. |
| `telegraph` | object | none | [A sign](#signs-of-what-comes) that shows where. |
| `do` | list of effects | required | What happens each time. It can read `turn`. |

- The four formulas read the `user`, the `target` and the [`point`](#the-point-in-formulas), once as it begins.
- It happens where the target is by then. While they are dead or away, what needs them is left out, and the rest happens where they were. If all of `do` but a `shoot` needs them, it ends for good.
- Without `until` the death of the user ends nothing but a `shoot`.
- With `action`, what would come after `lasts` or after the use is broken off does not come.
- A cone or a lane in it, around the target or the point, opens in the direction from where the user was as it began.
- A `shoot` in it leaves from where the user is by then, also at somebody who has hidden meanwhile. It stands only in `do`, not in `onHit`.
- All times are one use, which is paid for once.
- In an `area` one begins for each whom that reaches, and goes on with them. Whoever comes into the area later gets none.
- It is not in a `chain` or another `delayed`. `action` is not for `onHit` or an `area` with `speed`.

### Signs of what comes

A `telegraph` creates a sign some time before, so that whoever sees it can go away. See [a barrage of meteors](how-to-abilities.md#a-barrage-of-meteors-with-signs-on-the-ground).

```json
{ "delayed": { "every": 0.25, "times": 12, "scatter": 5, "telegraph": { "create": "red_circle", "seconds": 1.5 },
  "do": [{ "shoot": { "what": "meteor", "from": "above", "height": 12 } }] } }
```

| Field | Type | Default | Meaning |
|---|---|---|---|
| `create` | entity id | required | The sign, an entity with a `volume` and no body. |
| `seconds` | number above 0 | required | How long it stands before. A shorter `after` is made as long. |

- With `scatter` or a `telegraph` it happens at a place, so `do` holds an `area` or a `shoot` and nothing that needs the `target`. An `area` in it is not `around` the `user`.
- The place follows the target until the sign appears, and stays then. Without a `telegraph` the place of `scatter` is drawn as it happens.
- A place of `scatter` is behind no wall, and on ground where somebody can stand.
- Give the sign the size of what comes. A `sphere` of 1.5 needs a `size` of `[3, 3, 3]`.
- A shot from above comes down as the sign ends. If it flies for longer than `seconds`, the sign stands for as long. Any other shot leaves as the sign ends.
- `user` in `until` takes the signs away too. Without it an `area` and its signs go on after the death of the user, but signs of nothing but a `shoot` go at once.
- The time of a sign goes on while the party is far from it. If it is still away as its time ends, nothing comes of it.

## harms

Harm over time that is no blow, such as a bleeding for a third of a blow:

```json
{ "id": "deep_cuts", "on": "strikes", "targets": "enemy", "range": { "most": 3 },
  "do": [{ "harms": { "kind": "blood", "amount": "harm.done / 3" }, "to": "target", "over": 6 }] }
```

| Field | Type | Default | Meaning |
|---|---|---|---|
| `kind` | id | none | The [kind of harm](harm.md). |
| `amount` | formula | required | How much in all, before resistance. |
| `stack` | text | the kind, or `ore:harm-over-time` | Harm with the same name meets as [`again`](abilities.md#effects) says. |

- It comes in [beats](#beats). The sum is worked out once, and the target resists each beat with what they have then.
- Only `harmed` and `kills` answer it, so it starts no second bleeding.
- With `renews` a wound of another size begins the beats anew, so somebody wounded more often than once in `every` loses nothing until that stops. With `beatsAtStart` each wound brings its first beat.
- It meets a rule `ore:harm-over-time` with the same `stack`. In an `area` the share of `atEdge` counts.

## gives

Gives [amounts](amounts.md), or takes them if below 0. With `life` it heals.

```json
{ "gives": { "life": 40 }, "to": "user", "over": 12, "again": "joins" }
```

- With `over` it comes in [beats](#beats), and ends when they die.
- Of two such potions, `adds` heals twice as fast. `extends` adds up what is left and the times. `joins` goes on at the pace of the new one, so two last twice as long.
- With `extends` and `joins` the beat begins anew, so somebody who gets such gifts more often than once in `every` gets nothing until they stop. With `beatsAtStart` each gift brings its first beat.
- `life` below 0 does nothing, and neither does a sum of 0 or below with `over`.
- It does not meet a rule `ore:heal-over-time` that content attaches.
- If only a share is taken of an item [by amount](item-use.md#by-amount), it lasts that share of `over`.
- `user.life_coming == 0` in the `needs` keeps somebody from drinking twice.

## Beats

What comes over time, by `harms` or `gives` with `over`, comes in beats:

```json
{ "gives": { "life": 40 }, "to": "user", "over": 4, "every": 0.5, "beatsAtStart": true }
```

- Here 8 beats of 5 come, the first at once and the last after 3.5 seconds. Without `beatsAtStart` the first comes after half a second and the last after 4.
- The sum is the same with any `every`. A whole number of beats fills `over`, so the time between two is a little longer or shorter than `every` if that does not fit.
- An `every` above a fixed `over` is refused. If a formula or a share of an item makes `over` shorter than `every`, all comes in one beat.
- There is at most one beat in each step of the world.

## Commands

An effect can be any [command](commands.md), as in `{ "command": "put", "who": "user", "at": "point" }`. Nothing waits for its end. An ability can name more than other content:

| Name | What it is |
|---|---|
| `point` | Where the ability was aimed, or where its shot ended. |
| `middle` | The middle of the `area` that the command stands in. Not elsewhere. |
| `held` | Whom the user has [lifted](movement.md#orelift) last. Without anybody the ability is refused. If they are let go later, the command is left out. No formula can read them. See [telekinesis](how-to-abilities.md#telekinesis). |

In an `area`, [`push` and `pull`](command-list.md#push-and-pull) are weaker at the edge, as `atEdge` says.

In `onHit` a formula of a command that does not read the `target` is worked out when the shot leaves. A command that names the `user` is left out if they are gone.

## The point in formulas

`distance(user, point)` measures how far away the ability is aimed, also at the ground. A flask that bursts when it would arrive has `"after": "distance(user, point) / 12"` in a `delayed`. The numbers, `when` and `chance` of an effect can read it, but not what reads only the `user`, such as the size of an area. In `onHit` and in a `delayed` it is the place where that happens.
