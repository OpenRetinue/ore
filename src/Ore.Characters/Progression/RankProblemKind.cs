// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Characters.Progression;

/// <summary>What stands in the way of a rank.</summary>
public enum RankProblemKind
{
    /// <summary>It has no ranks that this character can have.</summary>
    Unavailable,

    /// <summary>The highest rank is reached.</summary>
    HighestRank,

    /// <summary>A need does not hold. <see cref="RankProblem.About"/> is its reason.</summary>
    Need,

    /// <summary>There are too few points. <see cref="RankProblem.About"/> is their kind, and
    /// <see cref="RankProblem.Missing"/> how many are missing.</summary>
    Points,

    /// <summary>What it costs cannot be told. <see cref="RankProblem.About"/> is the kind of points.</summary>
    UnknownCost,
}
