# Staged blows

A blow whose end a [scene](scenes.md) decides. In a fight the rules of the game say whether a blow hits. A duel that is told needs one that misses at the third second, whatever the numbers of both say. It is written with `outcome` in the command [`use`](command-list.md#walking-and-orders), if the [code of the game](../programming/getting-started.md#what-to-add-next) adds that.

`timelines/duel.json`

```json
[
  { "id": "duel", "seconds": 5, "entries": [
    { "effectTime": 1, "moment": "first", "command": "use", "who": "raider", "ability": "slash", "target": "captain", "outcome": "missed" },
    { "effectTime": 2.2, "moment": "second", "command": "use", "who": "captain", "ability": "slash", "target": "raider", "outcome": "blocked" },
    { "effectTime": 3.5, "moment": "third", "command": "use", "who": "raider", "ability": "slash", "target": "captain", "outcome": "hit", "harm": 10 },
    { "time": "third", "command": "animate", "who": "captain", "clip": "flinch", "seconds": 0.6 }
  ] }
]
```

| Parameter | Type | Default | Meaning |
|---|---|---|---|
| `outcome` | `hit`, `missed`, `blocked`, `returned` or `stays` | none | How the blow ends. Without it the rules of the game decide. |
| `harm` | formula | none | How much life it takes, read as the user begins. Only with `hit`, and with `returned` from whoever it strikes on its way back. |
| `by` | number | 0.1 | How many metres beside the body it passes. Only with `missed`, and with `returned` how many metres before the body it turns, 0 without it. |
| `to` | somebody | the user | Whom it strikes on its way back. Only with `returned`. |
| `backSeconds` | number | by the speed of the shot | How long it flies back. Only with `returned`. |
| `as`, `at` | [prop, place](props.md#a-shot-that-is-caught) | none | What stays, and where. Only with `stays`. |

## What is different from a real blow

- They need not know the ability, and it costs nothing and has no cooldown. The target can be a friend, or a thing without life.
- Nobody is harmed without `harm`. With it, the harm has no kind, so no resistance to one counts, and it can kill.
- What the ability does beside its strike, such as a status, does not happen.
- For everybody else it is no blow: nobody becomes an enemy, and triggers, quests and reactions do not hear of it. They do hear of `harm`.
- What the user was doing ends, also a blow that has begun in a real fight. Harm does not break off a staged blow, but another order and the death of the user do.
- If the target is dead, away or gone by then, nothing is struck.

It is only for the steps and timelines of a scene, not for `afterwards`, and only for an ability that has a `strike` or a `shoot` from its user.

## When it lands

With [`effectTime`](timelines.md#when-an-entry-counts) the blow ends at that second exactly. The wind-up becomes a little longer or shorter for it if the swing that was drawn takes another time than usual.

## Shots

An ability that shoots looses one shot, whatever its `count`. It arrives at the target at its second, also if the target walks or runs meanwhile.

| `outcome` | What the shot does |
|---|---|
| `hit` | It is gone where it meets the body. |
| `missed` | It passes beside the body, and flies on until it meets something solid, for 2 seconds at most. |
| `blocked` | It bounces off and falls to the ground. |
| `returned` | It turns at the body, or `by` metres before it at a ward, and flies to whoever loosed it or to whom `to` names, whom it hits. |
| `stays` | It stays where it arrives as a [prop](props.md#a-shot-that-is-caught), such as in a hand that catches it. |

- Nothing stands in its way: it flies through others and through walls. A wall between the two is in the log.
- It arrives also if whoever loosed it goes down meanwhile. If the scene ends or is skipped, it is gone.
- With `returned`, `effectTime` is when it turns, and it arrives `backSeconds` later. With `"moment": "turned"` and `"backSeconds": 0.5`, an entry at `"turned + 0.5"` begins as it arrives.
- `onHit` of the ability does nothing. Whatever else is to happen there is an entry at the same moment.
- The game shows it by its own means, see [the parts of the host](../programming/godot-parts.md).

## Knocking somebody down

```json
{ "time": "third", "command": "knock_down", "who": "captain", "from": "raider", "metres": 2 }
```

They are thrown away from the place and fall limp, unharmed and whatever they resist: on their back if the blow comes from the front, and on their face if it comes from behind. They stand up again after their time in the air and `downSeconds`.

| Parameter | Type | Default | Meaning |
|---|---|---|---|
| `who` | somebody | required | A role of the scene. |
| `from` | place | required | Where the blow comes from. Whoever stands at the place itself falls backwards. |
| `metres` | formula | 1 | How far they are thrown, give or take some tenths of a metre for whoever has a skeleton. |
| `height` | formula | as `seconds` need | How far their hips rise above where they were, or the feet of whoever has no skeleton. |
| `seconds` | formula | 0.4 | How long they are in the air. Not together with `height`, which decides it. |
| `downSeconds` | formula | 2 | How long they lie after that, before they stand up. |

- Whoever has a skeleton is off their feet at once, and about on time on the ground. `seconds` from 0.3 to 0.8 count: below that nobody falls faster, and above it nobody flies longer without a `height`. A throw of more than 3 metres takes longer than a short `seconds` says. After a throw of 1 metre or less their feet drag, and they lie some tenths of a second later.
- With `height` they fly up and away, as from a blast, and with 0 `metres` straight up. For a body of 1.8 m, a `height` of 0.5 takes 0.9 s until they are on the ground, 2 takes 1.4 s and 4 takes 1.9 s. It has no upper limit. Whoever is thrown far and low is fast, and slides on for a metre or two.
- What they were doing ends. A step waits until they stand again, and a timeline that ends before lets them stand up then.
- An order that they get meanwhile, such as `face`, is lost. Give it once they stand.
- Whoever is killed at the same moment, or while they fly, flies on as thrown and stays down. Write `knock_down` before a command that kills them at the same time, since a step for the dead is left out. For somebody living who is to stay down, play a clip with `keepsPose` afterwards.
- After a [skip](timelines.md#after-a-skip) they stand where they were before it. If it matters, `put` them to the right place in `afterwards`.
- It needs a game whose code adds it, and a body with a [skeleton](entity-bodies.md#skeletons). Any other body is thrown stiff: it plays the clip [`thrown`](bodies.md) from whichever side the blow comes, lies as that ends, and stands up after the same time.

## What is seen

| `outcome` | [Cue](cues.md#moments) | What to add |
|---|---|---|
| `hit` | `struck`, with `harm` also `harmed` | A flinch, if no cue `struck` has a `clip`, or if the target does something else then |
| `missed` | none | A step back of the target from a blow by hand, since the swing goes to where a body would be struck |
| `blocked` | `deflected`, where the blow or the shot meets the body | A clip of the target that raises a shield or a weapon |
| `returned` | `deflected`, where the shot turns, and `struck` where it arrives | The same, or the ripple of a ward |

- The target of a blow by hand should step back for `missed`: only the user is turned a little to the side, by `by`.
- A body plays the clip of a cue only while it stands or walks. An `animate` at the moment of the blow, as in the example, always plays, but ends what the target was doing.
- A blow by hand from farther than the ability reaches is shown too, and is in the log.
