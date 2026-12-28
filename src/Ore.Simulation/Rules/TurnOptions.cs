// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Rules;

/// <summary>How much of the work that can wait is done in a step, when many want to do it at once. Each <see cref="TurnKind"/> counts by itself.</summary>
public sealed record TurnOptions
{
    /// <summary>How many have their turn in a step at the least. As long as no more ask, nobody waits. A kind that was declared with a number of its own keeps to
    /// that.</summary>
    public int Least { get; init; } = 64;

    /// <summary>How long anybody waits at the most, in seconds. If <see cref="Least"/> is too few for that, more have their turn.</summary>
    public float MostSeconds { get; init; } = 0.4f;

    internal string? FindFault() =>
        Least < 1 ? "at least one has to have a turn in a step"
        : !(MostSeconds >= 0 && float.IsFinite(MostSeconds)) ? "the longest wait is 0 or more, and finite"
        : null;
}
