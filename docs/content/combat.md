# Combat

What happens between a blow and the life that it costs. [Abilities](abilities.md) make the blows, [items](items.md#the-numbers-of-a-weapon) have the numbers of the weapons, and [kinds of harm](harm.md) say what is resisted.

## The way of a blow

[`ore:invulnerable`](harm.md#the-rule-oreinvulnerable) refuses a blow before all steps, so no reaction answers it.

| Step | What counts |
|---|---|
| 1. It leaves the source | The numbers of the weapon, with what [`ore:weapon-harm`](items.md#the-rule-oreweapon-harm) adds, or of the [strike](ability-effects.md#strike), and what the source has in `dealt` of the [kind](harm.md). A shot keeps these. |
| 2. It arrives | [`ore:harm-bonus`](harm.md#the-rule-oreharm-bonus), such as from behind. |
| 3. Does it hit? | `hitChance` |
| 4. Is it avoided? | [`avoidance`](#avoidance), in its order. The first that holds ends the search. |
| 5. Is it critical? | `criticalChance` |
| 6. How much | A number between `least` and `most` for each part, times `criticalFactor` if critical, times `kept` if avoided. |
| 7. Resistance | `resisted` of the kind and its families, with the [limits](#limits-of-resistance). |
| 8. Mitigation | [`mitigation`](#mitigation), in its order, such as armour. |
| 9. Rules of the target | [`ore:absorbs`](harm.md#the-rule-oreabsorbs) and [`ore:shares-harm`](harm.md#the-rule-oreshares-harm). |

[Harm without a blow](harm.md#harm-without-a-blow), such as poison, has only `dealt` and the steps 7 and 9.

## combat/blows.json

One object for the whole game, as in the [example](#a-guard-a-duelist-and-an-archer). Without the file a blow hits or misses, and only resistance lowers it.

| Field | Type | Default | Meaning |
|---|---|---|---|
| `avoidance` | list | none | The ways to avoid a blow that would hit. |
| `mitigation` | list | none | What lowers a blow after resistance. |
| `mostResisted` | number | none | The most share of any kind that is resisted. |
| `leastResisted` | number | none | The least share. With 0, nothing makes harm grow. |

The formulas read the `source` and the `target`, always with the role, and `behind`, `bearing`, `height` and `distance`. For a shot these count from where it left. A formula that names a `source` who is gone gives 0.

### Avoidance

| Field | Type | Default | Meaning |
|---|---|---|---|
| `kind` | id | required | Its name, such as `dodge`. |
| `chance` | formula | 0 | How likely it is, from 0 to 1. |
| `end` | `dodged`, `blocked`, `missed` | `dodged` | How the blow ends. |
| `kept` | number | 0 | The share that still lands, from 0 to below 1. |
| `marks` | list of ids | all blows | Only blows of abilities with one of these `marks`. |
| `exceptMarks` | list of ids | none | No blows of abilities with one of these. |

- A shot counts with the ability that shot it. The blow of a trap or a rule has no marks.
- A blow that keeps a share can be critical, and reactions answer it. One that keeps nothing is answered only by a reaction whose [`hits.ends`](ability-reactions.md#reactions) names its end.

### Mitigation

| `kind` | Field | Type | Default | Meaning |
|---|---|---|---|---|
| `armour` | `base` | formula | 0 | The armour. |
| | `mode` | `subtract`, `ratio` | `subtract` | `subtract` takes `base` off the sum of the parts. `ratio` leaves the share sum / (sum + `base`), so 60 halves a blow of 60. |
| | `kinds` | list of harm kinds | all | The kinds that it lowers, with those that belong to them. |
| `share` | `kept` | formula | required | The share of the harm that is left, as in `100 / (100 + target.armour)`. |
| | `least` | number | 0 | The least share that is left, from 0 to 1. |
| | `leastAmount` | formula | none | The least harm that is left, as an amount before resistance. |
| | `kinds` | list of harm kinds | all | As for `armour`. |
| `threshold` | `least` | formula | 0 | A blow that does less than this in all does nothing. |

- A `kept` above 1 makes the harm grow, as a resistance below 0 does. Write `min(1, ...)` where it must not.
- A `kept` that names a `source` who is gone leaves all of the harm.
- `leastAmount` raises a blow that was smaller. With `"kept": 0.1, "leastAmount": 2` a blow of 50 does 5, and one of 10 or of 1 does 2. A blow of 0 stays 0.
- It is compared with the harm before resistance, and resistance comes after it: whoever resists half takes 1 of these 2. What the other steps of `mitigation` take away comes off it too, wherever they stand.
- It counts for all parts of the `kinds` together, and each keeps its proportion: with a `leastAmount` of 4, 6 fire and 2 ice become 3 and 1.

### Limits of resistance

What rules add to the share of a [harm kind](harm.md#fields) counts first, then its `most` and `least`, then `mostResisted` and `leastResisted`. If `least` is above `most`, `least` wins.

## combat/falls.json

What a [fall](movement.md#falls) does to whoever fell, and an impact to both who collide. Without the file a fall does no harm.

`combat/falls.json`

```json
{ "amount": "fall_height > 3 ? (fall_height - 3) * 8 : 0", "kind": "blunt" }
```

| Field | Type | Default | Meaning |
|---|---|---|---|
| `amount` | formula | required | How much harm. 0 or less is none. |
| `kind` | id | none | The [kind of harm](harm.md). |
| `impact` | formula | none | The harm when somebody is [thrown from the air](movement.md#throws-from-the-air) against another, for each of the two. |
| `countsJumps` | flag | false | Whether a jump of one's own does harm too. |

- `amount` reads `fall_height` in metres, `fall_speed` in metres per second and whoever fell, without a role. From rest, `fall_speed` is 7.7 after 3 m and 9.9 after 5 m.
- `impact` reads `impact_speed`, whoever is harmed without a role, and the one they hit as `other`, as in `impact_speed * other.weight / 10`. Friends are struck too.
- The engine has no name that tells friends apart. To spare them, the game has to add one.
- Whoever is slammed, or thrown from the air for longer than they would fall, comes down faster than by a plain fall.
- It is harm without a blow, so armour does not lower it.
- Whoever caused the fall, such as by a push, counts as the killer.

## `ore:hold`

The rule `ore:hold` holds its owner in a condition of the game, such as stunned, as `stagger` does in the [example](#a-guard-a-duelist-and-an-archer). The names of the conditions come from the game.

| Field | Type | Default | Meaning |
|---|---|---|---|
| `condition` | text | required | The condition. |
| `seconds` | number above 0 | until something ends it | How long. Leave it out in a [status](statuses.md), whose time counts. |

What somebody wanted to do goes on afterwards. A resistance of the target is drawn once, before the hold begins.

## A guard, a duelist and an archer

The guard blocks half of a blow with the shield, but not from behind. The duelist strikes with both blades, and harder from behind. A hit of the archer stuns one in four.

`combat/blows.json`

```json
{ "avoidance": [{ "kind": "dodge", "chance": "target.dodge" },
                { "kind": "block", "end": "blocked", "kept": 0.5, "chance": "behind ? 0 : (target.has_stance(guard) ? target.block : 0)" }],
  "mitigation": [{ "kind": "armour", "base": "target.armour", "kinds": ["physical"] }, { "kind": "threshold", "least": 1 }],
  "mostResisted": 0.75 }
```

`items/hands.json`

```json
{ "hands": "hand", "grips": ["blade", "shield", "bow"], "strikes": ["blade", "bow"], "fallback": "single",
  "stances": [{ "off": "shield", "stance": "guard" }, { "main": "blade", "off": "blade", "stance": "dual" }] }
```

`equipment/human.json`

```json
[{ "id": "human", "slots": { "main_hand": "hand", "off_hand": "hand", "other_main": "hand", "other_off": "hand", "ring": "finger" },
   "sets": [["main_hand", "off_hand"], ["other_main", "other_off"]] }]
```

`attributes/combat.json`

```json
[{ "id": "level", "is": 1, "grows": { "experience": [0, 100, 300] } },
 { "id": "max_life", "is": 100 }, { "id": "strength", "is": 10 }, { "id": "armour", "is": 0 }, { "id": "dodge", "is": 0.05 }, { "id": "block", "is": 0 },
 { "id": "slashing_resistance", "is": 0 }]
```

`harm/kinds.json`

```json
[{ "id": "physical" },
 { "id": "slashing", "of": "physical", "resisted": "slashing_resistance", "least": 0 },
 { "id": "piercing", "of": "physical" }]
```

`entities/fighters.json`

```json
[{ "id": "fighter", "body": { "radius": 0.4, "height": 1.8 }, "amounts": ["life"], "equipment": "human" },
 { "id": "guard", "inherits": "fighter", "attributes": { "armour": 3 },
   "holds": [{ "item": "sword", "worn": true }, { "item": "shield", "worn": true }] },
 { "id": "duelist", "inherits": "fighter",
   "holds": [{ "item": "sword", "worn": true }, { "item": "dagger", "worn": true }, { "item": "knave_ring", "worn": true }] },
 { "id": "archer", "inherits": "fighter", "holds": [{ "item": "bow", "worn": true }] },
 { "id": "sword", "isItem": true, "marks": ["blade"], "takes": { "hand": 1 },
   "weapon": { "harm": [{ "kind": "slashing", "least": "4 + 0.5 * strength", "most": "8 + 0.5 * strength" }], "criticalChance": 0.05, "numbers": { "range": 2 } } },
 { "id": "dagger", "isItem": true, "marks": ["blade"], "takes": { "hand": 1 },
   "weapon": { "harm": [{ "kind": "piercing", "least": 3, "most": 6 }], "criticalChance": 0.2, "numbers": { "range": 1.4 } } },
 { "id": "bow", "isItem": true, "marks": ["bow"], "takes": { "hand": 2 },
   "weapon": { "harm": [{ "kind": "piercing", "least": 5, "most": 9 }], "numbers": { "range": 15 } } },
 { "id": "shield", "isItem": true, "marks": ["shield"], "takes": { "off_hand": 1 },
   "rules": { "blocks": { "rule": "attributes:change", "of": "block", "add": 0.4 } } },
 { "id": "knave_ring", "isItem": true, "takes": { "finger": 1 },
   "rules": { "backstab": { "rule": "ore:harm-bonus", "share": 0.5, "when": "behind" } } },
 { "id": "arrow", "projectile": { "speed": 20, "seconds": 2, "radius": 0.05 } }]
```

`abilities/combat.json`

```json
[{ "id": "slash", "targets": "enemy", "range": { "most": "user.weapon(range)" }, "takesPlace": true,
   "windUp": 0.3, "recovery": "user.has_stance(dual) ? 0.3 : 0.6", "do": [{ "strike": { "weapons": "all" } }] },
 { "id": "shoot", "targets": "enemy", "range": { "most": "user.weapon(range)" }, "needsSight": true, "windUp": 0.8,
   "do": [{ "shoot": { "what": "arrow" } }], "onHit": [{ "strike": {} }] },
 { "id": "stagger", "on": "strikes", "hits": { "reach": "ranged" }, "chance": 0.25, "targets": "enemy", "range": { "most": 15 },
   "do": [{ "attach": { "rule": "ore:hold", "condition": "stunned", "seconds": 1 }, "to": "target" }] }]
```
