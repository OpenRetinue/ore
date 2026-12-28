# Agent instructions

ORE is a reusable engine for party-based action RPGs. It provides mechanisms, and a game decides through its content and its own code how it plays.

## Commands

- `tools/check.sh` builds, tests what changed since `main` and checks the format. `tools/check.sh Ore.AI.Tests` takes the test projects that you name.
- One test: `dotnet test --project tests/<project> --filter "FullyQualifiedName~<name>"`. Exit code 8 means that no test has that name.
- `tools/check.sh` leaves out the tests that run inside Godot. After a change of `src/Ore.Godot`, run `dotnet build && timeout 400 godot --headless --path tests/Ore.Godot.Tests`.

## Design

- Only the host, `Ore.Godot`, may use a game engine. `Ore.Presentation` shows the world and never decides an outcome. All other modules are the core, which holds no text for a player.
- `Ore.Simulation` owns the state of the world. Everything else changes it through requests, which it checks, and plugs in through its public extension points.
- No step may stall. Spread work that grows with the world over several steps. Code marked `[NoAllocation]` may not allocate, which only a test in `Ore.Scenes.Tests` notices.
- Units are metres, seconds and radians, in right-handed axes with Y up. A name whose type has no unit says it: `rangeMeters`.
- Fix a failing check in the code. Do not raise a budget, extend a list of exceptions or change an analyzer setting to make it pass.

## Documentation

- Add a line under "Unreleased" in `CHANGELOG.md` for what somebody who uses ORE would notice, with what breaks first. A refactoring or a test needs none.
- `docs/content/` describes the data of a game and changes together with the code that reads it.
- Each example in `docs/programming/` is also part of a test. Change both.
