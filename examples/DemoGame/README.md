# Demo game

A small game to copy and to change: a hero whom you lead by clicks, a companion who follows and helps, a wolf to fight, and a spring that heals. It has simple shapes and no asset files.

## Start it

You need Godot 4.8 .NET and the .NET SDK 10.0.4xx. In the folder of the repository, where `godot` is the program of Godot 4.8 .NET:

```sh
dotnet build examples/DemoGame
godot --path examples/DemoGame
```

Click the ground to walk, an enemy to attack, and a thing to use it. Content is read when the game starts, so a change of a JSON file needs no build.

## What is in it

| File | What it has |
|---|---|
| `GameRules.cs` | The parts of ORE that the game uses, who is an enemy, the floor to walk on, and the start of the world |
| `Game.cs`, `main.tscn` | What is seen, and what a click means |
| `entities`, `attributes` | Who and what there is, and how much life |
| `abilities`, `statuses` | Two blows, one of which reaches farther, and the bleeding that they cause |
| `levels`, `triggers` | What stands where, and what the spring does |

- [Getting started](../../docs/content/getting-started.md) adds an enemy, a chest and a trap to its content.
- [The setup of a game](../../docs/programming/setup.md) says what to add to `GameRules.cs` for other content.
- [ORE in Godot](../../docs/programming/godot.md) explains the rest of the project.
- [`AGENTS.md`](AGENTS.md) tells a coding agent what the files do not show by themselves. It goes along with a copy of the folder.

## Make it your own

1. Copy the folder to a place beside a clone of ORE, here `MyGame` beside `ore`.
2. In `DemoGame.csproj`, set `<OreFolder>../ore/</OreFolder>`.
3. The add-on is a link, which leads nowhere now. In the folder `MyGame`, make it anew:

   ```sh
   rm addons/ore
   ln -s ../../ore/src/Ore.Godot/addons/ore addons/ore
   ```

   Where links are not possible, copy the folder `src/Ore.Godot/addons/ore` of the clone to `addons/ore`, again after each update of ORE.
4. Start it in the folder `MyGame` with `dotnet build` and `godot`.

For another name, rename `DemoGame.csproj` and write the name without the ending in `project.godot` as `project/assembly_name`.

## License

The files of this folder are free to use without conditions, under [0BSD](LICENSE). The add-on that it links and the rest of ORE stay under the [Mozilla Public License 2.0](../../LICENSE).
