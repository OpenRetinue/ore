# Bodies, volumes and shots

What space an [entity](entities.md) takes up, where it is struck, and how a shot flies. These are members of a definition in the folder `entities`. Skeletons and poses have folders of their own.

```json
[{ "id": "guard", "body": { "radius": 0.3, "height": 1.8 }, "hitbox": { "radius": 0.45, "height": 1.8 } },
 { "id": "trap", "volume": { "shape": { "kind": "box", "size": [2, 1, 2], "facing": 0 }, "onGround": true } },
 { "id": "arrow", "projectile": { "speed": 30, "seconds": 2 } }]
```

The guard walks through narrow gaps and is struck at their shield too. The trap is a box that others can enter, and the arrow flies up to 60 m.

All lengths are in metres. An offset is `{ "ahead": a, "right": r, "up": u }`, each 0 if it is left out, and turns with the entity.

## Body

| Field | Type | Default | Meaning |
|---|---|---|---|
| `radius` | number above 0 | required | Half the width of an upright cylinder. |
| `height` | number, from 0 | required | Its height. |

Somebody who is only heard, such as a voice in a scene, has a small body and the rule [`things:hidden`](things.md#thingshidden) with `"inTheWay": false`.

## Hitbox

Where shots and areas reach somebody, if that is not their `body`. It is a cylinder with `radius` and `height`, or a box with a `size`.

| Field | Type | Default | Meaning |
|---|---|---|---|
| `radius`, `height` | numbers above 0 | none | A cylinder. Without an `offset` it is at least half as high as the `body`, since all aim at the middle of that. |
| `size` | `[x, y, z]`, each above 0 | none | A box, wide, high and deep. Its depth lies the way that its owner faces. |
| `offset` | offset | none | Where the middle of its underside is, from the place of its owner. |

A box, or a hitbox with an `offset`, stands apart. It is for the long body of a lizard, or for the arm of a giant that is an entity of its own:

```json
[{ "id": "lizard", "body": { "radius": 1, "height": 1.8 }, "hitbox": { "size": [1.5, 1.8, 6], "offset": { "ahead": -1 } } },
 { "id": "giant_arm", "body": { "radius": 1.5, "height": 4 }, "hitbox": { "radius": 0.6, "height": 1.5, "offset": { "ahead": 2.5, "right": -1, "up": 3 } } }]
```

- Walking, distances, the range of abilities and the reach of a blow by hand always go by the `body`.
- With one that stands apart, all aim at its middle, also for sight and areas.
- A shot at it can fly farther than the range of the ability, by the length of the `offset`. Give the shot that much time.
- A wall between the shot and the target holds it back, also where a round hitbox stands out of the wall. One with an `offset` whose middle is in a wall or in the ground is never struck by a shot.
- A box is struck wherever it shows, such as a tail behind a corner, but for the outermost half of its shortest side. Sight, aim and what an area does behind a wall go by its middle.
- It follows a pose only with [hitboxes by clip](clip-hitboxes.md). If its owner turns very fast, a shot can miss it.
- The parts of one giant do not know each other: a shot that starts in one can strike the next.
- A definition that inherits a cylinder and wants a box writes `"radius": null, "height": null` too.

### Bounding radius

`boundingRadius` is for games in which an area reaches somebody as soon as it touches the ball around their middle, such as a tall creature. For areas it counts in place of `hitbox` and `body`. Shots and [lanes](ability-effects.md#a-lane) do not count it.

## Attachment points

Places from which shots leave, or where an ability is done, such as the hands and the tip of a staff:

```json
[{ "id": "mage", "body": { "radius": 0.4, "height": 1.8 }, "equipment": "human",
   "attachmentPoints": { "main_hand": { "ahead": 0.3, "right": 0.3, "up": 1.2 } } },
 { "id": "staff", "isItem": true, "takes": { "main_hand": 1 },
   "attachmentPoints": { "tip": { "ahead": 0.2, "up": 0.8 } }, "attachmentPoint": "tip" }]
```

| Field | Type | Default | Meaning |
|---|---|---|---|
| `attachmentPoints` | object: name to offset | none | The points of a body, from the middle of its underside, or of an item. |
| `attachmentPoint` | text | none | For an item: the point from which its shots leave, unless the [ability](ability-shots.md#where-a-shot-leaves) names one. |

No point follows a pose. The points of an item count from the point of its holder that has the name of the slot, here `main_hand`. Without such a point they count from the shoulders, at three quarters of the height.

## Volume

A space without a body, such as a trap, a door or a platform.

| Field | Type | Default | Meaning |
|---|---|---|---|
| `shape.kind` | `sphere`, `cylinder`, `box` | required | The shape. |
| `shape.size` | `[x, y, z]` | required | Width, height and depth. Something round is as wide as deep, and a sphere also as high. |
| `shape.facing` | angle | required | How a box is turned. 0 for something round. |
| `offset` | `[x, y, z]` | `[0, 0, 0]` | Where the middle is from the place, before the turn: it turns with the entity. A box on the ground has half its height here. |
| `onGround` | flag | false | Whether it is on the ground, such as burning ground. Whoever hovers is not inside then. Not for a platform. |
| `byBody` | flag | false | Whether whoever touches it with any part of their body is inside, and not only whoever stands in it. Not for a platform. |

With `byBody` a fire with a radius of 2 metres reaches a giant with one of 1.5 metres who stands 3 metres from its middle, and no child there. It counts for all that asks who is inside: [`things:affects`](thing-platforms.md#thingsaffects), [triggers](triggers.md) and rules. The body counts, also where a hitbox stands apart from it.

### A volume with life

With `"amounts": ["life"]` a volume can be a target and be broken, such as a door. It has to be a box, and cannot be harmed while somebody carries it.

- Reach, sight and areas go by its nearest point.
- A shot strikes it and never goes through it. If it has [`things:blocks`](things.md#thingsblocks) and does not stop shots at the time, such as an open door, only a shot that is aimed at it does.
- A push does nothing to it, and enemies with a brain do not notice it by themselves.

## Projectile

How a shot flies. Where it starts, where it goes and whom it seeks come from the [ability](ability-shots.md) that shoots it, and only an ability makes it.

| Field | Type | Default | Meaning |
|---|---|---|---|
| `speed` | number above 0 | required | Metres per second. |
| `seconds` | number above 0 | required | How long it flies if nothing stops it. |
| `radius` | number | 0 | Its size against bodies. Walls and the ground stop only its middle. |
| `gravity` | number | 0 | How fast it falls, in metres per second squared. Not for one that follows or accelerates. |
| `mass` | number | 0 | Kilograms, for the push of a hit. |
| `passesThrough` | whole number | 0 | How many bodies it goes on through after striking them. |
| `hitsAgainAfter` | seconds, above 0 | never | When it can strike the same one again. Each time counts for `passesThrough`, which it needs. With a `turnRate` it turns back to its target then. |
| `turnRate` | number | does not follow | How fast it turns towards its target, in radians per second. |
| `acceleration` | `{ "rate": n, "finalSpeed": n }` | none | Metres per second squared, and the speed that it ends at. Both required. With a `finalSpeed` of 0 it stops and hangs in the air. |
| `bounces` | object | none | How it flies on from a wall. Without it, it ends there. |

### Bounces

```json
{ "id": "globe", "projectile": { "speed": 9, "seconds": 6, "radius": 0.3, "gravity": 9.81, "bounces": { "most": 8, "elasticity": 0.7, "friction": 0.1 } } }
```

| Field | Type | Default | Meaning |
|---|---|---|---|
| `most` | whole number, from 1 | required | How often it bounces. The next wall ends it. |
| `elasticity` | number above 0, up to 1 | 1 | The share of the speed towards the surface that comes back. |
| `friction` | number from 0 to below 1 | 0 | The share of the speed along the surface that is lost. |

- `onHit` of the ability is done once, where the shot ends. Whoever shot it is not struck.
- A blow comes from where it bounced last, so somebody can be struck from [`behind`](formulas.md#names-with-a-value).
- A closed door that can be broken is struck and ends the shot. Any other is a wall.
- One with a `turnRate` turns back to its target after a bounce.
- The middle bounces, so a wide one is half in the ground as it does.
- The [cue](cues.md) `bounced` shows and plays each bounce.

## Skeletons

A body falls limp with the bones of a skeleton, in the folder `skeletons`. The tool `SkeletonWriter` makes the file from a model.

| Field | Type | Default | Meaning |
|---|---|---|---|
| `id` | id | required | The name. |
| `massKilograms` | number above 0, up to 100000 | required | The mass of the body. |
| `bones` | list, 1 to 24 | required | The bones, each after its parent. |

| Bone | Type | Default | Meaning |
|---|---|---|---|
| `name` | text | required | The bone of the model. Case counts. |
| `parent` | text | none | The bone that it hangs from. Only the first has none. |
| `radiusMeters` | number above 0, up to 100 | required | Its thickness. |
| `lengthMeters` | number, 0 to 100 | required | Its length between the round ends, along its Y axis. |
| `restPosition` | `[x, y, z]` | `[0, 0, 0]` | Where it begins, from its parent. |
| `restOrientation` | `[x, y, z, w]` | `[0, 0, 0, 1]` | How it is turned, from its parent. |
| `massShare` | number, 0.001 to 1000 | 1 | Its share of the mass. |
| `swingRadians` | number, 0 to pi | 0 | How far it swings away from rest. With `bendAxis`, how far it gives to the sides of its bend and twists. |
| `twistLeastRadians` | number, -pi to 0 | 0 | How far it twists one way. |
| `twistMostRadians` | number, 0 to pi | 0 | How far it twists the other way. |
| `bendAxis` | `[x, y, z]` of length 1 | none | The axis, in the frame of the bone, that a joint such as a knee bends about. Not together with the limits of twist. |
| `bendLeastRadians` | number, -pi to 0 | 0 | How far it bends one way. Only with `bendAxis`. |
| `bendMostRadians` | number, 0 to pi | 0 | How far it bends the other way. Only with `bendAxis`. |

A joint that a clip holds beyond its limits begins its fall as it is, and its limits are that much wider for this fall.

`SkeletonWriter` gives knees and elbows a bend. Write a skeleton without one anew. Its poses have to be written anew only if a `restOrientation` changes.

## Poses

With poses, whoever dies, goes limp or is [knocked down](staged-blows.md#knocking-somebody-down) falls on from the clip that they play. They are in the folder `poses`, and the tool `PoseWriter` makes them from a model and its clips. Make them again when a clip, the model or the skeleton changes. Without poses a body falls from the rest pose of its skeleton, and a clip that is missing counts as `stands`.

| Field | Type | Default | Meaning |
|---|---|---|---|
| `id` | id | required | The name. |
| `skeleton` | skeleton id | required | Whose poses they are. A skeleton has one definition of poses at most. |
| `posesPerSecond` | number, 1 to 240 | 30 | How many there are for a second of a clip. |
| `stands` | clip | required | The clip whose first pose counts for somebody who plays none that is here. |
| `lies` | clip | none | The clip whose last pose counts for somebody who was down. |
| `clips` | object: clip to text | required | The poses, as the tool writes them. |
