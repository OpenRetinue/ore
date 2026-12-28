# Props of a scene

A prop is a thing that a [scene](scenes.md) hands from one to another: an arrow that is caught, a ball of light over a palm, a sword that is thrown over. It is a role with `what` for an [entity](entities.md) that has no `body`, no `volume` and no group, or one that [stands for a weapon](#a-weapon-that-somebody-wears). The [code of the game](../programming/getting-started.md#what-to-add-next) adds that.

```json
{ "id": "duel", "roles": {
    "captain": {}, "raider": {}, "mage": {},
    "arrow": { "what": "arrow" },
    "ball": { "what": "ball_of_light" },
    "sword": { "what": "sword_prop", "on": { "of": "captain", "bone": "hand_r" } }
  },
  "steps": [{ "timeline": { "seconds": 9, "entries": [
    { "effectTime": 2, "moment": "caught", "command": "use", "who": "raider", "ability": "shot", "target": "captain",
      "outcome": "stays", "at": { "of": "captain", "bone": "hand_l" }, "as": "arrow" },
    { "effectTime": "caught + 2", "command": "bring", "who": "arrow", "to": "raider", "seconds": 0.5, "outcome": "hit", "harm": 10 },
    { "time": 4.5, "command": "bring", "who": "ball", "to": { "between": [{ "of": "mage", "bone": "hand_l" }, { "of": "mage", "bone": "hand_r" }] }, "scale": 0 },
    { "time": 4.6, "command": "bring", "who": "ball", "scale": 1, "seconds": 3 },
    { "time": 8, "command": "drop", "who": "sword" }
  ] } }] }
```

The captain catches an arrow and throws it back, a ball grows between the hands of the mage, and the sword falls to the ground.

| Role | Type | Default | Meaning |
|---|---|---|---|
| `what` | id of an entity | required without `standsFor` | What it is. The game shows it by this id. |
| `standsFor`, `of` | name of a [slot](equipment.md), and a role | none | In place of `what`: it stands for what they [wear there](#a-weapon-that-somebody-wears). |
| `on` | [place on a body](#places-on-a-body) | none | Where it is at the beginning. |
| `at` | point | none | The same, for a point of the level. |

- With neither `on` nor `at` it is seen once a step brings it.
- It goes along with whoever has it, and is not seen while they are away or gone.
- Nobody can take it, hit it or walk into it. The camera cannot look at it: name who has it. People can, with a [`gaze`](scene-bodies.md#who-looks-at-whom), and [reach](scene-bodies.md#a-hand-that-stays-on-something) for it.
- However the scene ends, the prop is gone before `afterwards`.
- Only `bring`, `drop` and the `as` of a [shot that is caught](#a-shot-that-is-caught) take a prop.

## Places on a body

| Place | Where it is |
|---|---|
| `"captain"` | In the middle of their body. |
| `{ "of": "captain", "bone": "hand_r" }` | At this bone of their model, and turned as it is. |
| `[x, y, z]` | At this point of the level. |
| `{ "between": [place, place], "share": 0.5 }` | Between two of the above, and along with both. `share` says how far from the first to the second, from 0 to 1, and is 0.5 without it. |
| `{ "of": "captain", "forward": 0.6, "right": 0.2, "up": 0.1 }` | So many metres from the middle of their body, by the way they face. Below 0 it is behind them, to their left or below. One of the three is enough. |

The rules of the game do not know the model. For them a bone is at the [attachment point](entity-bodies.md#attachment-points) of the same name, or else at three quarters of the height.

## `bring`

| Parameter | Type | Default | Meaning |
|---|---|---|---|
| `who` | prop | required | What is brought. |
| `to` | place on a body | where it is | Where it goes. |
| `seconds` | number | 0 | How long it is on its way, and how long its size changes. With 0 it is there at once. |
| `height` | number | 0 | How many metres above the straight line it is in the middle of the way. |
| `scale` | number | as it is | How large it is then, as a share of its usual size. With 0 it is not seen. |
| `outcome` | `stays`, `hit`, `missed` or `blocked` | `stays` | What happens when it arrives. |
| `harm` | formula | none | How much life it takes. Only with `hit`. |
| `source` | somebody | whoever has it | From whom the blow is. Only with an `outcome` other than `stays`. |

- It needs `to` or `scale`.
- A step does not wait for it. With [`effectTime`](timelines.md#when-an-entry-counts) it arrives at that second.
- A prop whose entity has a [`projectile`](entity-bodies.md#projectile) points the way it flies, with its +Z axis, also along the arc of a `height`. It stays so where it arrives, and begins a fall from there so. Any other keeps the turn that it had or takes that of whoever has it.
- It arrives at whoever it goes to, also if they walk meanwhile, and nothing stands in its way.
- With another `outcome` than `stays` it is a [staged blow](staged-blows.md) and ends as a [shot](staged-blows.md#shots) does: after `hit` it is not seen until it is brought again, and after `blocked` it lies on the ground. It needs `seconds` above 0, and `to` is somebody or their bone.

## `drop`

The prop falls to the ground below it and stays there.

| Parameter | Type | Default | Meaning |
|---|---|---|---|
| `speed` | formula | 0 | How fast it falls at first, in metres per second. |
| `turnRate` | number | 2 | Only for one that falls as a body: how fast it turns at first, in radians per second. |

## A prop that falls as a body

With `falls` in its entity a prop turns as it falls, strikes the ground, bounces, slides and comes to rest on what is there.

```json
{ "id": "sword_prop", "falls": { "size": [0.12, 0.04, 1], "center": [0, 0, 0.4], "elasticity": 0.3, "friction": 0.4 } }
```

| Field | Type | Default | Meaning |
|---|---|---|---|
| `size` | `[x, y, z]`, each above 0 | required | The box as which it falls, in metres along the axes of its model. |
| `center` | `[x, y, z]` | `[0, 0, 0]` | Where the middle of the box is, from the origin of the model, such as the grip of a sword. |
| `elasticity` | number, 0 to 1 | 0.3 | The share of the speed towards the surface that comes back. |
| `friction` | number from 0 | 0.4 | The coefficient of friction. A strike at 45 degrees loses this share of the speed along the surface. |

- It counts for `drop` and for a `bring` that is `blocked`. A prop that [stands for a weapon](#a-weapon-that-somebody-wears) takes it from the item.
- `turnRate` turns it about the level axis across its longest side, so that the end towards the plus of that side goes down first. Below 0 the other end does.
- It begins turned as it was.
- The rules do not know how a bone is turned. What hangs on one, or came from there, begins turned as its bearer faced, unless it [points the way it flew](#bring), with the axes of its model as theirs. In the picture it comes from the hand to that within 0.15 seconds.
- It strikes the ground, closed doors and all else that stops shots. It passes through people and other props.
- `elasticity` holds for each corner that strikes. One end that strikes alone comes back up to 0.1 faster than it says. Below 0.5 metres per second nothing bounces.
- The [cue](cues.md) `bounced` shows and plays each strike of at least 1 metre per second, but not two within 0.1 seconds.
- It lies still once it has hardly moved for a quarter of a second, and after 8 seconds in any case. If it falls 100 metres deep, it is gone.
- At most 16 fall so at a time. Any other falls as without `falls`.

No entry can name the moment at which it lies still. The same drop on the same ground falls alike each time, so read the second off once: the [list of events](../programming/previewing-scenes.md) has a line `rest` for it. Then write it from the moment of the drop, such as `"time": "dropped + 1.8"`.

## A weapon that somebody wears

```json
{ "id": "disarmed", "roles": { "captain": {}, "raider": {}, "sword": { "standsFor": "main_hand", "of": "captain" } },
  "steps": [{ "timeline": { "seconds": 6, "entries": [
    { "effectTime": 1, "command": "bring", "who": "sword", "to": { "of": "raider", "bone": "hand_r" }, "seconds": 0.6, "height": 0.8 },
    { "effectTime": 4, "command": "bring", "who": "sword", "to": "captain", "seconds": 0.6 }
  ] } }] }
```

The sword of the captain flies into the hand of the raider, and back.

- It looks like the item, and is in the hand of its wearer until `bring`, `drop` or `on` takes it from there.
- The item never leaves its wearer. While the prop is away, their body is only shown without it, in the [stance](bodies.md) for what else they hold. A shield stays in sight only if that stance has a bone for it in `holds`.
- `bring` with its wearer as `to`, without a bone, puts it back into their hand. With a bone it hangs there as a prop, and they are still shown as unarmed.
- However the scene ends, they have it in their hand again.
- By the rules they have it all the time. With a blow by hand meanwhile they are seen to strike without it, by the clips of that stance, and harm and [cues](cues.md) are those of the weapon.
- Whoever gets the prop is not armed by it: they keep their own stance and their own weapon. A clip for them is an entry of its own, with `animate`.
- If nothing is in the slot as the scene begins, or only something in a set of weapons that is not in use, the prop is not seen. All else happens as written, and the log says it once.

## A shot that is caught

With `"outcome": "stays"` the shot of the command [`use`](staged-blows.md) becomes a prop.

| Parameter | Type | Default | Meaning |
|---|---|---|---|
| `as` | prop | required | The prop that flies and stays. What the ability shoots is not seen. |
| `at` | place on a body | the middle of the target | Where it stays. |

The prop is turned as with [`bring`](#bring). It stays at its place on somebody also while they fall and lie, such as by a `knock_down` at the same moment.

Nobody is struck by it, and there is no cue. For the catch itself add an `animate` whose `hitAt` is at the same moment.
