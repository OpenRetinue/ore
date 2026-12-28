// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Collections.Immutable;
using System.Text.Json.Serialization;
using Ore.Content;
using Ore.Simulation.State;

namespace Ore.Simulation.Spawning;

/// <param name="HasBegun">Whether the first wave has begun.</param>
/// <param name="IsRunning">Whether it was started and not stopped.</param>
/// <param name="IsDead">Whether its owner has died, which ends it for good.</param>
/// <param name="Wave">The wave.</param>
/// <param name="MadeInWave">How many have been created in it.</param>
/// <param name="Made">How many have been created.</param>
/// <param name="Alive">How many of its own there were when it last looked, and those created since.</param>
/// <param name="Owed">How many are to come as soon as there is room.</param>
/// <param name="NextPoint">Which of its places is next.</param>
/// <param name="IsReady">Whether the next turn may come.</param>
/// <param name="IsBlocked">Whether it waits before it creates the next one.</param>
/// <param name="IsLate">Whether the time of the wave is over.</param>
/// <param name="WasCleared">Whether it has told that it is cleared, and nothing has changed since.</param>
/// <param name="HasReported">Whether it has reported that it has no place.</param>
/// <param name="StartedBy">Who has started it.</param>
/// <param name="Returning">Those of its own who lived when it was taken down or when the regions removed them, and are not made again yet, or null for nobody. They were created
/// before, so they count neither as made nor as lost, and come first.</param>
internal readonly record struct SpawnerState(
    bool HasBegun,
    bool IsRunning,
    bool IsDead,
    int Wave,
    int MadeInWave,
    int Made,
    int Alive,
    int Owed,
    int NextPoint,
    bool IsReady,
    bool IsBlocked,
    bool IsLate,
    bool WasCleared,
    bool HasReported,
    WeakId StartedBy,
    ImmutableArray<ReturningOne>? Returning)
{
    /// <summary>Its own, with those who are still to return.</summary>
    public int CountWith(int alive) => alive + (Returning?.Length ?? 0);

    /// <summary>The same without the first who returns.</summary>
    // Once for each who returns, after a load.
    [IgnoreAllocation]
    public SpawnerState WithoutFirst() => this with { Returning = Returning is { Length: > 1 } returning ? returning.RemoveAt(0) : null };

    /// <summary>Whether one that it has created is no longer its own.</summary>
    public bool HasLostAny => Made > CountWith(Alive);

    public bool HasMadeAll(Spawner spawner) =>
        Wave == spawner.WaveCount - 1 && MadeInWave >= spawner.WaveAt(Wave).InAll;

    public bool MakesMore(Spawner spawner) => IsRunning && !IsDead && !HasMadeAll(spawner);
}

/// <summary>One of a spawner's own that it has to make again as they were.</summary>
/// <param name="What">What they are.</param>
/// <param name="Number">Their number among all that it has created.</param>
/// <param name="Wave">The wave in which they were created.</param>
internal readonly record struct ReturningOne(DefinitionId What, int Number, int Wave);

/// <summary>What has no body is in the world now.</summary>
internal readonly record struct SpawnPlaced(EntityId Spawner, EntityId Who);

[JsonSerializable(typeof(SpawnerState))]
[JsonSerializable(typeof(SpawnMaker))]
internal sealed partial class SpawnForms : JsonSerializerContext;
