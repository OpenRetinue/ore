# Getting started

In this tutorial you add to a small game: an old wolf, a chest that spills coins, and spikes that hurt. You need the [demo game](../../examples/DemoGame/README.md) and a text editor. All paths are in the folder `examples/DemoGame`.

## A first level

### 1. Start the game

[Start it](../../examples/DemoGame/README.md#start-it), and click the wolf. The hero goes there and fights, and the companion helps. Somebody who is struck bleeds for a while. The blue spring heals the hero and the companion.

All of this is written in JSON files, such as this one. It says how much life somebody has at most and their level, unless an entity says otherwise.

`attributes/numbers.json`

```json
[
  { "id": "max_life", "is": 100 },
  { "id": "level", "is": 1 }
]
```

A file is a list, and each element is a definition with an `id`.

### 2. Describe who and what there is

Create this file:

`entities/first.json`

```json
[
  { "id": "old_wolf", "inherits": "wolf", "attributes": { "max_life": 50 } },
  { "id": "coin", "isItem": true },
  { "id": "chest", "body": { "radius": 0.5, "height": 0.8 }, "holds": [{ "item": "coin", "amount": 3 }],
    "rules": {
      "mechanism": { "rule": "things:mechanism", "positions": ["closed", "open"], "seconds": 1 },
      "usable": { "rule": "things:usable", "times": 1 },
      "spills": { "rule": "things:spills", "in": "open" } } }
]
```

The old wolf inherits all that the `wolf` in `entities/people.json` has, and has more life. What the chest does comes from its rules: it can be open or closed, it can be used once, and it spills what it holds when it opens.

### 3. Put them into a level

The game plays the level `camp`. It has the file `levels/camp.json`, and all files in the folder `levels/camp` belong to it too.

`levels/camp/first.json`

```json
[
  { "id": "old_wolf_1", "what": "old_wolf", "at": [8, 0, -8] },
  { "id": "chest_1", "what": "chest", "at": [0, 0, 4] },
  { "id": "spikes", "at": [0, 0, -4], "volume": { "shape": { "kind": "box", "size": [2, 1, 2], "facing": 0 } } }
]
```

Start the game again. The old wolf and the chest are there. Click the chest: the hero goes there, it opens, and the coins lie beside it. The spikes are only a volume, a place that knows who is in it. Nothing happens there yet.

### 4. Make something happen

`triggers/first.json`

```json
[
  { "id": "spikes_hurt", "on": [{ "inside": "spikes", "who": "party" }], "cooldown": 2, "repeats": true,
    "do": [{ "command": "harm", "who": "activator", "amount": 10 }] }
]
```

A trigger waits for something and then runs [commands](commands.md). `party` is a kind of people that the game defines, here the hero and the companion. Walk into the spikes: the hero loses 10 life, and again every 2 seconds.

### 5. Make a mistake

Change `"amount": 10` to `"amout": 10` and start the game. The window shows the file, the line and what is wrong. Nothing in content is skipped silently, so read the first line of the report, correct it, and start again. [The problem report](format.md#the-problem-report) explains each code.

## Words that every page uses

| Word | Meaning |
|---|---|
| entity | Anything that is in the world by itself: a person, a chest, an item, a fire. |
| rule | Something that an entity has and that acts by itself, such as a poison. The entity is its owner. To give somebody a rule is to attach it. |
| source | Whoever attached a rule, struck a blow or healed. It counts for them. |
| role | The name in front of a name in a formula, which says whose value is read, as `target` in `target.level`. |
| mark | A word on an entity by which content asks for all of a sort, such as `undead`. |
| volume | A place with a shape that notices who is inside. |
| amount | A number that somebody has and spends, such as mana or gold. |
| region | A part of the world that comes and goes as a whole, named by its file or folder in `levels`. |
| step | The world goes on in small steps of equal length, many in a second. |
| asleep | Whoever is far from the player rests, and wakes when somebody comes near. |
| away | Out of the world for a while and kept, such as somebody in the reserve of a party. |
| waypoint | A place where the game saves what lasts. |

## Next

- [How do I ...](how-to.md) has small examples to copy.
- [Content format](format.md) has the rules for files, ids and inheritance.
- [Formulas](formulas.md) let a number depend on others.
- The [index](index.md) lists every page.
