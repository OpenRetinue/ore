# Content format

How the JSON files of a game are read. This holds for every folder. The pages of the folders name only their fields.

```json
[
  { "id": "wolf", "attributes": { "max_life": 30 }, "marks": ["beast"] },
  { "id": "old_wolf", "inherits": "wolf", "attributes": { "max_life": 50 } }
]
```

## Files

- Each kind of thing has a folder, see the [table of folders](index.md#folders). Every `.json` file in it is read, at any depth.
- A file holds one list, and each element is one definition. A few settings are a single object in a file of their own, such as `combat/blows.json`.
- The name of a file means something only in `levels`, `pieces` and `arrivals`. There it names the region: `levels/castle.json` and `levels/castle/gates.json` both belong to `castle`.
- An id is unique in its folder, across all files.
- A folder without a file is a problem, unless the table says that it may be missing.

## JSON

- `//` and `/* */` comments are allowed, and so is a comma after the last element.
- An unknown, repeated or missing field is a problem, so a misspelled field never passes unnoticed.
- Names of fields and of fixed values are in camel case, and case counts: `"veryAngry"`.
- A field without a default is required.
- A position or a vector is `[x, y, z]` in metres. A rotation is `[x, y, z, w]`.
- An angle named `facing` is in radians about the vertical. 0 looks along +Z, and 1.5708 along +X.
- Where a page says "one or more", `"a"` and `["a"]` are the same.
- Where a page names a short form, a value alone stands for one field of its object, such as `5` for `{ "is": 5 }`.
- Where a field takes several kinds of records, one member names the kind: `rule` for [rules](rules.md), and `kind` unless the page says otherwise.
- Who somebody is in a running game, such as the target of a blow, cannot be written in content.

## Ids

- An id has no space at its ends, no `)` and no quotation mark.
- Two ids that differ only in case are the same.
- One `:` may stand in it, as in `my_mod:sword`. The part before it is the mod. Ids without it belong to the game.
- An id that formulas read as a name, such as a fact or an attribute, has only letters, digits and underscores, and does not begin with a digit.

### Former ids

A definition that gets a new id lists the old ones, so that saves still find it.

```json
{ "id": "steel_sword", "formerIds": ["old_sword"] }
```

- Only saves use former ids. Content, formulas and commands use the present one.
- If a save has something under both, the present id counts.
- Two definitions of a folder cannot have the same former id. `formerIds` is not inherited, and has no effect in `triggers`.
- Regions, tasks and outcomes of quests, values of choices and nodes of talks have no former ids.

## Inheritance

A definition names a parent of the same folder in `inherits` and writes only what is different.

| In the child | What happens |
|---|---|
| An object | It is merged with that of the parent, field by field, at any depth. |
| A list, a text, a number, `true` or `false` | It replaces what the parent has. |
| `null` | It removes the field or the entry of a table. The field then has its default. Under a name that the parent does not have it does nothing, so a slip is not reported. |
| A field left out | The value of the parent stays. |

- `id`, `inherits` and `formerIds` are not inherited.
- `inherits` can be a list. A later parent goes over an earlier one, and the definition over all of them.
- If two parents have different values for a field, the definition has to write that field.
- Names are written in the same case as in the parent.
- A short form is merged as if it were written out: `"strength": 5` over `{ "is": 3, "least": 1 }` keeps the `least`.
- In the channels of a [cue](cues.md) `null` is a value, and silences what the parent has.

A thing of a [level](levels.md) changes the `rules` of the entity that it names in `what` in the same way. The entity itself stays as it is.

## References

- A field that refers to another definition holds its id. The definition can be in any file.
- [Marks](entities.md#marks) have no folder. A mark exists once an entity has it, and a reference to any other is a problem.

## Mods

A mod has the same folders as the game. Its files are read beside those of the game.

- Every id in a file of a mod begins with the name of the mod, such as `my_mod:sword`. An id without a mod means the game, also in a file of a mod.
- A name of a mod has letters, digits and underscores, and begins with a letter. It is not `ore` or a [role](formulas.md#roles).
- In a formula a fact or an attribute of a mod is `my_mod.met_king`, and with a role `speaker.my_mod.mood`. In a talk it is `$my_mod_met_king`.
- The file `levels/cave.json` of a mod is the level `my_mod:cave`, so a mod cannot add to a level of the game.
- A mod cannot replace a definition of the game. It inherits from it under an id of its own.

## The problem report

Loading reports every problem at once, one to a line:

```text
entities/people.json(3,35): CONTENT-INVALID: ...
```

The line gives the file, the line, the column, the kind of problem, and what is wrong. An inherited value is reported where it was written.

| Code | What to do |
|---|---|
| `CONTENT-SYNTAX` | The text is not JSON. Look for a missing comma, bracket or quotation mark before the place. |
| `CONTENT-INVALID` | A field is unknown, missing, repeated or of the wrong type, a value is not allowed, or a formula has a mistake. |
| `CONTENT-UNKNOWN-DEFINITION` | No definition has this id. Look for a slip, or for a folder that the game does not read. |
| `CONTENT-MISSING` | A file or folder that the game needs is not there. |
| `CONTENT-UNREADABLE` | A file is there and cannot be read. |
| `CONTENT-DUPLICATE` | Two definitions of a folder have the same id or former id. |
| `CONTENT-UNKNOWN-PARENT` | No definition of the folder has the id in `inherits`. |
| `CONTENT-CYCLE` | A definition inherits from itself through its parents. |
| `CONTENT-CONFLICT` | Two parents disagree about a field that the definition does not write. |
| `YARN-...` | A [talk](talks.md) has a mistake. |

A definition gives one problem at a time, and some checks run only when all before them passed, so correcting one can bring up another. While a [fact](facts.md) is wrong nothing else is checked.