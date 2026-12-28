# Open Retinue Engine (ORE)

[![License: MPL 2.0](https://img.shields.io/badge/license-MPL--2.0-blue.svg)](LICENSE)

ORE is a reusable engine for party-based action RPGs, written in C# on .NET 10, with Godot 4.8 .NET as its first host.

ORE is inspired by party-based RPGs such as Dungeon Siege II, Baldur's Gate 3 and Dragon Age: Origins. It contains none of their assets or data and is not affiliated with their owners.

## Features

- Modular and editable data in JSON files and Yarn talks
- Real-time combat with attacks, spells, skills, shots and statuses
- Party building by recruiting members and specializing them
- Tactical pause mode with orders that can be queued up and can wait for each other
- Items with equipment, loot tables, rarities with drawn properties, and trade
- Quests, triggers, conversations and cutscenes
- Scenes that can be previewed from the command line and recorded as films
- Rules of your own in your own assembly

## Status

> [!WARNING]
> ORE is at an early stage. Its API can change in each version, as the [changelog](CHANGELOG.md) says, and there are no packages yet. Saves are expected to load only in the version of the game that wrote them.

- It is developed on Linux, and its tests also run on Windows.
- There is no editor: content is currently written in text files.
- There is no multiplayer.
- There are no windows or HUD: each game should draw its own.

## Install

You need the .NET SDK 10.0.4xx, 10.0.400 or later, and Godot 4.8 .NET for the Godot host.

```sh
git clone https://github.com/OpenRetinue/ore.git
cd ore
dotnet build examples/DemoGame
godot --path examples/DemoGame
```

This starts a very simple [demo game](examples/DemoGame/README.md).

A game of your own stays on one [version of ORE](docs/programming/getting-started.md#a-version-of-ore) until you choose the next.

The project reaches the add-on through a symbolic link. On Windows, enable Developer Mode and clone with `git clone -c core.symlinks=true`.

## Documentation

- [Getting started](docs/content/getting-started.md)
- [Content reference](docs/content/index.md)
- [Code your first game](docs/programming/getting-started.md): from an empty project to a hero who walks
- [The setup of a game](docs/programming/setup.md): which call adds which part
- [ORE in Godot](docs/programming/godot.md) and [the parts of the add-on](docs/programming/godot-parts.md)
- [Writing a rule](docs/programming/rules.md)
- [The world and its saves](docs/programming/world.md)
- [Maps](docs/programming/maps.md)
- [Orders of a player](docs/programming/orders.md)
- [Previewing and recording scenes](docs/programming/previewing-scenes.md)

## Modules

| Module | Responsibility |
|---|---|
| `Ore.Content` | Records that define a game's data: identifiers, loading, validation |
| `Ore.Physics` | Movement functions, shapes, simple spatial queries, and the interface to a physics world |
| `Ore.Physics.Bepu` | A physics world on BepuPhysics 2 |
| `Ore.Navigation` | The interface to a navigator: walkable space, path queries, avoidance |
| `Ore.Navigation.DotRecast` | A navigator on DotRecast |
| `Ore.Characters` | Who someone is and what they have |
| `Ore.Simulation` | What happens in the world over time |
| `Ore.AI` | What non-player characters decide to do |
| `Ore.Dialogue` | Conversations: who talks with whom, and what a script does with the world |
| `Ore.Dialogue.YarnSpinner` | Plays conversations written for Yarn Spinner |
| `Ore.Dialogue.YarnSpinner.Compiler` | Compiles and checks `.yarn` files |
| `Ore.Narrative` | Quests, and triggers that say what happens in a level and when |
| `Ore.Presentation` | What to show, decided without a game engine |
| `Ore.Godot` | The Godot host |

`tests/Ore.Architecture.Tests` checks which modules may reference which.

## Contributing

See [CONTRIBUTING.md](CONTRIBUTING.md). To report a vulnerability, see [SECURITY.md](SECURITY.md).

## AI disclosure

Much of ORE's code and documentation is written with AI coding agents.

## License

[Mozilla Public License 2.0](LICENSE). Copyright 2026 ORE team and contributors. The files of `examples/DemoGame` are free to use without conditions, under [0BSD](examples/DemoGame/LICENSE); the add-on that it links and the rest of ORE stay under the MPL 2.0. [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt) holds the licenses of the packages that ORE uses.
