// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.AI.Fleeing;

/// <summary>How somebody runs from a danger. Lengths are in metres.</summary>
public sealed record FleeSettings
{
    /// <summary>How far to run.</summary>
    public required float Distance { get; init; }

    /// <summary>A shorter way is not worth it.</summary>
    public required float LeastDistance { get; init; }

    /// <summary>
    /// Somebody who is farther from the danger than this, and has no way that leads away from it, stays where they are in
    /// place of running past it.
    /// </summary>
    public required float SafeDistance { get; init; }

    /// <summary>How many directions are tried all around. It is even, so that one leads past the danger.</summary>
    public int Directions
    {
        get;
        init => field = value is >= 4 and <= 64 && value % 2 == 0
            ? value
            : throw new ArgumentOutOfRangeException(nameof(value), value, "It has to be even, from 4 to 64.");
    } = 12;
}
