# Changelog

This file follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and versions follow [Semantic Versioning](https://semver.org/). Before 1.0.0 the second number goes up for new features and for changes that break a game, and the third for fixes alone.

## Unreleased

### Changed

- A file of a `NavigationMesh` from before is refused and has to be built again. It now has the ground of each deck.
- `ore:keep-place` ends when a platform parts its owner from their leader, and when one leaves with both, unless both walk on on its deck.
- Followers stay where they stand when a platform leaves or arrives with their leader, until the leader walks on.
- Followers who ride with their leader keep the formation on the deck of the platform, and `ai:keep-near` leads them there.
- A navigator of a game may not give a `NavigationRegion` a number from 2^63 on.
- A walk to a place on the deck of a platform goes on while that is on the way. `CurrentWalk.WaitsFor` is `WalkWait.Ride` only for the walks that lead elsewhere.
- The place of an `ore:move-to` on the deck of a platform goes along when that carries the walker, also while the order waits for its turn.
- What has `things:blocks` and rides on a platform closes the ground of its deck on the way.
- Questions about the ground, such as `WorldView.CanWalkTo`, answer for the deck when they are about somebody who rides on a platform. The region of their place then stands for the deck.

### Added

- `RideBegan` and `RideEnded` tell that a platform carries a body, and `KeptPlace` keeps a place on its deck, such as from `WorldView.TryKeepPlaceOf`.
- `WorldView.AreOnSameGround` tells whether a platform on the way keeps two apart.
- An `ai:home` on the deck of a platform goes along when that carries its owner.
- `WorldView.GetPlatformVelocity` tells how fast a platform carries somebody.
- `NavigationStop.PreparedObstacles` are the boxes for which the ground of its deck is prepared. `Levels.FindStops` gives those that stand on the platform in the level.
- `INavigator.FindDeck` and `INavigator.MakeDeck` give the ground of the deck of a `NavigationStop` by itself. A navigator that wraps another one passes both on.

### Fixed

- Nobody walks across a hole or a notch in the deck of a platform at a stop. Build the navigation mesh again.
- A volume with `things:blocks` that rides on a platform builds no ground of the level again on the way.

## 0.1.0 - 2026-12-28

The first version. The [README](README.md) lists what it can do.
