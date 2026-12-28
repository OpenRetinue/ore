// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;

namespace Ore.Characters.Progression;

/// <summary>One reason why a rank cannot be had.</summary>
/// <param name="Of">The skill or attribute.</param>
/// <param name="Rank">The rank that was asked for.</param>
/// <param name="Kind">What stands in its way.</param>
/// <param name="About">The reason of the need or the kind of points, or the default.</param>
/// <param name="Missing">How many points are missing, or 0.</param>
public readonly record struct RankProblem(
    DefinitionId Of,
    int Rank,
    RankProblemKind Kind,
    DefinitionId About = default,
    int Missing = 0);
