# Content reference

What a game made with ORE writes as data: JSON files, and talks in Yarn. The code of a game has [pages of its own](../programming/getting-started.md).

- **To learn:** [getting started](getting-started.md) builds a first level.
- **To get something done:** [How do I ...](how-to.md) has an example for each question.
- **To look something up:** the pages below.

## For every file

[Content format](format.md), [formulas and conditions](formulas.md), [facts](facts.md), [rules](rules.md) with a table of all rules, [how a command is written](commands.md), [all commands](command-list.md), and [why something was refused](refusals.md).

## Folders

A game may give a folder another name.

| Folder | What it holds | May be missing |
|---|---|---|
| `abilities` | [Attacks, spells and skills](abilities.md) | yes |
| `amounts` | [Mana, gold and the like](amounts.md) | yes |
| `arrivals` | [Where somebody arrives in a region](arrivals.md) | no |
| `attributes` | [Attributes and levels](attributes.md) | yes |
| `bodies` | [Which model an entity has](bodies.md) | yes |
| `combat/blows.json` | [How a blow is decided](combat.md) | yes |
| `combat/falls.json` | [Harm by falls](combat.md#combatfallsjson) | yes |
| `combat/life.json` | [Life that comes back](amounts.md#life-that-comes-back) | yes |
| `cues` | [Clips, sounds and effects](cues.md) | no |
| `entities` | [Everything that is in the world](entities.md) | no |
| `equipment` | [Slots for what somebody wears](equipment.md) | yes |
| `facts` | [What the game remembers](facts.md) | yes |
| `harm` | [Kinds of harm](harm.md) | yes |
| `hitboxes` | [Where somebody is struck in a clip](clip-hitboxes.md) | yes |
| `item_sets` | [Items that belong together](item-sets.md) | yes |
| `items/hands.json` | [What fights in an empty hand](items.md#itemshandsjson) | no |
| `levels` | [What stands where](levels.md) | no |
| `lights` | [Dusk, a cave and other light](lights.md) | yes |
| `loot` | [Tables of loot](loot.md) | yes |
| `maps` | [Pictures of a map](map-pictures.md) | yes |
| `modifiers`, `rarities` | [Items with drawn properties](item-modifiers.md) | yes |
| `moods` | [Fear, rage and suspicion](moods.md) | yes |
| `pieces` | [The pieces of a region](pieces.md) | no |
| `poses`, `skeletons` | [Bodies that go limp](entity-bodies.md#skeletons) | yes |
| `quests` | [Quests](quests.md) | no |
| `scenes` | [Scenes](scenes.md) | no |
| `shots` | [Cameras of scenes](camera-shots.md) | yes |
| `stances` | [How a group behaves](stances.md) | yes |
| `statuses` | [Statuses](statuses.md) | yes |
| `talks` | [Talks, in Yarn](talks.md) | no |
| `terrains` | [Kinds of ground](terrains.md) | yes |
| `timelines` | [What happens at which second of a scene](timelines.md) | yes |
| `triggers` | [What happens when](triggers.md) | no |

"No" means that a game which uses the feature needs the folder.

## By subject

- **People:** [entities](entities.md), [their bodies](entity-bodies.md), [hitboxes by clip](clip-hitboxes.md), [attributes](attributes.md), [amounts](amounts.md), [slow time](slow-time.md), [statuses](statuses.md), [movement](movement.md), [walking up and other orders](order-rules.md), [groups](groups.md), [the party](party.md), [stances](stances.md).
- **Minds:** [AI](ai.md), [brains](ai-brain.md), [choices](ai-choices.md), [abilities that a brain uses](ai-abilities.md), [what somebody knows](ai-awareness.md), [threat](ai-threat.md), [moods](moods.md).
- **Fighting:** [combat](combat.md), [harm](harm.md), [abilities](abilities.md), [effects](ability-effects.md), [shots](ability-shots.md), [reactions](ability-reactions.md), [rules of abilities](ability-rules.md).
- **Items:** [items](items.md), [using them](item-use.md), [modifiers](item-modifiers.md), [item sets](item-sets.md), [equipment](equipment.md), [loot](loot.md), [trade](trade.md).
- **Places:** [levels](levels.md), [things](things.md), [platforms, ground and traps](thing-platforms.md), [spawners](spawners.md), [pieces](pieces.md), [pictures of a map](map-pictures.md), [arrivals](arrivals.md), [terrains](terrains.md).
- **Story:** [triggers](triggers.md), [the hour and the day](clock.md), [scenes](scenes.md), [how a scene starts and ends](scene-runs.md), [who takes part and where](scene-actors.md), [gaze, hands and scripts](scene-bodies.md), [timelines](timelines.md), [staged blows](staged-blows.md), [props](props.md), [camera shots](camera-shots.md), [lamps](lamps.md), [sounds](sounds.md), [quests](quests.md), [talks](talks.md).
- **What is seen and heard:** [cues](cues.md), [bodies](bodies.md).