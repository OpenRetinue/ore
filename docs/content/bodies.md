# Bodies

A body says how a kind of body is shown: its model, its size and its clips. Write bodies in the folder `bodies`. The folder is optional. The names of models, clips and bones are those of the game.

```json
[
  { "id": "human", "scene": "res://bodies/human.tscn", "height": 1.8,
    "stances": {
      "sword": {
        "marks": ["sword"], "holds": { "sword": "hand-r" },
        "idle": "idle-sword", "walk": { "clip": "walk", "speed": 1.4 }, "run": { "clip": "run", "speed": 4.5 },
        "attack": [{ "clip": "slash-left", "hitAt": 0.25 }, { "clip": "slash-right", "hitAt": 0.25 }],
        "actions": { "spell": { "clips": [{ "clip": "cast", "hitAt": 0.6 }], "enter": "raise", "hold": "channel" } }
      },
      "unarmed": {
        "idle": "idle", "walk": { "clip": "walk", "speed": 1.4 }, "run": { "clip": "run", "speed": 4.5 },
        "attack": [{ "clip": "punch", "hitAt": 0.3 }],
        "dead": "fall", "getUp": "get-up", "thrown": "thrown", "reactions": { "flinch": "hit" }
      }
    } }
]
```

Somebody who holds an item with the mark `sword` stands and strikes as in `sword`, and anybody else as in `unarmed`. Both fall in the same way, since `sword` takes over what it lacks.

## Fields

| Body | Type | Default | Meaning |
|---|---|---|---|
| `id` | id | required | Its name. The game says which body somebody has. |
| `scene` | text | required | The model. |
| `height` | number, above 0 | required | How high it is drawn, in metres. The model is scaled to it. |
| `ownClips` | boolean | false | Whether its clips are in its own scene, as for an animal, and not those that the bodies share. |
| `gaze` | gaze | none | The bones with which it looks at somebody, see [gaze](#gaze). A body without it does not. |
| `arms` | arms | none | The arms with which it reaches for something, see [arms](#arms). A body without it does not. |
| `strafe` | strafe | none | The bones with which its legs turn to where it goes while it [faces something else](#going-elsewhere-than-the-body-faces). |
| `stances` | table of stances | required | Its ways of standing, by a name of your choice. At least one, and one of them without `marks`. |

| Stance | Type | Default | Meaning |
|---|---|---|---|
| `marks` | list of marks | none | The body takes this stance when it holds an item with one of them. The first stance that fits counts, and one without marks is for all else. Items in a set of weapons that is not chosen do not count. No check finds a mark that nothing has. |
| `holds` | table | none | The bone in which an item is held, by the mark of the item. The first of its marks that is here counts. A bone holds one item. |
| `idle` | clip | required | Standing. |
| `walk` | speed clip | required | Walking. |
| `run` | speed clip | `walk`, faster | Running. Its `speed` is above that of `walk`. |
| `sprint` | speed clip | `run`, faster | Faster than running. Its `speed` is above that of `run`, which it needs. |
| `walkBack` | speed clip | the gait in reverse | Walking backward while the body [faces something](#going-elsewhere-than-the-body-faces). |
| `walkLeft`, `walkRight` | speed clips | the other one in reverse | Walking to its left and to its right while it faces something. |
| `attack` | list of action clips | none | The clips of actions that nothing in `actions` fits, used in turns. |
| `actions` | table of action sets | none | The clips of single actions, by the swing of the weapon, or by the id or a mark of the ability. |
| `dead` | clip | none | Falling, played once and held. |
| `getUp` | clip | none | Getting up after lying or a throw. |
| `thrown` | clip | none | Being thrown or falling, fitted to the time in the air. |
| `aloft` | clip | the middle of `thrown` | Being [held in the air](movement.md#orelift), repeated. |
| `jump` | clip or jump clip | `thrown` | A jump, fitted to the time in the air. |
| `land` | clip | none | Landing after a jump. It is not played if `jump` has `landingAt` and the jump a recovery. |
| `reactions` | table | none | The clips that [cues](cues.md) and the command `animate` ask for, by the name that they use. |

| Speed clip | Type | Default | Meaning |
|---|---|---|---|
| `clip` | text | required | The clip. |
| `speed` | number, above 0 | required | How many metres a second the feet cover in the clip at its own rate, at the size of the model. |
| `stepsAt` | list of numbers | none | The seconds of the clip in which a foot comes down, rising. The [list of a scene](../programming/previewing-scenes.md#list) has a line for each. |

| Action clip | Type | Default | Meaning |
|---|---|---|---|
| `clip` | text | required | The clip. |
| `hitAt` | number | required | The second of the clip in which the blow lands, the arrow leaves or the spell is let go. |
| `recover` | text | none | The clip from the end of the first one back to standing. |

| Jump clip | Type | Default | Meaning |
|---|---|---|---|
| `clip` | text | required | The clip. |
| `takeoffAt` | number, 0 or more | 0 | The second of the clip in which the feet leave the ground. What comes before is fitted to the `windUpSeconds` of [the jump](order-rules.md#orejump-to). |
| `landingAt` | number, above `takeoffAt` | the end | The second of the clip in which the feet are on the ground again. What comes after is fitted to the `recoverySeconds`. |

| Action set | Type | Default | Meaning |
|---|---|---|---|
| `clips` | list of action clips | none | The clips of the effect, used in turns. A set without them counts as not there. |
| `enter` | text | none | The clip that raises the body first. Left out if the wind-up is too short for it. |
| `hold` | text | none | The clip that is repeated between `enter` and the clip of the effect. Without `enter` it never plays. |

## Gaze

```json
"gaze": { "chest": "spine_03", "neck": "neck_01", "head": { "bone": "Head", "yawRadians": 0.8 } }
```

A body with `gaze` can look at somebody or at a place while it stands, walks or does something else. A [scene](scene-bodies.md#who-looks-at-whom) or the game says whom it looks at.

| Gaze | Type | Default | Meaning |
|---|---|---|---|
| `chest` | gaze bone | none | A bone of the upper body. The arms turn with it. |
| `neck` | gaze bone | none | The neck, which hangs on the chest. |
| `head` | gaze bone | required | The head, which hangs on both. |
| `eyes` | list of gaze bones | none | The eyes, if the model has bones for them. They go first and quickly. |
| `waitSeconds` | number, 0 to 2 | 0.15 | How long head, neck and chest wait before they turn to another target. |
| `lagSeconds` | number, 0 to 2 | 0.25 | How far the head is behind a target that moves evenly. With more it sets off and arrives more softly. |
| `mostRadiansPerSecond` | number, above 0 | 3 | How fast the head turns at most. A large turn takes longer than a small one. |
| `letsGoRadians` | number, above 0 to 2.1 | 1.75 | How far to the side of the body it lets go of a target. |

| Gaze bone | Type | Default | Meaning |
|---|---|---|---|
| `bone` | text | required | The bone. It can stand alone, as `"head": "Head"`. |
| `share` | number, 0 to 1 | see below | How much of the turn that is still missing this bone takes. |
| `yawRadians` | number, 0 to pi | see below | How far it turns to each side at most. |
| `pitchRadians` | number, 0 to pi / 2 | see below | How far it turns up and down at most. |

| Default | `share` | `yawRadians` | `pitchRadians` |
|---|---|---|---|
| `chest` | 0.2 | 0.35 | 0.15 |
| `neck` | 0.4 | 0.5 | 0.3 |
| `head` | 1 | 0.9 | 0.6 |
| `eyes` | 1 | 0.4 | 0.25 |

- The bones turn in this order: chest, neck, head, eyes. Each takes its share of what those before it have left. Somebody stands 1 radian to the side: the chest takes 0.2 of it, which is 0.2 and leaves 0.8. The neck takes 0.4 of that, which is 0.32 and leaves 0.48. The head has the share 1 and takes the rest.
- A bone that comes to its limit leaves more for the next one. If the head comes to its own, it stays there and the eyes go on. Neck, head and eyes get slower over the last fifth before their limit.
- The turn is added to the clip. A head that the clip bows still finds its target, and one that looks there already is not turned.
- In the rest pose of the model, the head and the eyes have to look to where the body faces.
- What is further to the side than `letsGoRadians` is let go, by default at 100 degrees, which is as far as chest, neck and head turn together. It is looked at again from 0.92 of that angle, by default 92 degrees. Set it lower for a body whose bones turn less.
- The wait is for another target. One that moves is followed without it.
- Each body waits up to 30 % less or longer and turns up to 15 % faster or more slowly than its data says, always by the same amount, so that a group does not turn its heads in one move.
- In an action and in a clip of `animate` the chest does not turn, unless the `gaze` of a [scene](scene-bodies.md#who-looks-at-whom) or the game says how much of the turn it takes, which then counts in place of its `share`. Whoever lies, gets up or is in the air does not look at anything.

A heavy body turns its head late and slowly:

```json
"gaze": { "neck": "neck_01", "head": "Head", "waitSeconds": 0.4, "lagSeconds": 0.6, "mostRadiansPerSecond": 0.8, "letsGoRadians": 1.4 }
```

## Arms

```json
"arms": {
  "left": { "upper": "upperarm_l", "lower": "lowerarm_l", "hand": "hand_l" },
  "right": { "upper": "upperarm_r", "lower": "lowerarm_r", "hand": "hand_r" }
}
```

A body with `arms` can hold a hand to a place, a thing or somebody while it stands, walks or does something else. A [scene](scene-bodies.md#a-hand-that-stays-on-something) or the game says to what.

| Arms | Type | Default | Meaning |
|---|---|---|---|
| `left`, `right` | arm | none | An arm that reaches. At least one of them. |

| Arm | Type | Default | Meaning |
|---|---|---|---|
| `upper` | bone | required | From the shoulder to the elbow. |
| `lower` | bone | required | From the elbow to the wrist. |
| `hand` | bone | required | The hand. Its palm is found from the bones of the fingers below it. |

- In the rest pose of the model the arms have to hang or be spread, with the palms to the body or to the ground.
- The elbow points down if the arm goes ahead, back if it hangs, and ahead if it goes up.
- What is too far away is pointed at, with an arm that is nearly straight.
- What is behind the body, or far across it on the other side, is let go.
- In an action, in the air, and while they lie or get up, the hand lets go. It comes back afterwards.
- The hand stays on what moves. If that jumps to another place, the hand goes over softly.
- A chest that turns with a [gaze](#gaze) takes the shoulder along, and the hand stays where it is.
- What the hand holds goes with it. Blows and boxes do not follow it.

## What a stance takes over

- A stance without `attack`, `dead`, `getUp`, `thrown`, `aloft`, `jump` or `land` takes it from the first stance that has one.
- `actions` and `reactions` of all stances count together. For a name that several have, the present stance wins.

## What is shown

The first of these that holds is shown:

1. dead, or down but alive: `dead`
2. in the air: `thrown`, `jump` or `aloft`
3. standing before or after a jump: `jump`, if its clip has a part for that
4. using an ability: `actions` or `attack`
5. a clip that content names, by `animate`
6. `idle`, `walk`, `run` or `sprint`

In the air, a body without a clip for it goes on with the one that it was showing.

- Of `actions`, the [swing](items.md#swings) of the weapon comes first, then the id of the ability, then its marks in their order.
- Without `windUpSeconds` a jump begins its clip at `takeoffAt`, and without `recoverySeconds` it ends it at `landingAt`. Without `takeoffAt` the body stands during the wind-up. Without `landingAt` it plays `land` at the speed of the clip after the landing, and then stands.
- When somebody who was held in the air is put down without a fall, there is no `getUp`.
- The clip of an action is stretched so that `hitAt` falls on the effect. It waits there while the action lasts, unless the [swing](items.md#several-blows-in-one-swing) has more blows, which the clip goes on to show. The rest is never played slower than the clip itself. So each later blow is shown at its moment only if `lasts` and `recovery` together are as long as the rest of the clip.
- Each body begins `idle` at another point of the clip, and at the same one each time that it comes to stand. People who appear together do not move in step.
- `idle`, `walk`, `run`, `sprint` and the other `walk` clips have to begin with the same foot. Nothing checks this.
- A body whose entity has `ragdoll` as the `kind` of its [`death`](entities.md#death) falls by its bones in place of `dead`. Its model needs bones of the same names, or `dead` is shown.
- For clips that bodies share, the model needs a hip bone of the same name.

## Going elsewhere than the body faces

Somebody can face one thing and go another way, by a [walk with `faces`](command-list.md#a-walk-that-faces-something) or an [`ore:face`](movement.md#oreface) with `turnsWalkers`.

- The clip that goes nearest to the way is played: forward, the same in reverse, or `walkBack`, `walkLeft` and `walkRight` if the stance has them. It changes only when another one fits better by 20 degrees.
- With `strafe` the hips turn the legs to the way, as far as the clip does not go there and by at most 60 degrees, and the spine turns back by as much, so that chest and head go on facing. Without it, and without a clip for either side, the feet of somebody who goes sideways slide.
- There are no such clips for running, so at that speed the feet go faster.

```json
"strafe": { "hips": "pelvis", "spine": ["spine_01", "spine_02"] }
```

| Strafe | Type | Default | Meaning |
|---|---|---|---|
| `hips` | bone | required | The bone from which the legs and the spine hang. |
| `spine` | list of bones | required | Bones of the spine from the lowest up, at least one. Each turns back by an equal part. |

## Clips that content names

- The command [`animate`](command-list.md) and cues name a clip. A name in `reactions` comes first, and otherwise it is the name of the clip itself. For a cue with `on` it has to be in `reactions`.
- `animate` fits the clip to its `seconds`. If the body has no such clip, it stands there for that time, and the log says so once.
- A reaction plays only while the body stands or walks. While one plays, others are left out. One longer than 0.5 seconds plays only while the body stands, and ends when it walks off or another reaction comes. A `getUp` or `land` of that length ends when it walks off too.
- The clip of a cue with `while` is repeated in place of `idle`. Of several, the one that began last is shown.

## A clip with a time warp

```json
{ "effectTime": 5, "moment": "thrown", "command": "animate", "who": "fighter", "clip": "throw", "seconds": 1.5, "hitAt": 0.6,
  "timeWarp": [[0, 0], [0.7, 0.12], [1.2, 0.6], [1.8, 0.85]], "blendInSeconds": 0.4, "keepsPose": true }
```

The fighter winds up slowly, throws ever faster, and stands still 1.8 seconds after the beginning, before the end of the clip.

- Each pair is a second since the beginning and the second of the clip that is shown then. The first pair begins with 0, the first number rises, and the second never falls.
- Between two pairs the time goes on a smooth curve. Two pairs with the same second of the clip hold it.
- The clip is over with the last pair, and `keepsPose` holds what is shown then.
- `seconds` is the length of the clip, and `hitAt` one of its seconds, as without the curve.
- `blendInSeconds` counts from the pose that the body had, also from that of another clip. For the same clip with the same `seconds` right after itself it does nothing.

## The way out of a clip

```json
{ "time": "hit - 0.2", "command": "animate", "who": "fighter", "clip": "block", "seconds": 0.8, "keepsPose": true, "blendOutSeconds": 0.9 },
{ "time": "hit + 2", "command": "face", "who": "fighter", "at": "archer" }
```

The fighter blocks, stays in the last pose until 2 seconds after the hit, and then takes 0.9 seconds back to `idle`.

- `blendOutSeconds` of `animate` counts from the last pose that is shown, and `speed` does not change it. The way begins and ends softly.
- A pose that is kept ends with the next order, such as a `face` to whom they face already. `untilMoment` does not end it.
- The body returns to how it stands then: `idle`, the clip of a cue with `while`, or a clip of `animate` with `loops` that follows.
- If they walk off, act or play another clip meanwhile, the rest of the way takes 0.12 seconds at most.
- A body that is put elsewhere or comes into view has no way out.
