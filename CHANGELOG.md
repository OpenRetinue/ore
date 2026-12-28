# Changelog

This file follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and versions follow [Semantic Versioning](https://semver.org/). Before 1.0.0 the second number goes up for new features and for changes that break a game, and the third for fixes alone.

## Unreleased

### Changed

- A file of a `NavigationMesh` from before is refused and has to be built again. It now has the ground of each deck.
- `ore:keep-place` ends when a platform carries its owner or their leader.
- Followers stay where they stand while a platform carries their leader, and until the leader walks on.
- A navigator of a game may not give a `NavigationRegion` a number from 2^63 on.

### Added

- `RideBegan` and `RideEnded` tell that a platform carries a body, and `KeptPlace` keeps a place on its deck.
- An `ai:home` on the deck of a platform goes along when that carries its owner.
- `WorldView.GetPlatformVelocity` tells how fast a platform carries somebody.
- `INavigator.MakeDeck` gives the ground of the deck of a `NavigationStop` by itself.

### Fixed

- Nobody walks across a hole or a notch in the deck of a platform at a stop. Build the navigation mesh again.
- A volume with `things:blocks` that rides on a platform closes no ground on the way.

## 0.1.0 - 2026-12-28

The first version. The [README](README.md) lists what it can do.
