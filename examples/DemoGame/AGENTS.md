# Notes for coding agents

This is a game made with ORE (Open Retinue Engine) in Godot 4.8 .NET. ORE steps the world, and the game says what is in it and what is seen.

## Where ORE is

`OreFolder` in the `.csproj` file leads from this folder to the folder of ORE. The paths below that begin with `docs/` are in that folder. Read the page before you write, and do not guess fields or calls from other engines.

- `docs/content/index.md`: the folders of JSON and Yarn, with a page for each.
- `docs/content/how-to.md`: the list of small examples that work, such as a chest, a trap or a guard.
- `docs/programming/setup.md`: which call in C# adds which folder, rule and command.
- `docs/programming/rules.md`: how to write a rule.
- `docs/programming/godot-parts.md`: the nodes that the add-on already has. Look there before you write one.

## Content

- Most features are content and need no C#. Look there first.
- `GameRules.cs` decides which folders, rules and commands exist. A folder that no call adds is not read, and nothing says so.
- With `inherits`, an object is merged with that of the parent, but a list replaces it. Write the whole list.
- In this game everybody with life who is not in the party is its enemy, a villager too. `IsEnemy` in `GameRules.cs` decides it.
- A new file directly in `levels` is a new level, which nothing plays until the code does. Add to the camp in `levels/camp.json`.

## C#

- The world changes only by requests that it checks. Code never sets the life or the place of somebody.
- In rules and in functions that you give to the setup, use no clock, no thread and no `System.Random`. Use timers and `rule.Random`. The build does not warn you.
- Never set `Engine.TimeScale` or `SceneTree.Paused`. Use `GameSpeed` and `GamePause`.
- Put tests in a project outside this folder, since the build of the game compiles every `.cs` file in it.

## Check

- After a change of C#, run `dotnet build` before you start Godot. Godot does not build it, and runs the old assembly.
- Run `timeout 120 godot --headless --path . --quit-after 120` and read the output. The exit code is 0 also when the content has problems.
