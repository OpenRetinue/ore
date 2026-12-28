// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Collections.Immutable;
using Ore.Simulation.State;

namespace Ore.Simulation.Abilities;

/// <summary>Shots of one use that leave one after the other. The default is for none.</summary>
/// <param name="Every">Seconds between two of them.</param>
/// <param name="Count">How many there are in all.</param>
/// <param name="Left">How many are still to come.</param>
internal readonly record struct ShotsInTurn(float Every, int Count, int Left)
{
    /// <summary>With <see cref="ShotAim.Among"/>: those who share the shots, settled at the effect, or null.</summary>
    public ImmutableArray<WeakId>? Group { get; init; }

    /// <summary>Whose turn it is among <see cref="Group"/>.</summary>
    public int Next { get; init; }

    /// <summary>The seconds from the first to the last.</summary>
    public float GetSeconds() => Math.Max(0, Count - 1) * Every;
}
