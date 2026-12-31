# List of commands

Every command that an [action](commands.md) can give, with its parameters in the order in which a [talk](commands.md#commands-in-talks) writes them. The types are [explained there](commands.md#the-types-of-parameters). One without a type is somebody, and one with "?" can be left out. The game can add more, and lacks those of parts that it does not use.

```json
[{ "command": "spawn", "what": "wolf", "count": 3, "at": "cave" },
 { "command": "push", "who": "activator", "from": "cave", "metres": 4 }]
```

Three wolves appear at the cave, and whoever set this off is thrown 4 metres away from it.

## Walking and orders

| Command | Parameters | What it does |
|---|---|---|
| `walk` | `who`, `to` place, `speed` formula?, `nearEnough` number?, `seconds` formula?, `faces` place? | They walk to the place, or beside whoever stands there. `speed` is in metres per second, and can be left out only with `seconds` or if the game knows how fast they walk. With `seconds` in its place they [arrive after so long](#a-walk-that-takes-a-given-time). With `nearEnough` a walk that gets no further within so many metres has arrived, also on this side of a closed door. With `faces` they [keep facing something](#a-walk-that-faces-something). |
| `face` | `who`, `at` place | They turn to it. |
| `jump` | `who`, `to` place, `seconds` formula, `height` formula, `windUpSeconds` formula?, `recoverySeconds` formula? | They jump there, in the middle `height` metres above the straight line. It fails if they cannot stand there. They stand for `windUpSeconds` before the takeoff and for `recoverySeconds` after the landing, see [`ore:jump-to`](order-rules.md#orejump-to). |
| `animate` | `who`, `clip` text, `seconds` formula, `times` number?, `loops` flag?, `keepsPose` flag?, `startAt` number?, `speed` formula?, `timeWarp` pairs?, `hitAt` number?, `blendInSeconds` formula?, `blendOutSeconds` formula? | They stand and play a [clip](bodies.md#clips-that-content-names) that takes so long, once or `times` times. |
| `use` | `who`, `ability` id, `target` | They use an ability once. A volume as target stands for its point. In a scene, `outcome` [decides how the blow ends](staged-blows.md). |
| `put` | `who` several, `at` place | They stand there at once, or within 3 metres if it is taken, and face as the thing does. At a point they keep their facing. For several see [below](#several-who-are-put-somewhere). |
| `talk` | `speaker`, `listener`, `text` of a talk | They [talk](talks.md), beginning at the node `text`. |

With `loops` a clip plays until another order comes, without `times`. With `keepsPose` they stay in the last pose, such as kneeling, until another order or until they go down, also after a scene. The two do not go together. A clip with `loops` is never done, so in a scene its step needs `untilMoment`, `within` or a `first`.

With `startAt` a clip begins at that second of it. With `speed` it plays so many times as fast: `seconds` and `startAt` still count in seconds of the clip, so one of 2 seconds with `speed` 2 is over after 1. `hitAt` is the second of the clip at which it counts, such as where a hand strikes the table, for an [`effectTime`](timelines.md#when-an-entry-counts).

With `timeWarp` a clip goes slower and faster by a [curve](bodies.md#a-clip-with-a-time-warp), which takes the place of `startAt`, `speed`, `times` and `loops`.

With `blendInSeconds` the body takes that long from the pose before into the clip, and 0.12 without it. With `blendOutSeconds` it takes that long from the last pose back to [how it stands](bodies.md#the-way-out-of-a-clip). The command is done before that, at the end of the clip.

### Several who are put somewhere

With a list as `who` the first of those who are there comes to the place. If all of them stand within 8 metres of the first, they keep their places to each other. Otherwise they stand side by side, the second to the right of the first and the third to the left. They are put together, so if one finds no room, nobody is put.

### A walk that takes a given time

With `seconds` the speed follows from the way and changes as they go, so whoever was held up catches up, at up to twice the speed with which they set out. Whoever would need more is late. What makes them slower or faster does not count, but whoever cannot move stands still. If they have to set out faster than the game says that they walk, the log tells both speeds.

### A walk that faces something

```json
{ "command": "walk", "who": "captain", "to": "gate", "speed": 0.8, "faces": "wolf" }
```

The captain backs away towards the gate and keeps an eye on the wolf.

- They face whoever or whatever `faces` names, also while that moves or once it is dead, and go backward or sideways as the way leads. If it is removed or in another region, they turn to where they go.
- At the end they stay turned as they are.
- They see and block what is before them as always, so whoever backs away does not see or block what is behind them.
- They are no slower backward. Give a lower `speed`.
- A body needs no clip for it, but [can have some](bodies.md#going-elsewhere-than-the-body-faces).

## Push and pull

`push` throws `who` along the ground away from a place, and `pull` towards one and never past it. The parameters are in this order:

| Parameter | Type | Default | Meaning |
|---|---|---|---|
| `who` | somebody | required | Who is thrown. |
| `from`, or `towards` of a `pull` | place | required | The place. |
| `metres` | formula | the whole way of a `pull` | How far. A `push` needs it, or `least` and `most`. |
| `least`, `most` | formulas | none | In place of `metres`: how far is drawn between them. |
| `seconds` | formula | 0.4 | How long the whole way takes. |
| `secondsPerMetre` | formula | none | In place of `seconds`. |
| `isEven` | flag | false | Whether it is as fast all the way. Otherwise it begins twice as fast. |
| `faces` | place | keeps its facing | What they turn to. |
| `fallsOverEdges` | flag | false | Whether they go on over an edge and [fall](movement.md#falls). |
| `stoppedBy` | condition of the game | none | What ends the throw, such as `stunned`. |
| `kind` | kind of push of the game | none | What kind it is. Rules can resist one kind. |
| `nearerThan` | formula | 0 | Only of `push`, with `along`: below how many metres it goes `along`. |
| `along` | somebody | none | Only of `push`: whose facing is the way from close by. |
| `nearEnough` | formula | 0 | Only of `pull`: how many metres before the place it ends. |

A scene can also [knock somebody down](staged-blows.md#knocking-somebody-down), and [`bring`](props.md#bring) a prop to somebody.

- From very close the line between two bodies points anywhere, and whoever stands at the place itself is not pushed at all without `along`. With `"nearerThan": 0.5, "along": "user"` a kick sends them where the user looks.
- In an area with `atEdge`, those at the edge go less far.
- A throw and a stun both go on. With `stoppedBy` the stun ends the throw, and whoever is over an edge by then still falls. For a throw that ends a stun, give `end_status` first.

## Lift and drop

| Command | Parameters | What it does |
|---|---|---|
| `lift` | `who`, `height` formula, `seconds` formula, `riseSeconds` formula?, `kind` of push? | Holds them in the air. The rise takes 0.3 seconds, or `riseSeconds`. `kind` is as of a `push`. |
| `drop` | `who`, `speed` formula? | Lets them fall, with a `speed` as a slam in metres per second. In a scene also a [prop](props.md#drop). |
| `carry` | `who`, `to` place | Moves whoever is held in the air, if their [`ore:lift`](movement.md#orelift) has a `moveSpeed`. That of `lift` has none. |

- Whoever is lifted can still act. To stun them too, use a [status](statuses.md) with `ore:lift` and `ore:hold`.
- `drop` ends the lift of a status, and not the status. Give `end_status` after it. `end_status` alone lets them fall too.
- `push` and `pull` throw them from the air, and they strike the first one in their way.

## Life, statuses and growth

| Command | Parameters | What it does |
|---|---|---|
| `harm` | `who`, `amount` formula, `kind` of harm?, `source`? | [Harms](harm.md#harm-without-a-blow) them. Without a `source` nobody did it, or in `things:affects` the maker of the volume. In an ability write `"source": "user"`. |
| `heal` | `who`, `amount` formula, `source`? | Heals them. The `source` is found as for `harm`. |
| `fill` | `who`, `amount` id | Fills an amount, or `life`. |
| `give_status` | `who`, `status` id | Gives a [status](statuses.md). |
| `end_status` | `who`, `status` id or kind | Ends it, or all of that kind. |
| `end_cooldowns` | `who`, `what` text | Ends cooldowns: `all`, or the id of one. |
| `gain_experience` | `who`, `attribute` id, `amount` formula | Gives experience in an attribute that grows. |
| `share_experience` | `who`, `attribute` id, `amount` formula | Splits it evenly among those of their group who can gain it: not the dead, those who are away or who do not learn. Without a group they get it alone. |

## Facts and numbers

| Command | Parameters | What it does |
|---|---|---|
| `set_fact` | `who`, `fact` id, `to` value?, `add` number? | Changes a [fact](facts.md) of an actor, also of a thing of a level. It has one of `to` and `add`. |
| `set_group_fact` | `who`, `fact` id, `to` value?, `add` number? | The same for the group of `who`. It is refused without one. |

## Things and spawners

| Command | Parameters | What it does |
|---|---|---|
| `move` | `thing`, `position` text | A [mechanism](things.md#thingsmechanism) goes to this position. |
| `lock`, `unlock` | `thing` | Locks or unlocks what can be used. |
| `start`, `stop` | `thing` | Starts or stops a cycle or a [spawner](spawners.md). |
| `start_by` | `thing`, `by` | Starts a spawner for somebody. |
| `spawn_from` | `thing`, `count` formula | A spawner makes so many now, also a stopped one. It is refused if that is more than there can be. |
| `spawn` | `what` entity id, `count` formula, `at` somebody | Makes entities beside a thing, facing as it does. Items lie around it. A body without room within 5 metres is not made. |
| `drop_loot` | `table` id, `at` somebody, `for`? | Lets the items of a [loot table](loot.md) fall there. `for` is its `killer`, and without it what the table reads of the `killer` is 0. Names without a role read `at`, which has to be awake. |
| `remove` | `who` | Takes a person or a thing out of the world. They do not die of it, so nothing drops. A thing of a level that `respawns` comes back. |
| `hide` | `who` several, `inTheWay` flag?, `targetable` flag? | [Hides](things.md#thingshidden) them. With `inTheWay` false others walk through them, and with `targetable` false only their group can notice or strike them. A scene shows them again at its end, at `release`, and after the round of a `repeat` in which it hid them. |
| `show` | `who` several | Ends every `things:hidden` that they have, also one of their definition. |

## Items

| Command | Parameters | What it does |
|---|---|---|
| `give_item` | `who`, `item` id, `count` formula?, `dropsIfFull` flag? | Makes one, or `count` of them, in their hands. They fill the piles that `who` carries first. With `dropsIfFull` all of it lies beside them if there is no room. |
| `take_item` | `who`, `item` id or mark, `count` formula?, `fromGroup` flag?, `leavesWorn` flag? | Takes one, or `count` of them, out of the world, also from a bag. With `fromGroup` the others of their group give too, after `who`. What somebody wears goes last, and with `leavesWorn` not at all. |
| `upgrade_item` | `who`, `item` id or mark | Raises one that `who` has by [one rarity](item-modifiers.md#raising-an-item). Of several it takes one that can be raised, and what they wear first. |

- Both do all or nothing. `give_item` is [refused](refusals.md) if there is no room or `who` is away, and `take_item` if there are not enough.
- A refusal ends a talk. So write `dropsIfFull`, and ask with [`group_item_count` or `group_unworn_count`](formulas.md#functions) before a `take_item`.
- `give_item` gives one pile, so `count` is at most the `stack` of the item.
- A bag with something in it is not taken.

```json
[{ "command": "take_item", "who": "listener", "item": "wolf_pelt", "count": 5, "fromGroup": true },
 { "command": "give_item", "who": "listener", "item": "fur_cloak", "dropsIfFull": true }]
```

The party hands over five pelts, and the listener gets a cloak for them.

## Triggers, scenes and signals

| Command | Parameters | What it does |
|---|---|---|
| `turn_on`, `turn_off` | `trigger` id | Turns a [trigger](triggers.md) on or off. Off, it forgets what has happened. What it has fired already is still done, and still counts for its `times`. |
| `signal` | `thing`, `by`, `whenAwake` flag? | Says that `by` has set `thing` off, for triggers and scenes to hear. With `whenAwake` it [waits](commands.md#a-signal-that-waits). |
| `play` | `scene` id, `activator`?, `origin` place?, `facing` number? | Plays a [scene](scenes.md), with `origin` [elsewhere](scene-actors.md#a-scene-that-is-played-elsewhere) than it was written. |
| `stop_scene` | `scene` id, `activator`? | Breaks it off, or only the play of this `activator`. |

## The hour and the day

Only in a game with a [clock](clock.md).

| Command | Parameters | What it does |
|---|---|---|
| `pass_time` | `hours` formula | So many hours pass at once, more than 0. See [what happens then](clock.md#commands). |
| `pass_time_until` | `hour` formula | Time passes at once until it is this hour, from 0 to below 24, today or tomorrow. |
| `set_hour` | `hour` formula | It is this hour of the same day, and nothing of the time between happens. |
| `start_clock`, `stop_clock` | | The clock runs on, or stands still. |

## Regions

| Command | Parameters | What it does |
|---|---|---|
| `uncover` | `region`, `floor`? | Uncovers the [explored ground](pieces.md#explored-ground) of a region whole, such as for a map that somebody bought. With a `floor` only that one. The region need not be there. |

## Party and brains

| Command | Parameters | What it does |
|---|---|---|
| `recruit` | `who`, `into`, `to` (`party`, `reserve`)? | They [join](party.md#joining) the group of `into`, or its reserve. Both have to be in the world. |
| `dismiss` | `who`, `to` (`world`, `home`, `reserve`)? | They [leave](party.md#leaving) and stay there, go home or go into the reserve, as soon as no talk or scene holds them. |
| `rejoin` | `who` thing of a level, `into` | They come out of the [reserve](party.md#the-reserve). |
| `stance` | `who`, `to` stance id?, `alone` flag? | Their group has this [stance](stances.md). With `alone` only they have it, and without `to` they go back to that of the group. |
| `change_threat` | `who`?, `of`?, `factor` formula?, `add` formula?, `shareOfGreatest` formula? | Changes how much of a [threat](ai-threat.md) `of` is to `who`. |
| `change_mood` | `who`, `mood` id, `add` formula or `to` formula, `by`?, `status` id?, `diminishesBy` formula? | Raises or calms a [mood](moods.md#the-command-change_mood). |
| `begin_beats` | `who` | Their next beat comes now. |
| `autocast` | `who`, `ability` id, `on` flag | They use the ability [by themselves](ai-abilities.md#what-a-player-switches-on), or no more. |

## Sounds and shakes

| Command | Parameters | What it does |
|---|---|---|
| `play_sound` | `sound` text, `at` place?, `volume` number or range?, `pitch` number or range? | Plays a [sound](cues.md#sounds-without-a-cue), without `at` from nowhere. |
| `shake_camera` | see below | Shakes the camera. |

### Shakes of the camera

| Parameter | Type | Default | Meaning |
|---|---|---|---|
| `strength` | formula | required | By how many degrees it turns at most. 0 for a shake that only moves. |
| `seconds` | formula | required | How long it takes to fade. |
| `at` | place | everywhere | Where it comes from. |
| `reach` | number | any distance alike | Up to how many metres it is felt, less and less. Needs `at`. |
| `innerReach` | number below `reach` | 0 | Up to here it is felt in full. Needs `reach`. |
| `measuredFrom` | `camera`, `focus` | as the game says | From where the distance counts. The focus is whom the camera follows. Needs `reach`. |
| `move` | `[x, y, z]`, each from 0 | none | By how many metres the camera moves along each axis. |
| `axes` | `camera`, `world` | `camera` | Whose axes those of `move` are. Needs `move`. |
| `swells` | whole number, from 1 | strongest at once | How often it swells and dies away, each time weaker. |

Several shakes add up, and a save does not keep them. A rumble that is felt in full up to 10 metres:

```json
{ "command": "shake_camera", "strength": 0, "seconds": 2, "at": "gate", "reach": 20, "innerReach": 10, "move": [0, 0.2, 0], "axes": "world", "swells": 1 }
```
