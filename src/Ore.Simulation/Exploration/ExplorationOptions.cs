// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Physics;
using Ore.Simulation.Regions;
using Ore.Simulation.State;

namespace Ore.Simulation.Exploration;

/// <summary>How a game explores.</summary>
public sealed record ExplorationOptions
{
    /// <summary>Finds who uncovers, such as whoever is led or every member of the party. It is asked in each step and adds them to the empty list. Nobody uncovers while they are dead or away.</summary>
    public required Action<WorldView, List<EntityId>> FindExplorers { get; init; }

    /// <summary>How long the side of a square is, in metres.</summary>
    public float SquareMeters { get; init; } = 2;

    /// <summary>Up to how far from an explorer a square is uncovered whole, in metres.</summary>
    public float WholeWithinMeters { get; init; } = 12;

    /// <summary>From how far on nothing is uncovered, in metres. Between the two it is less and less.</summary>
    public float NoneBeyondMeters { get; init; } = 18;

    /// <summary>What hides a square: what is solid for sight, or <see cref="SolidFor.None"/> if explorers uncover through walls.</summary>
    public SolidFor BlockedBy { get; init; } = SolidFor.Sight;

    /// <summary>How many lines of sight all explorers check together in a step at most. The others follow in the next steps.</summary>
    public int ChecksPerStep { get; init; } = 32;

    /// <summary>The things of the levels and the arrivals that the function <c>explored(name)</c> can ask about, or null for a game without it.</summary>
    public NamedPlaces? Places { get; init; }

    internal void ThrowIfInvalid()
    {
        ArgumentNullException.ThrowIfNull(FindExplorers);
        if (!(SquareMeters >= 0.25f && float.IsFinite(SquareMeters)))
        {
            throw new ArgumentException($"{nameof(SquareMeters)} is at least 0.25.");
        }
        if (!(WholeWithinMeters >= 0 && NoneBeyondMeters > WholeWithinMeters && NoneBeyondMeters <= 100 * SquareMeters))
        {
            throw new ArgumentException($"{nameof(NoneBeyondMeters)} is more than {nameof(WholeWithinMeters)}, and at most 100 squares.");
        }
        if (ChecksPerStep < 1)
        {
            throw new ArgumentException($"{nameof(ChecksPerStep)} is at least 1.");
        }
    }
}
