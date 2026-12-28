// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Spawning;

/// <summary>Creates so many now, also while the spawner is stopped. It is refused if that is more than there can be. Without room they come
/// as soon as there is some.</summary>
public readonly record struct SpawnFrom(EntityId Spawner, int Count);

/// <summary>Starts a spawner for somebody, whom <see cref="Spawners.TryGetMaker"/> then names for all that it creates.
/// One that is away starts once it is back, and this is told then.</summary>
public readonly record struct StartSpawner(EntityId Spawner, EntityId By)
{
    internal bool IsDue { get; init; }
}

/// <summary>A spawner has created somebody, who has a place now, or has made one of its own again.</summary>
/// <param name="Spawner">The spawner.</param>
/// <param name="Who">Whom it has created.</param>
/// <param name="Number">How many it had created with this one.</param>
/// <param name="Wave">The wave to which it belongs, from 0 on.</param>
public readonly record struct SpawnedOne(EntityId Spawner, EntityId Who, int Number, int Wave)
{
    /// <summary>Whether it was created before, and comes back after a load or a visit elsewhere, with the number and the wave that it had.</summary>
    public bool IsReturning { get; init; }
}

/// <summary>One that a spawner has created died, also if it no longer counts as the spawner's own. The spawner hears it also while it is away or dead.</summary>
/// <param name="Spawner">The spawner.</param>
/// <param name="Who">Who died. It can be gone when the step is over.</param>
/// <param name="Source">Who did it, or the default for nobody. As in <see cref="Actors.Died"/>, it can be gone.</param>
public readonly record struct SpawnedDied(EntityId Spawner, EntityId Who, EntityId Source);

/// <summary>A wave of a spawner has begun, before its first turn.</summary>
/// <param name="Spawner">The spawner.</param>
/// <param name="Wave">Which one, from 0 on.</param>
public readonly record struct WaveBegan(EntityId Spawner, int Wave);

/// <summary>None of a spawner's own is left, and it creates no more by itself: it has created all, was stopped, or is dead.</summary>
public readonly record struct SpawnerCleared(EntityId Spawner);

/// <param name="Alive">How many of its own there are, also those that are away.</param>
/// <param name="Made">How many it has created.</param>
/// <param name="Wave">The wave, from 0 on.</param>
/// <param name="InAll">How many this wave creates in all, or null without an end.</param>
/// <param name="IsRunning">Whether it creates more by itself.</param>
/// <param name="CanMake">How many it could create now, for <see cref="SpawnFrom"/>.</param>
public readonly record struct SpawnerStatus(int Alive, int Made, int Wave, int? InAll, bool IsRunning, int CanMake);

/// <summary>Where somebody comes from.</summary>
/// <param name="Spawner">The spawner. It may be gone.</param>
/// <param name="Number">How many it had created by then, with this one.</param>
/// <param name="Wave">The wave to which they belong, from 0 on.</param>
/// <param name="StartedBy">Who had started it, as far as <see cref="StartSpawner"/> has said so.</param>
public readonly record struct SpawnMaker(WeakId Spawner, int Number, int Wave, WeakId StartedBy);
