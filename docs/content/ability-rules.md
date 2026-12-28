# Rules of abilities

The rules by which somebody has [abilities](abilities.md), changes them, or answers the attacks of others. They are written wherever rules are, such as in `rules` of an [entity](rules.md).

```json
{ "id": "mage", "body": { "radius": 0.4, "height": 1.8 }, "rules": {
  "spells": { "rule": "abilities:known", "abilities": ["bolt", "fireball"] },
  "fire_cost": { "rule": "abilities:change", "what": "cost", "marks": ["fire"], "share": -0.5 } } }
```

A mage with two spells, whose fire costs half.

## `abilities:known`

| Field | Type | Default | Meaning |
|---|---|---|---|
| `abilities` | list of ability ids | required | What its owner has, or whoever wears the item with the rule. |

## `abilities:change`

| Field | Type | Default | Meaning |
|---|---|---|---|
| `what` | id | required | [The number](abilities.md#numbers-that-rules-change), such as `cost`. |
| `marks` | list of ids | all abilities | Only abilities with one of these `marks`. |
| `add` | number | 0 | Added first. |
| `share` | number | 0 | Added to the shares of other rules, such as -0.1. |
| `factor` | number | 1 | Multiplies the result last. |

## `abilities:deflects`

Its owner, or whoever wears it, turns shots away before they strike. See [a shield and a spell](how-to-abilities.md#a-shield-and-a-spell-that-turn-shots-away).

```json
{ "rule": "abilities:deflects", "to": "shooter", "chance": "0.25 + 0.01 * dexterity",
  "angle": 120, "exceptMarks": ["siege"], "shots": 3, "costs": { "mana": 5 } }
```

| Field | Type | Default | Meaning |
|---|---|---|---|
| `to` | one or list, see below | required | What becomes of the shot. The first that is possible counts, and otherwise it flies back the way it came. |
| `targets` | one or list of kinds | `enemy` | To whom `nearest` and `currentTarget` send it. Not `self`, `dead`, `point`, `direction`. |
| `bounce` | object | loses nothing | With `bounce`: `elasticity` (1), the share of the speed that comes back, above 0 and up to 1, and `friction` (0), the share of the sideways speed that is lost, below 1. |
| `strays` | object | none | By how much it misses, as for [shots](ability-shots.md#shots-that-stray). |
| `chance` | formula | 1 | How likely it is. Reads whoever is struck without a role, and who shot as `source`. It is 0 if it names a `source` who is gone. |
| `angle` | degrees | 360 | How wide it opens to the front, above 0 and up to 360. |
| `marks`, `exceptMarks` | lists of ids | all shots | Only, or not, shots of abilities with one of these. |
| `counts` | one or list of kinds | `enemy` | Whose shots. Not `dead`. A shot that nobody shot, or whose shooter is gone, always counts. |
| `shots` | whole number | no limit | After how many shots the rule ends. |
| `costs` | object: amount to number | none | What each shot costs. Whoever cannot pay does not turn it. |
| `bursts` | flag | false | With `ground`: whether it does its `onHit` where it lands. |

| `to` | What becomes of it | Possible |
|---|---|---|
| `shooter` | It flies at whoever shot it. | If they are in its reach |
| `nearest` | It flies at the nearest of `targets` beside the shooter. | In a clear line |
| `currentTarget` | It flies at whom its owner uses an ability on or has the order to. Whoever stands idle has nobody. | In a clear line, and one of `targets` |
| `bounce` | It leaves the body at the angle at which it came. | Always |
| `facing` | It flies to where the body looks. | Always |
| `ground` | It falls. | Always |
| `nowhere` | It is gone. | Always |

What is always possible stands last in the list.

- It is asked before the chance to hit and avoidance. A chance that fails costs nothing.
- Several rules are asked in the order in which they were attached. The first that turns the shot counts, and the others pay nothing.
- The shot keeps its speed and has the full `seconds` of its entity again. It can strike those again whom it has struck, and carries no reactions any more.
- A shot that bounces or strays strikes whoever is in its way, friends too if the game lets shots strike them.
- It turns no `area`. A fireball at the ground beside somebody still burns them.
- The shot then belongs to whoever turned it, with the kill and the experience. Its numbers stay those of the first shooter.
- Between two who both deflect, a shot strikes after 4 turns, unless the game says otherwise.

### A dome that turns shots away

A [volume](entity-bodies.md#volume) with the rule turns away shots that come from outside, for all in it. Shots from inside leave. See [the example](how-to-abilities.md#a-dome-that-keeps-shots-out).

- It counts for whoever made it, who also pays the `costs`. Without a maker it turns the shots of everybody.
- Without a maker, one with `costs` or a `chance` that reads the maker lets all shots in, and `nearest` is not possible.
- A shot that it has let in is not asked about again, also if it leaves and comes back.
- `shooter` and `nearest` are not possible for somebody in the dome or behind it.
- One that moves turns shots that fly towards it. A shot around which it appears, or which it overtakes, is let in.
- Whoever stands in its surface can be struck from outside.
- After its `shots` the volume stays, without the rule. One that is `carriedBy` its maker stays when they die.
- To end it with its maker, write `"until": "user"` in the [`leaves`](abilities.md#leaves) that create it.
- `angle`, `facing`, `currentTarget` and `bursts` are refused.
- An `area` and a `chain` reach inside, and walls do not bound it.

## `abilities:guarded`

Whoever gave this rule steps in for its owner and takes the shots and blows that would strike them. See [a shield bearer](how-to-abilities.md#a-shield-bearer-who-steps-in-for-an-ally).

```json
{ "rule": "abilities:guarded", "distance": 2, "angle": 180, "chance": "0.5 + 0.01 * dexterity", "costs": { "stamina": 5 } }
```

| Field | Type | Default | Meaning |
|---|---|---|---|
| `distance` | number | required | How many metres the guard may be away, from body to body, above 0. |
| `chance` | formula | 1 | How likely it is. Reads the guard without a role, the attacker as `source` and whoever is guarded as `target`. It is 0 if it names a `source` who is gone. |
| `angle` | degrees | 360 | How wide it opens to the front of the guard, above 0 and up to 360. |
| `marks`, `exceptMarks` | lists of ids | all attacks | Only, or not, attacks of abilities with one of these. |
| `counts` | one or list of kinds | `enemy` | Whose attacks, as the guard sees them. Not `dead`. Those of nobody, or of somebody who is gone, always count. |
| `times` | whole number | no limit | After how many attacks the rule ends. |
| `costs` | object: amount to number | none | What each attack costs the guard. |

- The guard takes a `strike` at one chosen target and a shot with its `onHit`, with all other effects of that use on the target.
- They do not take an `area`, later turns of a `chain`, a `delayed` with `scatter` or a `telegraph`, harm over time, or an ability without a `strike`, such as a curse.
- First somebody steps in, and then `abilities:deflects`, avoidance and armour of the guard count. Those of whoever is guarded do not.
- The guard does not move, has to be able to act, stands on the same ground and has to be somebody whom the attack could be aimed at. So a friend of the attacker cannot step in.
- Each later shot of an `every` is asked about by itself.
- Several guards are asked in the order in which they gave the rule. The first who steps in counts. Nobody steps in for a guard.
- The rule stays when the guard dies, and ends when they are removed.
- In the `rules` of an entity the guard is whoever creates it. For what a level places it does nothing.
- To share harm at any distance, use [`ore:shares-harm`](harm.md#the-rule-oreshares-harm).

## `abilities:replaces-next-use`

The next use of an ability that `repeats` is made with another ability, such as a strike laid on the next swing:

```json
{ "id": "smite_next", "targets": "self", "isImmediate": true,
  "do": [{ "attach": { "rule": "abilities:replaces-next-use", "ability": "smite", "of": ["melee"] }, "to": "user" }] }
```

| Field | Type | Default | Meaning |
|---|---|---|---|
| `ability` | id | required | What is used instead. Not one with `on` or `isImmediate`. |
| `of` | list of ids | all that repeat | Only abilities with one of these `marks`. |
| `onlyOrdered` | flag | false | Only a use that a player ordered, and none of a brain, a scene or a command. |

- Costs, cooldown and needs of the other ability count at the use. If it cannot be used yet, or the target is too far for it, the normal use is made and the rule waits, without an end. It waits also through a change of target, and while its owner is down or dead.
- A newer one takes its place, and the same one again is refused. It ends once the use is paid for, so a wind-up that is broken off leaves it.

## `abilities:bar`

An action bar for its owner, in a game that has them. Each place can hold an ability, the attack with a weapon set, a slot or [a kind of item](item-use.md#which-one-of-a-kind).

| Field | Type | Default | Meaning |
|---|---|---|---|
| `rows` | list of whole numbers | required | How many places each row has, such as `[6]`. |

## Other rules

The engine makes these by itself, and content cannot write them: `abilities:use`, `abilities:action`, `abilities:shot`, `abilities:shown-apart`, `abilities:stands-for`, `abilities:shot-reaction`, `abilities:death-effect`, `abilities:chain`, `abilities:spreading-area`, `abilities:delayed`, `abilities:telegraphed`, `abilities:made`, `abilities:lasts`, `abilities:comes-later`, `abilities:left`, `abilities:staged-use`, `abilities:staged-shot`, `abilities:staged-prop` and `abilities:staged-prop-scale`.

## Command use

`use {who} {ability} {target}` makes somebody use an ability once, as in `{ "command": "use", "who": "guard", "ability": "blow", "target": "door" }`. The `target` can be a volume, which stands for a point unless it has life. A scene waits for the end, by default for at most 30 seconds.
