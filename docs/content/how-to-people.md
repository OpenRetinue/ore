# People and creatures

How do I make guards, companions, enemies and merchants? The examples use the hero, the wolf and the coin of [How do I ...](how-to.md#what-the-examples-share).

## A merchant's guard

`abilities/guard.json`

```json
[{ "id": "sword_blow", "targets": "enemy", "range": { "most": 1.5 }, "takesPlace": true, "windUp": 0.4, "recovery": 0.6,
   "do": [{ "strike": { "harm": [{ "least": 6, "most": 10 }] } }] }]
```

`entities/guard.json`

```json
[{ "id": "merchant", "inherits": "actor" },
 { "id": "guard", "inherits": "actor", "rules": {
     "sight": { "rule": "ai:sight", "range": 12 },
     "known": { "rule": "abilities:known", "abilities": ["sword_blow"] },
     "brain": { "rule": "ai:brain", "choices": [
       { "choice": "ai:keep-near", "distance": 15, "speed": 4 },
       { "choice": "ai:abilities" },
       { "choice": "ai:keep-near", "distance": 3, "speed": 2 }] } } }]
```

`levels/guard.json`

```json
[{ "id": "merchant_1", "what": "merchant", "at": [30, 0, 0] },
 { "id": "guard_1", "what": "guard", "at": [32, 0, 0],
   "rules": { "guards": { "rule": "ai:guard-thing", "thing": "merchant_1" } } }]
```

- The guard fights enemies and whoever harms the merchant, breaks off 15 m from them, and goes back.
- For one who guards a place use `ai:home` in place of `ai:guard-thing`. See [brains](ai-brain.md).

## Companions who wait for their leader to attack

`abilities/companion.json`

```json
[{ "id": "axe_blow", "targets": "enemy", "range": { "most": 1.5 }, "takesPlace": true, "windUp": 0.4, "recovery": 0.6,
   "do": [{ "strike": { "harm": [{ "least": 6, "most": 10 }] } }] }]
```

`entities/companion.json`

```json
[{ "id": "party", "isGroup": true, "rules": { "share": { "rule": "ai:shared-awareness", "share": 1, "range": 20 } } },
 { "id": "companion", "inherits": "actor", "rules": {
     "sight": { "rule": "ai:sight", "range": 16 },
     "known": { "rule": "abilities:known", "abilities": ["axe_blow"] },
     "brain": { "rule": "ai:brain", "choices": [
       { "choice": "ai:keep-near", "distance": 12, "speed": 5 },
       { "choice": "ai:abilities", "onlyAttackers": true, "keepsTarget": true, "within": 12 },
       { "choice": "ai:keep-near", "distance": 2, "speed": 5 }] } } }]
```

- They leave an enemy alone until the leader attacks it or it harms one of the party. They finish what they have begun when the leader calls off. They come along when the leader is 12 m away. Keep `within` no larger than that, or they turn back for the enemy.
- To turn on an enemy as soon as it runs at one of them, add `"attackersFrom": "order"`. To attack on sight, leave out `onlyAttackers`. To hold back, leave out `ai:abilities` and put `ai:follow-orders-only` last, after both `ai:keep-near`.
- With `"only": "attacked_by_leader or seconds_since_threat < 8"` they do not go on to somebody who struck long ago. See [choices against enemies](ai-choices.md#choices-against-enemies).

## A healer who heals by themselves while the player leads them

`abilities/mend.json`

```json
[{ "id": "mend", "targets": ["friend", "self"], "range": { "most": 15 }, "cooldown": { "seconds": 3 }, "windUp": 0.8, "recovery": 0.4,
   "ai": { "autocast": true, "if": "target.life_share < 0.5", "weight": "1 - target.life_share", "apart": 0 },
   "do": [{ "gives": { "life": 30 }, "to": "target" }] }]
```

`entities/healer.json`

```json
[{ "id": "healer", "inherits": "actor", "rules": {
     "sight": { "rule": "ai:sight", "range": 16 },
     "known": { "rule": "abilities:known", "abilities": ["mend"] },
     "brain": { "rule": "ai:brain", "choices": [
       { "choice": "ai:abilities", "autocast": "off", "betweenOrders": { "attack": "recovery" }, "inPlace": true, "within": 20, "onlyAttackers": true },
       { "choice": "ai:follow-orders-only" }] } } }]
```

- The player switches `mend` on. From then on the healer heals between two blows, and the attack goes on afterwards.
- For a companion whom the player does not lead, write `"autocast": "on"`, which also uses what nobody has switched. See [what a player switches on](ai-abilities.md#what-a-player-switches-on).

## A companion who waits in the camp

`entities/camp.json`

```json
[{ "id": "party", "isGroup": true, "rules": { "roster": { "rule": "roster:limits", "limit": 4, "reserve": 8 } } },
 { "id": "companion", "inherits": "actor" }]
```

`levels/camp.json`

```json
[{ "id": "korva", "what": "companion", "at": [4, 0, 2] },
 { "id": "camp_fire", "volume": { "shape": { "kind": "cylinder", "size": [6, 2, 6], "facing": 0 } }, "at": [8, 0, 2] }]
```

`triggers/camp.json`

```json
[{ "id": "korva_waits_at_the_fire", "on": [{ "entered": "camp_fire", "who": "party" }], "when": "in_reserve(korva)",
   "do": [{ "command": "rejoin", "who": "korva", "into": "activator" }] }]
```

- In a talk with her, `recruit listener speaker` takes her along, `recruit listener speaker reserve` sends her to the camp, and `dismiss listener reserve` lets a member go there. She leaves as soon as the talk is over.
- Here she joins whoever of the party comes to the fire, if one of the 4 places is free. See [the party](party.md).

## An enemy who goes for healers and the weak

`abilities/assassin.json`

```json
[{ "id": "stab", "targets": "enemy", "range": { "most": 1.5 }, "takesPlace": true, "windUp": 0.3, "recovery": 0.5,
   "do": [{ "strike": { "harm": [{ "least": 8, "most": 12 }] } }] }]
```

`entities/assassin.json`

```json
[{ "id": "priest", "inherits": "actor", "marks": ["healer"] },
 { "id": "assassin", "inherits": "actor", "rules": {
     "sight": { "rule": "ai:sight", "range": 20 },
     "known": { "rule": "abilities:known", "abilities": ["stab"] },
     "brain": { "rule": "ai:brain", "choices": [
       { "choice": "ai:abilities", "within": 20, "prefers": {
           "threat": "threat_share",
           "near": "0.3 * nearness",
           "weak": "0.5 * (1 - target.life_share)",
           "healer": "target.has_mark(healer) ? 0.6 : 0",
           "fresh": "seconds_since_threat < 5 ? 0.2 : 0" } }] } } }]
```

- The highest sum of `prefers` is attacked. Another takes its place once it is better by more than `switchMargin`. `seconds_since_threat` is infinite for somebody who never was a threat, so it stands in a condition.
- With a small weight for `threat` no guard can protect the healer.
- To leave somebody out altogether, write `"only": "not target.has_mark(healer)"`.
- A [taunt](moods.md#a-taunt) still turns them, whatever the scores.

## An enemy who lies there until somebody comes

`facts/sleep.json`

```json
[{ "id": "sleep", "type": "choice", "of": "actor", "values": ["asleep", "rising", "shown", "awake"], "onlyRises": true }]
```

`abilities/sleepers.json`

```json
[{ "id": "claw", "targets": "enemy", "range": { "most": 1.5 }, "takesPlace": true, "windUp": 0.3, "recovery": 0.5,
   "do": [{ "strike": { "harm": [{ "least": 4, "most": 8 }] } }] }]
```

`entities/sleepers.json`

```json
[{ "id": "fighter", "inherits": "actor", "rules": {
     "sight": { "rule": "ai:sight", "range": 12 },
     "known": { "rule": "abilities:known", "abilities": ["claw"] },
     "brain": { "rule": "ai:brain", "choices": [{ "choice": "ai:abilities" }] } } },
 { "id": "guard_by_the_fire", "inherits": "fighter", "rules": {
     "sleeps": { "rule": "ai:dormant", "fact": "owner.sleep", "wakesOn": ["harm", "signal"],
       "rises": { "clip": "stand_up", "seconds": 2 }, "sets": { "rising": 0, "awake": 2 } },
     "sight": { "while": "owner.sleep == awake" },
     "brain": { "while": "owner.sleep == awake" } } },
 { "id": "ghoul_in_the_ground", "inherits": "fighter", "rules": {
     "sleeps": { "rule": "ai:dormant", "fact": "owner.sleep", "wakesOn": ["sight", "signal"], "waitSpreadSeconds": 1.5,
       "rises": { "clip": "dig_out", "seconds": 2.2 }, "sets": { "rising": 0, "shown": 0.6, "awake": 2.2 } },
     "safe": { "rule": "ore:invulnerable", "while": "owner.sleep == asleep" },
     "unseen": { "rule": "things:hidden", "inTheWay": false, "while": "owner.sleep == asleep or owner.sleep == rising" },
     "brain": { "while": "owner.sleep == awake" } } }]
```

- The guard sleeps until somebody strikes at them or a trigger gives a signal. The ghoul comes up when it sees an enemy, up to 1.5 s later, so that a field of them does not rise as one.
- Each value of the fact is a moment for the other rules: the ghoul is seen 0.6 s after the clip has begun, and fights when it is over. Whoever has risen still stands there when the hero comes back later.
- The clip of the sleep is a [cue](cues.md): `{ "id": "asleep", "while": "rule:ai:dormant", "clip": "sleep" }`. See [`ai:dormant`](ai-awareness.md#aidormant).

## A summoned creature that goes with its owner

`abilities/summon.json`

```json
[{ "id": "call_wolf", "targets": "self", "cooldown": { "seconds": 10 },
   "leaves": { "create": "wolf", "until": "user", "seconds": 60, "limit": 1, "atLimit": "replacesOldest" } }]
```

- It ends after 60 seconds or when its owner dies. `limit` allows one at a time.
- What it kills counts for its owner. See [whose deed it is](abilities.md#whose-deed-it-is).
- Add `"guards": { "rule": "ai:guard-summoner" }` to its rules, and its brain keeps near its owner and defends them.

## Mind control

`statuses/control.json`

```json
[{ "id": "controlled", "seconds": 12, "gives": {
     "side": { "rule": "ore:controlled" },
     "brain": { "rule": "ai:brain", "priority": 10, "choices": [{ "choice": "ai:abilities" }] } } }]
```

`abilities/control.json`

```json
[{ "id": "control", "targets": "enemy", "range": { "most": 10 }, "windUp": 1, "cooldown": { "seconds": 30 },
   "do": [{ "attach": { "rule": "statuses:active", "status": "controlled" }, "to": "target" }] }]
```

- Whoever is under the spell fights for the side of the caster until it ends. See [`ore:controlled`](groups.md#orecontrolled).
- The brain in the status is for a hero, who has none of their own. Each hero needs an `ai:sight` for it in their entity. Its `priority` has to be above that of the brains in the [stances](stances.md) of the party. It takes the place of a monster's brain too. To keep that one, give monsters a status without a brain.

## A smith who buys and sells

`amounts/smith.json`

```json
[{ "id": "gold", "most": 100000, "starts": 50 }]
```

`entities/smith.json`

```json
[{ "id": "buyer", "inherits": "hero", "amounts": ["life", "gold"] },
 { "id": "blade", "isItem": true, "value": 40 },
 { "id": "whetstone", "isItem": true, "stack": 20, "value": 2 },
 { "id": "smith", "inherits": "actor", "rules": { "store": { "rule": "items:store",
   "price": { "gold": "item.value * 1.5" }, "pays": { "gold": "item.value * 0.5" },
   "stock": { "blades": { "table": "smith_blades" }, "other": { "takesRest": true } } } } }]
```

`loot/smith.json`

```json
[{ "id": "smith_blades", "pools": [{ "entries": [{ "item": "blade" }] },
                                   { "entries": [{ "item": "whetstone", "amount": { "least": 20, "most": 20 }, "endless": true }] }] }]
```

- A blade costs 60 gold and brings 20. The whetstones never run out, and what visitors sell lies in `other`.
- The `amounts` of the buyer replace those of the hero, so `life` stands there again. For the money of a whole party, give `amounts` to its group in place of the hero. See [trade](trade.md).

## A smith who works by day and sleeps at night

`statuses/villager.json`

```json
[{ "id": "hammering" }, { "id": "asleep" }]
```

`entities/villager.json`

```json
[{ "id": "villager", "inherits": "actor", "rules": {
     "brain": { "rule": "ai:brain", "choices": [{ "choice": "ai:keep-near", "distance": 0.5, "within": 0.3, "speed": 1.4 }] },
     "sleeps": { "rule": "statuses:active", "status": "asleep", "while": "owner.in_place and day_part == night" } } }]
```

`levels/villager.json`

```json
[{ "id": "anvil_spot", "volume": { "shape": { "kind": "box", "size": [1, 2, 1], "facing": 0 } }, "at": [30, 0, 10], "facing": 1.57 },
 { "id": "bed_spot", "volume": { "shape": { "kind": "box", "size": [1, 2, 1], "facing": 0 } }, "at": [42, 0, 16], "facing": 0 },
 { "id": "village_smith", "what": "villager", "at": [30, 0, 10], "rules": {
     "day": { "rule": "ai:routine", "entries": [
       { "at": 7, "thing": "anvil_spot" },
       { "at": 7, "thing": "bed_spot", "when": "day - 7 * floor(day / 7) == 0" },
       { "at": 21, "thing": "bed_spot" }] },
     "works": { "rule": "statuses:active", "status": "hammering", "while": "owner.in_place and day_part == day" } } }]
```

- The smith sets out at 7 and at 21 and is seen on the way. If the player sleeps until morning, the smith stands at the anvil. See [`ai:routine`](ai-brain.md#airoutine).
- `day` and `night` are parts of the day that the game defines. See [the hour and the day](clock.md).
- Two [cues](cues.md) show it: `{ "id": "hammers", "while": "status:hammering", "clip": "hammer" }` and `{ "id": "sleeps", "while": "status:asleep", "clip": "sleep" }`.
- On each seventh day the smith stays in bed: of two entries with the same hour the lower one goes first, if its `when` holds.

## A monster with skills from the skill tree

`attributes/skeleton.json`

```json
[{ "id": "skill_points", "is": "level - 1" },
 { "id": "toughness", "is": 0, "buy": { "costs": { "skill_points": 1 } },
   "gives": [{ "rule": "attributes:change", "of": "max_life", "add": "10 * toughness" }] },
 { "id": "cleaving", "is": 0, "buy": { "costs": { "skill_points": 2 } },
   "gives": [{ "rule": "abilities:known", "abilities": ["cleave"] }] }]
```

`abilities/skeleton.json`

```json
[{ "id": "cleave", "targets": "enemy", "range": { "most": 1.5 }, "windUp": 0.5, "cooldown": { "seconds": 6 },
   "do": [{ "strike": { "harm": [{ "least": "4 * user.cleaving", "most": "8 * user.cleaving" }] } }] }]
```

`entities/skeleton.json`

```json
[{ "id": "skeleton", "inherits": "actor",
   "attributes": { "level": 1, "max_life": 40, "toughness": 2, "cleaving": "floor(level / 3)" },
   "rules": {
     "sight": { "rule": "ai:sight", "range": 12 },
     "brain": { "rule": "ai:brain", "choices": [{ "choice": "ai:abilities" }] } } },
 { "id": "skeleton_captain", "inherits": "skeleton", "attributes": { "level": 6 } }]
```

- Heroes buy the ranks of these skills, and the skeletons have them from the start.
- A rank from a formula follows `level` in play, so the skeleton loses the ability if its level falls below 3. Cut it with `floor`: a third of a rank gives the ability already.
- The `costs`, `needs` and `most` of `buy` count only for what is bought. See [skills that give rules](attributes.md#skills-that-give-rules).
