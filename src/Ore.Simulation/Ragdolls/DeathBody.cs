// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;

namespace Ore.Simulation.Ragdolls;

/// <summary>What becomes of the body of a kind of character when it dies. A definition that inherits takes it from its parents.</summary>
public sealed record DeathBody
{
    /// <summary>The most that a time of a body may be, a day.</summary>
    public const float MostSeconds = 86_400;

    /// <summary>What becomes of the body. The other settings each belong to one kind.</summary>
    public DeathBodyKind Kind { get; init; }

    /// <summary>The bones that it falls with, for <see cref="DeathBodyKind.Ragdoll"/>, and those of a living <see cref="Ragdolls.Ragdoll"/> also for <see cref="DeathBodyKind.Clip"/>.</summary>
    public DefinitionReference<SkeletonDefinition>? Skeleton { get; init; }

    /// <summary>For <see cref="DeathBodyKind.Ragdoll"/>, how long it may fall before it is held where it is.</summary>
    public float SettleSeconds
    {
        get;
        init => field = value is > 0 and <= MostSeconds ? value
            : throw new ArgumentOutOfRangeException(nameof(SettleSeconds), value, $"A fall lasts for more than 0 seconds and at most {MostSeconds}.");
    } = 6;

    /// <summary>For <see cref="DeathBodyKind.Remove"/>, how long it lies before.</summary>
    public float RemoveAfterSeconds
    {
        get;
        init => field = value is >= 0 and <= MostSeconds ? value
            : throw new ArgumentOutOfRangeException(nameof(RemoveAfterSeconds), value, $"A time is from 0 to {MostSeconds} seconds.");
    }

    /// <summary>How many seconds earlier or later than <see cref="RemoveAfterSeconds"/> it goes at most, so that those who died together do not all go at
    /// once.</summary>
    public float RemoveSpreadSeconds { get; init; }
}
