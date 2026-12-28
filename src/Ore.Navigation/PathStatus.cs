// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Navigation;

/// <summary>What a path search found.</summary>
public enum PathStatus
{
    /// <summary>The path ends within range of a goal.</summary>
    Found,

    /// <summary>The way to the goal is longer than was allowed. The corners hold its first part.</summary>
    TooLong,

    /// <summary>No goal can be reached. The path ends at the reachable place nearest to one.</summary>
    NearestReachable,

    /// <summary>The search goes on in a later step. Ask again.</summary>
    NotYet,

    /// <summary>The start is not on ground.</summary>
    NoGroundAtStart,

    /// <summary>No goal has ground within range of it.</summary>
    NoGroundAtGoal,

    /// <summary>There is ground at both ends and no way between them.</summary>
    NoWay,
}
