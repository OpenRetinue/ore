# Reactions of abilities

An [ability](abilities.md) with `on` answers what happens to its user. Nobody can order it.

```json
{ "id": "riposte", "on": "struck", "hits": { "reach": "melee", "ends": ["blocked"] }, "targets": "enemy", "range": { "most": 3 },
  "do": [{ "strike": { "harm": [{ "kind": "steel", "least": "5 + (harm.done + harm.kept_off) / 10" }] } }] }
```

A shield that strikes back whenever it blocks.

## Reactions

| `on` | When | The target |
|---|---|---|
| `struck` | A blow has hit the user. | Whoever struck. |
| `harmed` | The user has lost life, by a blow or otherwise. | Whoever did it, if anybody. |
| `strikes` | A blow of the user has hit. | Whoever was struck. |
| `kills` | Somebody has died by the user. | Whoever died. |
| `dies` | The user has [died](#deaths). | Whoever caused it, if anybody. |
| `emptied`, `filled` | An [amount](#amounts-that-run-out-or-fill-up) of the user has run out or is full. | Whoever did it, if anybody. |

`hits` says which blows `struck` and `strikes` mean:

| Field | Type | Default | Meaning |
|---|---|---|---|
| `reach` | `melee`, `ranged`, `both` | `both` | Blows in hand, shots, or both. |
| `ends` | list | every blow that lands | How it ended: `hit`, `dodged`, `blocked`, `missed`. One that is named counts also if nothing of it lands. |
| `onlyCritical` | flag | false | Only critical blows. |
| `onlyIfSurvived` | flag | true | Not for a blow that kills. Without `hits` such a blow is answered too. |
| `marks`, `exceptMarks` | lists of ids | all blows | Only, or not, blows of abilities with one of these `marks`, as for [avoidance](combat.md#avoidance). |

- `hits` does not count for `harmed` and `kills` in the same `on`. An ability on `strikes` and `kills` with `ranged` also answers a kill by hand.
- `targets` can also be `point`, for the place of the other, or `self`.
- Needs, costs, cooldown and range are checked, and then `chance` is rolled. If anything fails, nothing happens.
- An ability that the user knows twice, such as from two items, reacts once. A blow with several weapons or on several targets is answered for each.
- No reaction answers a reaction, except `dies`, `emptied` and `filled`. A poison that a reaction attaches is answered like any other harm.
- The command `harm` is no blow, so it never starts `struck` or `strikes`.
- Without times it takes effect at once, also from somebody who is held. With times it is left out while the user is using an ability.
- Whoever is held makes no reaction with times, unless what holds them also gave them the ability, such as a scene.
- `runsIn` and `isToggle` are refused. `takesPlace`, `standsStill`, `attackWeight`, `repeats` and `ai` mean nothing.
- A shot carries a plain reaction to `strikes`, one without times, cooldown, costs, `takes`, `spends`, `needs` and `leaves`, and not for `self`, `point` or `dead`. It works at any range, also if the user is gone. Any other comes from the user and needs its range.

### The harm that it answers

All but `dies`, `emptied` and `filled` can read these in `do`, `onHit`, `needs` and `chance`:

| Name | Meaning |
|---|---|
| `harm.done` | The harm after armour and resistance, with what was absorbed and what went beyond the life that was left. |
| `harm.life_lost` | The life that was lost by it. |
| `harm.kept_off` | What a blow of which nothing landed would have done. Otherwise 0. |
| `harm.critical` | By what a critical blow was multiplied, such as 2. Otherwise 1. |
| `harm.weapon(name)` | [A number of the weapon](items.md#the-numbers-of-a-weapon) that struck, as it was at the blow or as the shot left. 0 for a weapon without it, and for harm that no weapon did, such as by a `strike` with `harm` of its own. |

- `{ "gives": { "life": "harm.life_lost * 0.05" }, "to": "user" }` on `strikes` heals by a share of the blow.
- `(harm.done + harm.kept_off) / harm.critical` is the blow without its luck.
- A formula with one of them is worked out where the effect happens, for a shot at the hit. If it reads the `user` too and they are gone, that effect is left out.
- Sizes of areas, counts and times cannot read them, and neither can a rule in `attach`. For a bleeding use [`harms`](ability-effects.md#harms).

### Amounts that run out or fill up

`of` names the [amount](amounts.md) that `emptied` and `filled` are about:

```json
{ "id": "outburst", "on": "filled", "of": "fury", "targets": "self", "spends": "fury",
  "do": [{ "area": { "sphere": 4, "counts": "enemy", "do": [{ "strike": { "harm": [{ "kind": "fire", "least": 20 }] } }] } }] }
```

- It comes once, as the amount reaches 0 or its maximum, and again only after it has left it. Nothing comes for an amount that somebody begins with, or after loading.
- The target is whoever took or gave the last of it. That is the user if they paid an ability with it or an ability of theirs did it, and nobody if it came back or faded by itself.
- If it runs out and is filled again within one step, both come.
- A maximum that falls to 0 empties the amount. One that falls to what is there does not fill it, and one that rises does nothing.
- Whoever is dead or away does not answer, and not later either.
- It is about an amount of the user, not of their group. `life` is refused, since `harmed` and `dies` are there for it.
- `emptied` and `filled` in one `on` are about the same amount. With another event beside them nothing can read the [harm](#the-harm-that-it-answers).
- An ability that fills on `emptied` and one that empties on `filled` would go on without an end, so the engine breaks them off with an error. Give one a `cooldown`.
- See [a guard that breaks](how-to-abilities.md#a-guard-that-breaks).

### Deaths

An ability on `dies` happens where its user died, one step later:

```json
{ "id": "burst", "on": "dies", "source": "killer", "targets": "self",
  "do": [{ "area": { "sphere": 3, "counts": "anybody", "atEdge": 0.5, "do": [{ "strike": { "harm": [{ "kind": "fire", "least": 30 }] } }] } }] }
```

- `self` is the place of the death. Another kind is whoever caused it, if they fit and are in range.
- The numbers are those of the moment of the death. It goes on if the body and the killer are gone.
- It comes again if the user is raised and dies again. Whoever is removed without dying does nothing, and neither does whoever dies while they are away.
- Neither thorns nor `kills` answer its blows.
- With `"source": "killer"` the blows count for whoever caused the death.
- Formulas and who is an `enemy` go by the user, also with `killer`. If nobody caused the death, the blows still land.
- For a user who is removed as they die, such as a keg, nobody is an `enemy`. Count `anybody`, or let the body lie for a moment.
- For a mark that bursts when its bearer dies, let a [status](statuses.md) give the ability, with [`"source": "maker"`](abilities.md#whose-deed-it-is).
- `dies` stands alone in `on`. It goes without `point`, `dead`, times, costs, `takes`, `spends`, `cooldown`, `needs`, `leaves` and `shoot`.
