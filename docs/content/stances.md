# Stances

A stance is a way in which a group behaves by itself, such as to follow, to attack freely or to hold. It gives rules to the group, its members and whoever they have summoned. The files are lists of stances in the folder `stances`.

How a body stands is something else, see [bodies](bodies.md), and so is the stance of a weapon in [items](items.md#itemshandsjson).

## Companions who defend

`stances/party.json`

```json
[
  { "id": "defend",
    "members": { "brain": { "rule": "ai:brain", "priority": 1, "choices": [
      { "choice": "ai:keep-near", "distance": 12, "speed": 5 },
      { "choice": "ai:abilities", "within": 12, "onlyAttackers": true, "attackersFrom": "order", "keepsTarget": true },
      { "choice": "ai:keep-near", "distance": 2, "speed": 5 }] } },
    "leader": { "brain": { "rule": "ai:brain", "priority": 1, "choices": [{ "choice": "ai:follow-orders-only" }] } } },
  { "id": "stay_out",
    "inherits": "defend",
    "members": { "brain": { "choices": [
      { "choice": "ai:keep-near", "distance": 2, "speed": 5 },
      { "choice": "ai:follow-orders-only" }] } } },
  { "id": "hold",
    "inherits": "defend",
    "members": {
      "spot": { "rule": "ai:home", "moves": "order", "beforeLeader": true },
      "brain": { "choices": [
        { "choice": "ai:abilities", "within": 12, "onlyAttackers": true, "attackersFrom": "order", "inPlace": true },
        { "choice": "ai:keep-near", "distance": 0.3, "within": 0.1, "speed": 5 }] } } }
]
```

`entities/party.json`

```json
[{ "id": "party", "isGroup": true, "rules": { "stances": { "rule": "stances:offered", "of": ["defend", "stay_out", "hold"] } } }]
```

- `defend`: they follow, and turn only on whoever attacks one of them. They break off a fight once the leader is 12 m away.
- `stay_out`: they stay near and do nothing else by themselves.
- `hold`: they keep their spot, strike attackers in reach, and hold where an order ends.

## Fields

| Field | Type | Default | Meaning |
|---|---|---|---|
| `id` | id | required | The name. |
| `group` | rules by key | none | What the group itself has, such as a formation. |
| `members` | rules by key | none | What each member has, except the leader. |
| `leader` | rules by key | none | What the leader has instead. Without it the leader has nothing from the stance, and goes by the brain of their entity. |
| `summoned` | rules by key | those of `members` | What everybody with a body has whom a member has summoned, also through others. `{}` gives nothing. |

A stance that inherits changes a rule by its key, and `null` removes it. Each rule can have what it can have in an entity, such as a `while`.

## `stances:offered`

The rule of a group that has stances.

| Field | Type | Default | Meaning |
|---|---|---|---|
| `of` | list of stances | required | The stances that it can have. It begins with the first. |

## `stances:chosen`

With this rule beside `stances:offered` a group chooses its stance by itself. See [the wolves](#wolves-who-belong-together).

| Field | Type | Default | Meaning |
|---|---|---|---|
| `from` | list of choices | required | The first that fits counts. The last has neither `when` nor `members`. |

| Choice | Type | Default | Meaning |
|---|---|---|---|
| `stance` | stance | required | One that the group offers. |
| `when` | condition | always | What has to hold for the group, whose facts are read as `owner.alarm`. It can also read facts of the world, but no other role. |
| `members` | list of counts | none | How many members of a sort there have to be. All of them have to hold. |
| `weight` | number above 0 | none | If the first that fits has one, one is drawn from all that fit and have one. |

| Count | Type | Default | Meaning |
|---|---|---|---|
| `if` | condition | required | What has to hold for the member, read without a role, such as `has_mark(alpha)`. Only those count who are up and not away. |
| `least` | whole number | 1, and 0 with `most` | How many at least. |
| `most` | whole number | any number | How many at most. |

Only `when` reads these names:

| Name | Meaning |
|---|---|
| `members_up` | How many members are up and not away. |
| `fallen_share` | The dead as a share of the dead and the living. Whoever is revived counts as living. |
| `seconds_since_fall` | The seconds since the last one died, and infinity if nobody has. |

- The group chooses when somebody joins, leaves, dies, is revived, goes down or gets up, when a fact of the group changes, and once a second.
- A drawn stance stays while it fits and nobody joins, leaves, dies or is revived. The removal of a body changes nothing.
- A stance from outside lasts only until the group chooses again. To steer the group, set a fact with `set_group_fact` and read it in `when`.
- A group that is made anew, such as when its region is entered again or after a save at a waypoint, has forgotten its dead. `fallen_share` begins at 0 with those who are left.

## Changing it

The command `stance {who} {to} {alone}` changes the stance of the group of `who`. With `"alone": true` only `who` has it, and without `to` as well they go back to that of the group.

- A stance that the group does not offer is refused, and so is the one that they have already. A refused command ends the talk that gave it.
- Everybody changes in the same step. Whoever joins has the stance at once, and whoever leaves loses it. When somebody else leads, the one before has the rules of `members` again.
- A member with a stance of their own has its `members` rules, also while they lead. It lasts, also when their region is made again, but does not count in a group that does not offer it.
- Whoever was summoned has the stance of whoever summoned them.
- An order that a brain gave ends with the change. An order of the player goes on, and so does an ability that has come to its wind-up.
- The dead have no rules of a stance until they are back.
- Give the brain of a stance a higher `priority` than that of the entity. With the same one it replaces that brain for good.
- [`ore:approach-style`](order-rules.md#oreapproach-style) in `members` lets them attack at a run.

## A party that casts by itself, and a leader who breaks nothing off

Companions use what the player has [switched on](ai-abilities.md#what-a-player-switches-on), and break off a blow for it. The leader does so only without an order. When the player takes another character, both change their brain, and what is switched on stays with each. The new brain draws the time of its first beat anew.

`stances/party.json`

```json
[{ "id": "side_by_side",
    "members": { "brain": { "rule": "ai:brain", "priority": 1, "choices": [
      { "choice": "ai:abilities", "every": 2, "autocast": "off", "betweenOrders": { "attack": "atOnce" }, "inPlace": true, "within": 12, "onlyAttackers": true },
      { "choice": "ai:follow-orders-only" }] } },
    "leader": { "brain": { "rule": "ai:brain", "priority": 1, "choices": [
      { "choice": "ai:abilities", "every": 2, "autocast": "off", "inPlace": true, "within": 12, "onlyAttackers": true },
      { "choice": "ai:follow-orders-only" }] } } }]
```

`entities/party.json`

```json
[{ "id": "party", "isGroup": true, "rules": { "stances": { "rule": "stances:offered", "of": ["side_by_side"] } } }]
```

## Wolves who belong together

The pack guards its alpha, scatters when one falls and flees once half have fallen. Without the alpha each fights alone.

`abilities/wolves.json`

```json
[{ "id": "bite", "targets": "enemy", "range": { "most": 1 }, "windUp": 0.3, "recovery": 0.5, "repeats": true,
   "do": [{ "strike": { "harm": [{ "least": 3, "most": 5 }] } }] }]
```

`stances/wolves.json`

```json
[
  { "id": "scatter", "members": { "brain": { "rule": "ai:brain", "priority": 1, "choices": [
      { "choice": "ai:flee", "within": 6, "speed": 5, "way": { "distance": 6, "leastDistance": 2, "safeDistance": 6 } }] } } },
  { "id": "flee", "members": { "brain": { "rule": "ai:brain", "priority": 1, "choices": [
      { "choice": "ai:flee", "within": 15, "speed": 6, "way": { "distance": 12, "leastDistance": 3, "safeDistance": 12 } }] } },
    "leader": { "brain": { "rule": "ai:brain", "priority": 1, "choices": [
      { "choice": "ai:flee", "within": 15, "speed": 6, "way": { "distance": 12, "leastDistance": 3, "safeDistance": 12 } }] } } },
  { "id": "guard",
    "members": { "brain": { "rule": "ai:brain", "priority": 1, "choices": [
      { "choice": "ai:keep-near", "distance": 8, "speed": 5 },
      { "choice": "ai:abilities", "within": 6 },
      { "choice": "ai:keep-near", "distance": 3, "speed": 3 }] } } },
  { "id": "alone" }
]
```

`entities/wolves.json`

```json
[{ "id": "wolf_pack", "isGroup": true, "rules": {
     "stances": { "rule": "stances:offered", "of": ["guard", "alone", "scatter", "flee"] },
     "chosen": { "rule": "stances:chosen", "from": [
       { "stance": "scatter", "when": "seconds_since_fall < 4" },
       { "stance": "flee", "when": "fallen_share >= 0.5" },
       { "stance": "guard", "members": [{ "if": "has_mark(alpha)" }] },
       { "stance": "alone" }] } } },
 { "id": "grey_wolf", "body": { "radius": 0.4, "height": 1 }, "amounts": ["life"], "rules": {
     "sight": { "rule": "ai:sight", "range": 15 },
     "known": { "rule": "abilities:known", "abilities": ["bite"] },
     "brain": { "rule": "ai:brain", "choices": [{ "choice": "ai:abilities" }] } } },
 { "id": "alpha_wolf", "inherits": "grey_wolf", "marks": ["alpha"] }]
```

`levels/wolves.json`

```json
[{ "id": "wood_alpha", "what": "alpha_wolf", "at": [0, 0, 0], "rules": { "pack": { "rule": "groups:belongs", "to": "wood_pack", "what": "wolf_pack" } } },
 { "id": "wood_wolf", "what": "grey_wolf", "at": [2, 0, 0], "rules": { "pack": { "rule": "groups:belongs", "to": "wood_pack", "what": "wolf_pack" } } },
 { "id": "hill_den", "volume": { "shape": { "kind": "box", "size": [1, 1, 1], "facing": 0 } }, "at": [60, 0, 0],
   "rules": { "spawner": { "rule": "entities:spawner", "what": "grey_wolf", "inAll": 4,
     "gives": [{ "rule": "groups:belongs", "to": "hill_pack", "what": "wolf_pack" }] } } }]
```

- One name is one group in the whole world. So [`groups:belongs`](groups.md#groupsbelongs) stands at the place in the level or in `gives` of the nest, and not in the wolf.
- The first who comes leads, so the alpha stands first.
