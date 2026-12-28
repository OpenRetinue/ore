# Talks

A talk is a conversation between a speaker and a listener. Write talks in Yarn, the language of Yarn Spinner (version 3.3), in files that end in `.yarn` in the folder `talks`. This page says what ORE adds to Yarn. For the language itself, read the Yarn Spinner documentation.

```yarn
title: Smith
stops_world: true
---
listener: Good day. What can I do for you? #line:smith_welcome
<<set $met_smith = true>>
-> A sword for {$price} gold. <<if $gold >= $price>> #line:smith_buy #closed:no_gold
    <<buy speaker iron_sword {$price}>>
-> Can you copy this key? <<if speaker_holds("rusty_key") and $listener_mood != .wary>> #line:smith_key #closed:no_trust
    listener: Come back tomorrow. #line:smith_tomorrow
-> Farewell. #line:smith_bye
===
```

The world stands still while the smith asks. The answer that costs too much is shown as closed. `buy` is a command of this game.

The `title` of a node is the name of the talk. All files belong together, so a node can jump to one in another file. The game says which talk somebody begins, and the command `talk` begins one too.

## Headers

These stand beside the headers of Yarn, such as `title`, `when` and `subtitle`.

| Header | Value | Default | Meaning |
|---|---|---|---|
| `stops_world` | `true` or `false` | `false` | Whether the world should stand still. The game sees to that. With `gathers`, it does so only once the talk begins. |
| `ends_when_attacked` | `true` or `false` | `true` | Whether an attack on somebody in the talk, or in the group of the speaker, ends it. |
| `turns_to_speaker` | `true` or `false` | `true` | Whether the two turn to each other first. |
| `gathers` | `party` | none | The group of the speaker and whom they have summoned come along, and the talk begins when all are there. |
| `seconds_per_line` | number, above 0 | none | After how many seconds a line goes on by itself. Without it, the player goes on. A choice always waits. |

- The headers of the first node hold for the whole talk.
- Nodes with one title and different `when` headers are a group, and all need the same values here. Of those whose `when` holds, the one shown least often is taken, then the one with the most in its `when`, then one by chance. Line groups (`=>`) choose in the same way.
- A node with `when: once` needs a `subtitle:`.
- With `gathers`, `when` is asked again once all are there, so it can ask who has come, and the headers of the node that is chosen then hold. An attack on the way ends the talk too, if `ends_when_attacked` holds. Whoever finds no way or goes down is not waited for. The command `talk` gathers nobody.
- A node that does nothing holds `<<return>>`.

## Lines and answers

- Each line and each answer needs an id, such as `#line:smith_welcome`. The tool `ysc tag` of Yarn Spinner writes them.
- `<<once>>` as a block needs an id too: put it at the end of a line or an answer that has one.
- The name before the colon is `speaker`, `listener`, another role or any other name. It can be left out.
- An answer whose `<<if>>` does not hold is shown as closed. The tag `#closed:no_gold` names the reason, and the game has the words for it.
- If all answers are closed, the choice is skipped.
- The `<<if>>` of an answer is asked when the answers are shown. If it can change meanwhile, ask again before taking anything.
- Other tags, such as `#sad`, are for the game.
- In a mod, titles begin with its name, as in `my_mod_Shop`. Outside of Yarn that node is `my_mod:Shop`. Begin the ids of lines with it too: `#line:my_mod_a1`.

## Facts

- Every name that a [condition](formulas.md#names-with-a-value) can read is a variable, with `$` before it and `_` for each dot: `met_smith` is `$met_smith`, and `listener.mood` is `$listener_mood`.
- The value of a choice has a dot before it: `.wary`.
- `<<set>>` changes only facts. One that [only rises](facts.md#fields) keeps the higher value. `<<declare>>` is not allowed: declare the [fact](facts.md) instead.
- The roles are `speaker`, `listener` and those that the game adds. Ask `is_here("thief")` before you read or set something of an added role, or the talk ends with an error if nobody has it.
- Whoever is down, dead or away as the talk begins has no role. Without a speaker or a listener there is no talk.
- A name without a role for something that a person has cannot be read.
- Two names that would be the same in Yarn, such as `a.b` and `a_b`, are an error.

## Functions

| Function | Meaning |
|---|---|
| `is_here("role")` | Whether somebody in the talk has the role. |
| `visited("Node")`, `visited_count("Node")` | Whether and how often a node was shown, in all talks together. In a mod, write the title as in Yarn: `my_mod_Shop`. |
| `dice`, `random`, `random_range`, `random_range_float` | Chance, with the dice of the world. |
| `round`, `round_places`, `floor`, `ceil`, `inc`, `dec`, `int`, `decimal`, `min`, `max` | Numbers, as in Yarn. |
| `string`, `number`, `bool`, `format`, `format_invariant` | Values as text and back, as in Yarn. |

- [Functions of conditions](formulas.md#functions) take their ids in quotation marks, and `_` for each dot: `speaker_holds("rusty_key")`, `quest_done("rats")`, `distance("captain", "gate")`.
- Such a function does not see what the talk has set since the last line, answer or command. The variable of the fact does.
- An id that the talk works out itself, or an argument of a command in braces, is checked only when the talk runs. A wrong one ends the talk.

## Commands

- `<<name word word>>` runs a [command](commands.md) with its arguments in order. A word with spaces stands in quotation marks. A value stands in braces: `{$price}`.
- `<<talk speaker listener Node>>` begins a talk between two others.
- A command that takes time, such as `walk`, holds the talk until it is done, without a limit. Others let it go on at once. The formulas of a command read what the talk has set before.
- If a command is refused or broken off, the talk ends. One for [several at once](commands.md#several-at-once) that is refused for some of them lets it go on.

## Clips during a talk

The command [`animate`](command-list.md) of a scene, a trigger or a brain plays a clip for somebody in the talk, while the talk goes on. In the text of the talk it holds the talk until the clip is over, and with `loops` for good.

- A clip without an end, with `loops` or `keepsPose`, stays beside the talk only if it was ordered during the talk. One from before stops for the speaker, and waits for the listener until the talk is over.
- A clip with an end plays to its end, also if the talk ends first. A second one takes the place of the first.
- For a listener, a clip takes the place of the order that waits for the end of the talk, such as a round, so that order does not come back.
- While the speaker is stunned, the talk and the clip wait.
- Any other order for the speaker ends the talk, but for a turn or a walk by the same scene, see below.
- While the speaker still walks up to the listener, a clip takes the place of the talk.
- In a scene, let both begin in one [`all`](scenes.md).

## Turns and walks during a talk

If a scene has begun a talk, its commands `face` and `walk` turn or move the speaker or the listener while the talk goes on, also out of its reach. Write the `talk` before it in one [`all`](scenes.md):

```json
{ "all": [
  { "command": "talk", "speaker": "miller", "listener": "activator", "text": "Flood" },
  { "steps": [{ "wait": 3 }, { "command": "face", "who": "miller", "at": "river" }] }
] }
```

- The talk does not turn them back. The other one goes on to face them.
- The step is done when they have turned or arrived. If the talk ends first, they still turn or walk to the end.
- One order of the three has room beside a talk. A turn takes the place of a clip that they play, and that step fails with `ore:replaced`. They then stand without a clip until the next `animate`. In the same way a clip takes the place of a turn, and so on.
- A `face` or `walk` from before the talk stops for the speaker, and waits for the listener until the talk is over.
- From a trigger, a brain, a player or another scene, such an order ends the talk of a speaker, and is refused for a listener.

## Markup

- `select`, `plural` and `ordinal` of Yarn put in words: `[plural value={$visits} one="visit" other="visits" /]`.
- Any other marker is for the game: `Meet me at [color="ffa812"]the harbour[/color].`
- A marker without an end is written `[pause /]`.

## Changed talks and saves

- You can change words at any time. If you add or remove a line, an answer, a condition or a command, or change a `<<set>>`, before the place where a saved talk is, that talk ends as the save is loaded. The same holds if you rename its node or the one where it began. Nodes that it has left by a `<<jump>>` do not count.
- A save at a waypoint is refused while somebody of the party talks, and leaves out any other talk.
- A talk that goes through more than 10,000 nodes without a line, an answer or a command ends with an error.
