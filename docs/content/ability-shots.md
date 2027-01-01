# Shots of abilities

The effect `shoot` of an [ability](abilities.md): where a shot leaves, at whom it flies and what it does where it ends. What flies is an entity with a [`projectile`](entity-bodies.md#projectile).

```json
{ "id": "missiles", "targets": "enemy", "range": { "most": 15 }, "windUp": 0.5,
  "do": [{ "shoot": { "what": "missile", "count": 3, "every": 0.2 } }], "onHit": [{ "strike": { "harm": [{ "least": 4 }] } }] }
```

Three missiles leave one after the other. `onHit` happens where each ends, and its `target` is whoever was struck.

## shoot

| Field | Type | Default | Meaning |
|---|---|---|---|
| `what` | entity id | required | What is shot. |
| `count` | formula | 1 | How many. |
| `every` | formula, seconds | 0 | The time between two. With 0 they leave together. |
| `spread` | degrees | 0 | The angle from the first to the last, up to 360. An even number leaves a gap in the middle, where the target is. |
| `elevation` | degrees | aimed | The angle above the level, -90 to 90. In `onHit` 0. |
| `from` | `user`, `target`, `above`, id of a thing of a level, `[x, y, z]` | `user` | Where they begin. `target` needs `to` of `nearest`, see [below](#a-shot-that-begins-at-the-target). For a thing or a point see [a shot from a place](#a-shot-from-a-place). |
| `attachmentPoint` | text | that of the ability | [Where it leaves](#where-a-shot-leaves) the user or the `target`. Not with a thing or a point as `from`. |
| `height` | number | required with `above` | How many metres [above](#a-shot-from-above) the target they begin. |
| `slant` | degrees | 0 | With `above`: how far off the upright, up to 80. |
| `roof` | `below`, `stops` | `below` | With `above`: begin right below a roof, or strike it. |
| `to` | `target`, `nearest`, `among` | `target` | At the target, each at another one nearby, or [shared](#shots-shared-among-several). |
| `targets` | one or list of [kinds](abilities.md#targets) | `enemy` | With `nearest` or `among`: who that can be. |
| `within` | formula | required with `nearest`, `among` | How far they can be, from where the shots begin or from the target. |
| `most` | formula | the `count` | With `among`: how many share the shots. |
| `needsSight` | flag | false | With `among`: only those in a clear line. |
| `prefers` | object: name to formula | the nearest | With `nearest` or `among`: who goes first, as in a [chain](ability-effects.md#chain). `random` [draws](#a-shot-from-a-place) somebody. |
| `leads` | flag | false | Whether it is aimed at [where the target will be](#shots-that-lead). |
| `strays` | object | none | How far it [misses by chance](#shots-that-stray). |
| `orbits` | object | none | A ring in which they [circle](#shots-that-circle). |
| `limit` | formula | none | With `orbits`: how many the user can have. The oldest go out. |
| `again`, `onHit` | flag, list | false, none | Only for [shots of a shot](#a-shot-that-splits). |

- `count`, `every`, `within`, `most`, `limit` and `strays` read the `user` only.
- `count`, `most` and `limit` are rounded, and are 1 at least. For no shot at all the effect needs a `when`.
- With `every` the use goes on until the last has left, and whatever ends it ends the rest. Only one `shoot` of an ability has it, and none in an `area`, a `delayed` or `onHit`.
- With `every` the count, the costs, `range` and `needsSight` are settled at the effect. Each shot is aimed as it leaves, from where the user is then. If the target is gone, it flies to where they were last.
- At the user themselves a shot flies forward.
- `nearest` passes over whoever is behind a wall, and goes without `every`, `spread` and `elevation`. No more leave than there are targets. Without `from` it flies from the user.
- [`abilities:deflects`](ability-rules.md#abilitiesdeflects) turns shots away.

## Where a shot leaves

An [attachment point](entity-bodies.md#attachment-points), such as `"attachmentPoint": "tip"`, is looked for on the item in use, then on the other worn items and then on the body.

- Without a name it is that of the ability, then that of the item that gives the ability or strikes, and otherwise three quarters of the height of the user.
- Whoever has no point of that name shoots as without one.
- If a wall is between the user and the point, the shot leaves from the middle of the user.
- `needsSight` is asked from the attachment point, so an archer walks on until the shot is clear. Without one, or with `"seenFrom": "eyes"`, it is asked from the eyes, so they shoot into a low wall over which they see.

## Shots that lead

- It follows the path of whoever walks. A target who turns after the shot has left is missed.
- On a [platform](thing-platforms.md) that is on the way it also counts with how fast that goes now. If the platform brakes, stops or turns far during the flight, the shot can miss.
- It is aimed at where they are if they stand, jump, are thrown or are too fast.
- `range` and `needsSight` are asked for where the target is, so a shot that leads round a corner can strike the wall.
- It counts with the `speed` and `gravity` of the `projectile`, not with an `acceleration`.

## Shots that stray

`{ "what": "arrow", "count": 4, "strays": { "sideways": 12, "upward": 4 } }`

| Field | Type | Default | Meaning |
|---|---|---|---|
| `sideways` | formula, degrees | 0 | Up to how far to the left or the right, up to 180. |
| `upward` | formula, degrees | 0 | Up to how far up or down, up to 180. |
| `chance` | formula | 1 | How likely each strays at all. |

One of the angles is needed. With `spread` each strays from its place in the fan. A shot with a `turnRate` turns back to its target.

## Shots shared among several

`{ "what": "missile", "count": 5, "to": "among", "within": 5, "most": 4 }`

- They go in turn to the target and to others within `within` of it. Against one alone all fly at that one.
- The target comes first, whatever `prefers` says, and the user never shares.
- Who shares is settled at the effect. If one is gone when a shot leaves, it goes to the next.
- Without `needsSight` a shot at somebody behind a wall is lost.
- At a point they go to the nearest around it. If nobody is there, none leaves.

## A shot from above

`{ "what": "meteor", "from": "above", "height": 15, "slant": 20 }`

- With a `slant` it comes from the side of the user.
- `range` and `needsSight` are asked from the user. For `behind` and `distance` the blow comes from the user too, and not from the sky.
- It goes without `attachmentPoint`, `spread`, `elevation`, `strays`, `to` of `nearest` and `targets` of `direction`.
- `what` has to come down within its `seconds`. That is not checked with a `gravity` or an `acceleration`.

## A shot from a place

A mage lets a statue shoot, whose muzzle is an empty [volume](entity-bodies.md#volume) before its mouth:

```json
{ "id": "wake_statue", "targets": "enemy", "range": { "most": 15 }, "windUp": 0.5,
  "do": [{ "shoot": { "what": "fire_bolt", "from": "statue_muzzle" } }],
  "onHit": [{ "strike": { "harm": [{ "kind": "fire", "least": 20 }] } }, { "command": "signal", "thing": "statue", "by": "target" }] }
```

- It begins at the middle of the volume or of the body, or at the point of `"from": [4, 2.5, 9]`. A thing with neither is nowhere, so nothing begins there. It passes over the thing at which it begins.
- All else is as for a shot that leaves the user: whom it strikes, whose harm it is, and the `user` in `onHit`. For `behind` and `distance` the blow comes from the place.
- `range` is measured from the user.
- `needsSight` of the ability asks for a clear line from the place to the target. Nobody walks for it, so without one the use is refused. With `"seenFrom": "eyes"` the user has to see the target, and walks until they do.
- If the thing is not in the world, the use is refused with `abilities:no_place`, whichever `shoot` names it. If it goes later, the shots that are still to come are left out.
- At the user themselves the shot flies the way that the user looks.
- It goes without `attachmentPoint`, `orbits` and `targets` of `direction`.
- A thing of a level that is named `user`, `target` or `above` cannot be named in `from`.

With `random` in `prefers` the statue strikes one enemy within 12 m of the user, drawn evenly as the shot leaves:

```json
{ "id": "wild_statue", "targets": "self",
  "do": [{ "shoot": { "what": "fire_bolt", "from": "statue_muzzle", "to": "among", "most": 1, "within": 12, "prefers": { "drawn": "random" } } }],
  "onHit": [{ "strike": { "harm": [{ "kind": "fire", "least": 20 }] } }] }
```

## A shot that begins at the target

A thrown blade that glances off to the next:

```json
{ "id": "glance", "on": "strikes", "hits": { "onlyIfSurvived": false }, "targets": "enemy", "range": { "most": 20 },
  "do": [{ "shoot": { "what": "thrown_blade", "from": "target", "to": "nearest", "within": 6 } }],
  "onHit": [{ "strike": { "harm": [{ "kind": "steel", "least": "harm.done / 2" }] } }] }
```

- It passes over the target and never flies at the user. If nobody is near, none leaves. It strikes whoever is in its way.
- To let it go on from whoever died of the blow, set `onlyIfSurvived` to false and give the ability no times. Then there is no `target` for the other effects.
- It glances once, since the shot of a reaction sets off no other reaction.

## Shots that circle

With `orbits` the shots circle around the user and strike whoever they pass over, friends too if the game lets shots strike them.

```json
{ "id": "circling_sparks", "targets": "self",
  "do": [{ "shoot": { "what": "spark", "count": 3, "orbits": { "radius": 1.5, "tilt": 25 }, "limit": 3 } }],
  "onHit": [{ "strike": { "harm": [{ "kind": "fire", "least": 5 }] } }] }
```

| Field | Type | Default | Meaning |
|---|---|---|---|
| `radius` | number | required | Metres from the middle of the ring, and at least a hundredth of the `speed` of `what`. |
| `height` | number | the middle of the body | Metres from the ground to the ring. |
| `tilt` | degrees | 0 | How far it leans, -90 to 90. Above 0 the left of the user is higher. |
| `isReversed` | flag | false | Clockwise as seen from above. |

- The `projectile` says how fast, how long (`seconds`) and how often they strike (`passesThrough`, `hitsAgainAfter`). Its `gravity`, `turnRate`, `acceleration` and `bounces` do not count in the ring.
- Walls do not stop them, but nobody behind a wall is struck.
- They are spread evenly, and the first begins where the user looks. They go along with the user, but do not turn with them.
- Somebody within the ring whom none touches is safe.
- They go out when the user dies or goes away, also to travel, and `onHit` is not done then.
- `limit` counts those of the same `shoot`. If it is smaller than `count`, only so many leave.
- Beside `orbits` a `shoot` has only `what`, `count` and `limit`. It is not in an `area` or in `onHit`.

### Letting them go

`releases` sends all that circle at the target:

```json
{ "id": "loose_sparks", "targets": ["enemy", "point"], "range": { "most": 15 }, "do": [{ "releases": "circling_sparks" }] }
```

- They do the `onHit` of the ability that called them, and no longer count for `limit` or go out with the user.
- Each flies as fast as it went round, with the whole `seconds` again. It can strike those again whom it struck in the ring, and `passesThrough` goes on from what is left.
- With `targets` of `self` they fly where the user looks.
- If none circle, nothing happens, and the use costs what it costs.
- `user.circling(circling_sparks)` is how many circle, such as for `needs` or `ai`.
- It is not in an `area` or a `chain`.

## A shot that splits

A `shoot` in `onHit` looses new shots where the first ends:

```json
"onHit": [{ "shoot": { "what": "splinter", "count": 8, "spread": 360, "elevation": 30,
                       "onHit": [{ "strike": { "harm": [{ "kind": "steel", "least": 5 }] } }] } }]
```

- The middle of the fan goes on in the direction of the first shot. Use a `spread` of 360 where it strikes walls.
- They leave also where the first shot struck nobody or its time was up. A shot that passes through several splits at each.
- They pass over whom the first shot has struck, unless `again` is true. Two of them can strike the same one.
- All numbers of the `user` are those as the first shot left. Once the user is gone, only `anybody` finds somebody with `nearest`.
- Each carries the reactions to `strikes` of the first shot, so each of eight splinters can start one.
- They have no target, so one with a `turnRate` flies straight on.
- With `to` of `nearest` each flies at another one. Only then they can have `leads`.
- They go without `from`, `attachmentPoint`, `every`, `strays`, `orbits` and `to` of `among`, and do not split again.
- Rules that change the number of `shots` do not change how many there are.
