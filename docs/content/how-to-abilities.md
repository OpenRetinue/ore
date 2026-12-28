# Attacks and spells

How do I make spells, throws and combos? The examples use the hero and the wolf of [How do I ...](how-to.md#what-the-examples-share).

## A spell that slows time

`amounts/time.json`

```json
[{ "id": "mana", "most": 100, "regains": 5 }]
```

`entities/time.json`

```json
[{ "id": "mage", "inherits": "hero", "amounts": ["life", "mana"] }]
```

`statuses/time.json`

```json
[{ "id": "slowed_time", "seconds": 4, "gives": { "time": { "rule": "ore:slow-time", "scale": 0.25 } } },
 { "id": "held_time", "gives": { "time": { "rule": "ore:slow-time", "scale": 0.25, "costs": { "mana": 20 }, "needs": { "mana": 30 } } } }]
```

`abilities/time.json`

```json
[{ "id": "slow_time", "targets": "self", "costs": { "mana": 40 }, "cooldown": { "seconds": 30 },
   "do": [{ "attach": { "rule": "statuses:active", "status": "slowed_time" }, "to": "user" }] },
 { "id": "hold_time", "targets": "self",
   "do": [{ "attach": { "rule": "statuses:active", "status": "held_time" }, "to": "user" }] }]
```

- `slow_time` is paid once and lasts 4 seconds of the world, which are 16 for the player. `hold_time` lasts until the mana is gone or `end_status` ends it.
- Both end when the mage dies, but a stun ends neither.
- Everything is slowed alike, the mage too. To slow only the enemies, change their speed by a status. See [`ore:slow-time`](slow-time.md).

## A totem that heals those around it

`abilities/totem.json`

```json
[{ "id": "healing_totem", "targets": "point", "range": { "most": 6 }, "cooldown": { "seconds": 30 },
   "leaves": { "create": "totem", "until": "user", "seconds": 15, "limit": 1, "atLimit": "replacesOldest" } },
 { "id": "totem_heals", "targets": "self", "recovery": 1, "repeats": true, "ai": { "if": "user.life_share > 0" },
   "do": [{ "area": { "sphere": 8, "counts": "friend", "do": [{ "gives": { "life": 5 }, "to": "target" }] } }] }]
```

`entities/totem.json`

```json
[{ "id": "totem", "body": { "radius": 0.3, "height": 1.6 }, "amounts": ["life"], "attributes": { "max_life": 40 }, "death": { "kind": "remove" },
   "rules": { "known": { "rule": "abilities:known", "abilities": ["totem_heals"] },
              "brain": { "rule": "ai:brain", "period": 0.25, "choices": [{ "choice": "ai:abilities" }] } } }]
```

- It has a body, so it can be destroyed. Its brain uses the one ability that it knows. Without `ai.if` it would heal only while it knows an enemy.
- The formulas of `totem_heals` read the totem, and not whoever put it up.
- For an aura that cannot be destroyed, use a volume without a brain, see [auras](statuses.md#an-aura).

## A poison

`abilities/poison.json`

```json
[{ "id": "poison_sting", "targets": "enemy", "range": { "most": 1.5 },
   "do": [{ "attach": { "rule": "ore:harm-over-time", "kind": "poison", "amount": 2, "seconds": 6 }, "to": "target" }] }]
```

- It harms by 2 each second. A second sting renews it. With `"again": "adds"` both go on.
- A kill counts for whoever stung, also when they have walked away.
- For a disease that goes over to others, let a status give `abilities:known` with an ability on `harmed`, whose `area` attaches the same status.
- A poison that also slows, has a name on the screen or is ended by an antidote is a [status](statuses.md#a-venom-of-which-the-stronger-one-stays).
- A wound that bleeds for a share of the blow is an effect [`harms`](ability-effects.md#harms), and what heals over time an effect [`gives`](ability-effects.md#gives) with `over`.

## An effect that goes on to the next

`abilities/chains.json`

```json
[{ "id": "passing_heal", "targets": ["friend", "self"], "range": { "most": 20 },
   "ai": { "if": "target.life_share < 0.7", "weight": "1 - target.life_share" },
   "do": [{ "chain": { "most": 4, "within": 6, "counts": ["friend", "self"],
                       "do": [{ "gives": { "life": "20 - 4 * (turn - 1)" }, "to": "target" }] } }] },
 { "id": "leaping_spark", "targets": "enemy", "range": { "most": 20 },
   "do": [{ "chain": { "most": 3, "within": 5, "counts": "enemy", "needsSight": true,
                       "do": [{ "strike": { "harm": [{ "kind": "lightning", "least": 15 }] } }] } }] }]
```

- Each has one turn, the nearest to the last one first. `turn` is 1 for the target, so the second one is healed by 16.
- For lightning that gets weaker, write `"least": "15 * 0.8 ** (turn - 1)"`.
- By its `ai` a brain heals whoever has the least life, and only below 70%. See [chain](ability-effects.md#chain).
- Without the `ai` a healer would heal themselves each time, also unhurt, as long as they know an enemy. To heal only whoever lacks something, add `"when": "target.life_share < 1"` to the `chain`.

## A combo of two characters

A mage freezes an enemy, and the heavy blow of a fighter shatters them, with splinters for those around.

`statuses/combo.json`

```json
[{ "id": "frozen", "seconds": 6, "again": "restartsTime",
   "gives": { "held": { "rule": "ore:hold", "condition": "stunned" } } }]
```

`abilities/combo.json`

```json
[{ "id": "deep_freeze", "marks": ["spell"], "targets": "enemy", "range": { "most": 12 }, "windUp": 1,
   "ai": { "if": "not target.has_status(frozen)" },
   "do": [{ "attach": { "rule": "statuses:active", "status": "frozen" }, "to": "target" }] },
 { "id": "crushing_blow", "marks": ["heavy"], "targets": "enemy", "range": { "most": 1 }, "windUp": 0.7, "recovery": 0.5,
   "ai": { "weight": "target.has_status(frozen) ? 5 : 1" },
   "do": [{ "when": "not target.has_status(frozen)", "strike": { "harm": [{ "kind": "blunt", "least": 10 }] } },
          { "when": "target.has_status(frozen)",
            "area": { "sphere": 3, "counts": "enemy",
              "do": [{ "when": "not target.has_status(frozen)", "strike": { "harm": [{ "kind": "cold", "least": 15 }] } }] } },
          { "when": "target.has_status(frozen)", "strike": { "harm": [{ "kind": "blunt", "least": 10 }, { "kind": "cold", "least": 40 }] } },
          { "command": "end_status", "who": "target", "status": "frozen" }] }]
```

- The splinters come before the blow, since a status ends when its owner dies.
- `end_status` uses it up, so a second heavy blow is a plain one.
- In the `area` the `target` is whoever is reached, so its condition spares the one in the middle and others who are frozen.
- With the `weight` a brain takes a frozen target first. With `? 5 : 0` it keeps the blow for them.

## A guard that breaks

A strong enemy has a guard beside their life. Heavy blows wear it down, and when it is gone the enemy staggers.

`amounts/guard.json`

```json
[{ "id": "guard", "most": 100, "regains": 5, "pause": 3 }]
```

`statuses/guard.json`

```json
[{ "id": "staggered", "seconds": 4,
   "gives": { "held": { "rule": "ore:hold", "condition": "stunned" } } },
 { "id": "steady", "seconds": 6 }]
```

`abilities/guard.json`

```json
[{ "id": "hammer_blow", "marks": ["heavy"], "targets": "enemy", "range": { "most": 1 }, "windUp": 0.9, "recovery": 0.6,
   "do": [{ "strike": { "harm": [{ "kind": "blunt", "least": 12 }], "criticalChance": "target.has_status(staggered) ? 1 : 0" } }] },
 { "id": "slash", "targets": "enemy", "range": { "most": 1 }, "windUp": 0.3, "recovery": 0.3,
   "do": [{ "strike": { "harm": [{ "kind": "steel", "least": 6 }], "criticalChance": "target.has_status(staggered) ? 1 : 0" } }] },
 { "id": "guard_wears", "on": "struck", "hits": { "marks": ["heavy"], "ends": ["hit"] }, "targets": "self",
   "needs": [{ "if": "not user.has_status(steady)", "reason": "guard:steady" }],
   "do": [{ "gives": { "guard": -30 }, "to": "user" }] },
 { "id": "guard_breaks", "on": "emptied", "of": "guard", "targets": "self",
   "do": [{ "attach": { "rule": "statuses:active", "status": "staggered" }, "to": "user" },
          { "attach": { "rule": "statuses:active", "status": "steady" }, "to": "user" },
          { "delayed": { "after": 4, "until": "user", "do": [{ "command": "fill", "who": "user", "amount": "guard" }] } }] }]
```

`entities/guard.json`

```json
[{ "id": "ogre", "inherits": "actor", "attributes": { "max_life": 300 }, "amounts": ["life", "guard"],
   "rules": { "guard": { "rule": "abilities:known", "abilities": ["guard_wears", "guard_breaks"] } } }]
```

- The fourth blow of the hammer breaks the guard. For 4 seconds the ogre can do nothing and every blow is critical. Then the guard is whole again.
- `steady` lasts 2 seconds longer than `staggered`, and the guard takes nothing meanwhile. Without it a party could keep the ogre down for good.
- The ogre answers the blow, so all heavy weapons need only the mark, and enemies without a guard need nothing. A blow that misses, is dodged or is blocked wears nothing, by `ends`.
- For a shield that costs guard, add an ability on `struck` with `"hits": { "ends": ["blocked"] }` that gives `"guard": "0 - harm.kept_off"`. It counts blows of which the block keeps off everything.
- A `strike` without `harm` has the `criticalChance` of the weapon, which cannot read the target. Give whoever strikes an [`ore:harm-bonus`](harm.md#the-rule-oreharm-bonus) with `"when": "target.has_status(staggered)"` instead.
- Rage that bursts when it is full is the same with `filled`. See [amounts that run out or fill up](ability-reactions.md#amounts-that-run-out-or-fill-up).

## An effect that comes later

`abilities/later.json`

```json
[{ "id": "doom", "targets": "enemy", "range": { "most": 15 },
   "do": [{ "delayed": { "after": 3, "until": "user", "do": [{ "strike": { "harm": [{ "kind": "shadow", "least": 60 }] } }] } }] },
 { "id": "storm", "targets": "point", "range": { "most": 20 },
   "do": [{ "delayed": { "every": 0.5, "times": 8, "do": [{ "area": { "sphere": 4, "counts": "enemy",
                         "do": [{ "strike": { "harm": [{ "kind": "lightning", "least": 10 }] } }] } }] } }] }]
```

- The user can do something else meanwhile. With `"until": "user"` their death ends what is still to come.
- For a storm that needs the user to stand still, add `"until": "action"`, and `"lasts": 4` to the ability. See [delayed](ability-effects.md#delayed).

## A barrage of meteors, with signs on the ground

`abilities/barrage.json`

```json
[{ "id": "barrage", "targets": "point", "range": { "most": 20 }, "windUp": 0.5, "cooldown": { "seconds": 30 },
   "do": [{ "delayed": { "every": 0.25, "times": 12, "scatter": 5, "telegraph": { "create": "meteor_sign", "seconds": 1.5 },
     "do": [{ "shoot": { "what": "meteor", "from": "above", "height": 12 } }] } }],
   "onHit": [{ "area": { "sphere": 1.5, "counts": "enemy", "do": [{ "strike": { "harm": [{ "kind": "fire", "least": 20 }] } }] } }] },
 { "id": "slam", "targets": "enemy", "range": { "most": 4 }, "recovery": 2, "cooldown": { "seconds": 8 },
   "do": [{ "delayed": { "until": "user", "telegraph": { "create": "slam_sign", "seconds": 1.5 },
     "do": [{ "area": { "sphere": 3, "counts": "enemy", "do": [{ "strike": { "harm": [{ "kind": "blunt", "least": 50 }] } }] } }] } }] }]
```

`entities/barrage.json`

```json
[{ "id": "meteor", "projectile": { "speed": 20, "seconds": 3, "radius": 0.3 } },
 { "id": "meteor_sign", "volume": { "shape": { "kind": "cylinder", "size": [3, 1, 3], "facing": 0 }, "offset": [0, 0.5, 0] } },
 { "id": "slam_sign", "volume": { "shape": { "kind": "cylinder", "size": [6, 1, 6], "facing": 0 }, "offset": [0, 0.5, 0] } }]
```

- Each sign of the barrage stands for 1.5 seconds within 5 m of the point, and its meteor comes down as it ends.
- `slam` is the simple case: a sign under the enemy, who has 1.5 seconds to walk out.
- If the user dies, no more meteors and signs come. The blow of `slam` does not come either, by its `until`.
- The `size` of a sign is twice the `sphere` of what happens there. Nothing compares the two.
- A brain walks out of a sign with the choice [`ai:avoid-telegraphs`](ai-choices.md#aiavoid-telegraphs). See [signs of what comes](ability-effects.md#signs-of-what-comes).

## A leap that strikes where it lands

`abilities/leap.json`

```json
[{ "id": "leap_attack", "targets": "point", "range": { "least": 2, "most": 12 }, "recovery": 1, "cooldown": { "seconds": 10 },
   "do": [{ "command": "jump", "who": "user", "to": "point", "seconds": 0.7, "height": 2.5 },
          { "delayed": { "after": 0.75, "until": "user", "do": [{ "area": { "around": "user", "sphere": 3.5, "counts": "enemy",
            "do": [{ "strike": { "harm": [{ "kind": "blunt", "least": 20 }], "push": 250 } }] } }] } }] }]
```

- The ability does not wait for the landing, so the blow has a time of its own, a little after the `seconds` of the jump, and after its `windUpSeconds` if it has them.
- If the user cannot stand at the point, they do not jump, and the blow comes where they are.

## A push off a cliff

`combat/falls.json`

```json
{ "amount": "fall_height > 3 ? (fall_height - 3) * 8 : 0", "kind": "blunt" }
```

`abilities/shove.json`

```json
[{ "id": "shove", "targets": "enemy", "range": { "most": 2 }, "cooldown": { "seconds": 8 },
   "do": [{ "command": "push", "who": "target", "from": "user", "metres": 4, "fallsOverEdges": true }] },
 { "id": "whirlpool", "targets": "point", "range": { "most": 15 }, "cooldown": { "seconds": 20 },
   "do": [{ "area": { "sphere": 5, "counts": "enemy", "atEdge": 0.5,
     "do": [{ "command": "pull", "who": "target", "towards": "middle", "secondsPerMetre": 0.1, "nearEnough": 1 }] } }] }]
```

- Whoever goes over the edge falls to the ground below, and the user counts for the harm. Without `fallsOverEdges` they stop at the edge. A fall of 8 metres does 40 harm.
- To carry whoever is close along with the user, add `"nearerThan": 0.5, "along": "user"` to the `push`. See [push and pull](command-list.md#push-and-pull) and [falls](movement.md#falls).
- A `pull` without `metres` goes the whole way, here up to 1 metre before the middle, and half of the way for those at the edge.

## A lift and a slam

`combat/falls.json`

```json
{ "amount": "fall_speed > 8 ? (fall_speed - 8) * 6 : 0", "kind": "blunt" }
```

`statuses/lifted.json`

```json
[{ "id": "lifted", "seconds": 3,
   "gives": { "up": { "rule": "ore:lift", "height": 1.5 }, "held": { "rule": "ore:hold", "condition": "stunned" } } }]
```

`abilities/lift.json`

```json
[{ "id": "lift", "targets": "enemy", "range": { "most": 12 }, "cooldown": { "seconds": 15 },
   "do": [{ "command": "give_status", "who": "target", "status": "lifted" }] },
 { "id": "slam", "targets": "enemy", "range": { "most": 12 }, "cooldown": { "seconds": 5 },
   "do": [{ "command": "drop", "who": "target", "speed": 14 }, { "command": "end_status", "who": "target", "status": "lifted" }] }]
```

- At 1.5 m everybody can still strike whoever is held. Above 2 m a sword waits until they come down.
- A plain fall does nothing here, and the slam does 42 harm. The `drop` comes before `end_status`, which would let them fall without the speed.
- A [`push`](#a-push-off-a-cliff) throws them from there, also over a chasm. See [`ore:lift`](movement.md#orelift).

## Telekinesis

`combat/falls.json`

```json
{ "amount": "fall_speed > 8 ? (fall_speed - 8) * 6 : 0", "impact": "impact_speed * 2", "kind": "blunt" }
```

`entities/crate.json`

```json
[{ "id": "crate", "body": { "radius": 0.4, "height": 1 } }]
```

`abilities/telekinesis.json`

```json
[{ "id": "grip", "targets": "thing", "range": { "most": 12 }, "lasts": 10, "cooldown": { "seconds": 15 },
   "leaves": { "attach": { "rule": "ore:lift", "height": 1.5, "moveSpeed": 5, "moveRange": 12 }, "to": "target", "until": ["action", "target"] } },
 { "id": "guide", "targets": "point", "range": { "most": 20 }, "isImmediate": true,
   "do": [{ "command": "carry", "who": "held", "to": "point" }] },
 { "id": "hurl", "targets": "enemy", "range": { "most": 15 }, "isImmediate": true,
   "do": [{ "command": "pull", "who": "held", "towards": "target" }] }]
```

- `guide` moves the crate to where the player clicks, and `hurl` throws it at an enemy. It strikes the first one in its way, also a friend, and does harm by its speed.
- It falls when `lasts` is over, or when the user walks away, dies or is stunned.
- A `pull` without `metres` comes down where the target stood as it began, so whoever steps aside is missed. It takes 0.4 seconds, or as long as the fall from its height, so a far throw is faster and strikes harder.
- `guide` carries nobody over a chasm. A throw does.
- `held` is whoever the user has lifted last. `guide` and `hurl` need `isImmediate`, since `grip` is still going on.
- To throw it away from the user, use `{ "command": "push", "who": "held", "from": "user", "metres": 8 }`. See [lift and drop](command-list.md#lift-and-drop).

## A shield skill

`harm/shield.json`

```json
[{ "id": "physical", "resisted": "armour", "most": 0.9 }]
```

`abilities/shield.json`

```json
[{ "id": "raise_shield", "targets": "self", "cooldown": { "seconds": 12 },
   "leaves": { "attach": { "rule": "attributes:change", "of": "armour", "add": 0.5 }, "seconds": 4 } }]
```

- For 4 seconds the user takes half of all physical harm less. `most` keeps `armour` from reaching 1.
- For a moment in which nothing hurts, attach `{ "rule": "ore:invulnerable" }` instead.

## A shield and a spell that turn shots away

`equipment/shots.json`

```json
[{ "id": "soldier", "slots": { "main_hand": "hand", "off_hand": "hand" } }]
```

`entities/shots.json`

```json
[{ "id": "tower_shield", "isItem": true, "takes": { "off_hand": 1 }, "rules": {
   "turns": { "rule": "abilities:deflects", "to": "ground", "angle": 120, "chance": 0.5 } } },
 { "id": "shield_bearer", "inherits": "actor", "equipment": "soldier",
   "holds": [{ "item": "tower_shield", "worn": true }] }]
```

`abilities/shots.json`

```json
[{ "id": "mirror_ward", "targets": "self", "cooldown": { "seconds": 20 },
   "leaves": { "attach": { "rule": "abilities:deflects", "to": "shooter" }, "seconds": 3 } }]
```

- The shield helps whoever wears it. About every second shot from the front falls to the ground.
- Only shots of enemies are turned, unless `counts` says otherwise.
- With the spell each shot flies back to whoever shot it, for 3 seconds. With `"shots": 1` beside `"to"` the first one uses it up. See [`abilities:deflects`](ability-rules.md#abilitiesdeflects).

## A dome that keeps shots out

`entities/dome.json`

```json
[{ "id": "dome", "volume": { "shape": { "kind": "sphere", "size": [8, 8, 8], "facing": 0 } }, "rules": {
   "turns": { "rule": "abilities:deflects", "to": "bounce", "bounce": { "elasticity": 0.6 } } } }]
```

`abilities/dome.json`

```json
[{ "id": "raise_dome", "targets": "self", "windUp": 0.8, "cooldown": { "seconds": 40 },
   "leaves": { "create": "dome", "until": "user", "seconds": 10 } }]
```

- For 10 seconds shots of enemies bounce off a dome of 4 m. Whoever is in it can shoot out, and an enemy who walks in can shoot in there.
- Without `"until": "user"` it would turn the shots of friends too once its maker is gone. With `"carriedBy": "user"` it goes where the user goes.

## A ward on an ally that takes harm

`statuses/ward.json`

```json
[{ "id": "ward", "seconds": 10, "again": "renews", "values": { "amount": "20 + 5 * source.level" },
   "gives": { "shield": { "rule": "ore:absorbs", "amount": "value(amount)" } } }]
```

`abilities/ward.json`

```json
[{ "id": "ward_ally", "targets": "friend", "range": { "most": 12 }, "cooldown": { "seconds": 8 },
   "ai": { "if": "user.enemies_known > 0 and not target.has_status(ward)", "weight": "2 - target.life_share" },
   "do": [{ "attach": { "rule": "statuses:active", "status": "ward" }, "to": "target" }] }]
```

- The ally loses no life until 25 are taken, at level 1 of whoever gave it. It ends then, or after 10 seconds.
- A second ward replaces the first. With `"again": "adds"` both take harm. See [`ore:absorbs`](harm.md#the-rule-oreabsorbs).
- To keep a weak ward from replacing a strong one, use `"again": "keepsStronger"` with a `strength`. Wards with other names meet if they have the same `kind`.

## One who takes harm for the others

`statuses/devotion.json`

```json
[{ "id": "devotion", "seconds": 1, "again": "renews",
   "gives": { "shared": { "rule": "ore:shares-harm", "share": "0.2 + 0.02 * source.level" } } }]
```

`entities/devotion.json`

```json
[{ "id": "devotion_aura", "volume": { "shape": { "kind": "sphere", "size": [10, 10, 10], "facing": 0 } },
   "rules": { "devotion": { "rule": "things:affects", "every": 0.5, "counts": "friend",
     "do": [{ "attach": { "rule": "statuses:active", "status": "devotion" }, "to": "target" }] } } }]
```

`abilities/devotion.json`

```json
[{ "id": "devote", "targets": "self", "leaves": { "create": "devotion_aura", "carriedBy": "user", "isToggle": true } }]
```

- Whoever carries the aura takes a share of what harms the friends within 5 m. While they are down, the others take all of it. See [`ore:shares-harm`](harm.md#the-rule-oreshares-harm).
- Only one carrier counts at a time: the last who gave the status, also while they are down. On the carrier the rule does nothing.

## A shield bearer who steps in for an ally

`statuses/covered.json`

```json
[{ "id": "covered", "seconds": 6, "again": "renews",
   "gives": { "guard": { "rule": "abilities:guarded", "distance": 2, "angle": 180 } } }]
```

`abilities/covered.json`

```json
[{ "id": "cover", "targets": "friend", "refuses": "self", "range": { "most": 2 }, "cooldown": { "seconds": 10 },
   "ai": { "if": "target.seconds_to_shot < 1" },
   "do": [{ "attach": { "rule": "statuses:active", "status": "covered" }, "to": "target" }] }]
```

- For 6 seconds the bearer takes the shots and blows that would strike the ally, within 2 m and from where they look. An area still hurts both. See [`abilities:guarded`](ability-rules.md#abilitiesguarded).
- What turns shots away on the bearer, such as a shield, works for the shots that they take too.
- By its `ai` a brain does it when a shot is on its way to a friend.

## A knight who raises a shield in time

`attributes/knight.json`

```json
[{ "id": "block", "is": 0 }, { "id": "dodge", "is": 0.05 }]
```

`combat/blows.json`

```json
{ "avoidance": [{ "kind": "dodge", "chance": "target.dodge" },
                { "kind": "block", "end": "blocked", "kept": 0.5, "chance": "behind ? 0 : target.block" }] }
```

`abilities/knight.json`

```json
[{ "id": "slash", "targets": "enemy", "range": { "most": 1 }, "takesPlace": true, "windUp": 0.6, "recovery": 0.4, "repeats": true,
   "do": [{ "strike": { "harm": [{ "kind": "steel", "least": 8 }] } }] },
 { "id": "raise_shield", "targets": "self", "isImmediate": true, "cooldown": { "seconds": 4 }, "ai": { "if": "user.seconds_to_blow < 0.8" },
   "leaves": { "attach": { "rule": "attributes:change", "of": "block", "add": 0.6 }, "seconds": 1 } }]
```

`entities/knight.json`

```json
[{ "id": "horde_goblin", "inherits": "actor", "rules": {
   "sight": { "rule": "ai:sight", "range": 15 },
   "known": { "rule": "abilities:known", "abilities": ["slash"] },
   "brain": { "rule": "ai:brain", "choices": [{ "choice": "ai:abilities" }] } } },
 { "id": "knight", "inherits": "horde_goblin", "attributes": { "block": 0.1 }, "rules": {
   "known": { "abilities": ["slash", "raise_shield"] },
   "brain": { "reactionSeconds": 0.2, "blowNoticeChance": 0.6 } } }]
```

- Each goblin dodges one blow in twenty by chance. The knight notices six blows in ten, raises the shield, and for one second blocks seven in ten from the front. A blocked blow does half its harm.
- The knight raises the shield also in the middle of an own blow. Whether a blow is blocked is drawn as it lands. Without the warnings of blows the knight blocks one in ten.
- The game has to switch on the warnings of blows. See [a raised weapon](ai-choices.md#a-raised-weapon) and [avoidance](combat.md#avoidance).
