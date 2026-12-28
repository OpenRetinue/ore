// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Navigation;

/// <summary>What a <see cref="LocalPathPlanner"/> says about the next metres of a path.</summary>
public enum LocalPathStatus
{
    /// <summary>Nobody stands in the way.</summary>
    Clear,

    /// <summary>The corners lead around those who stand in the way. They replace the path.</summary>
    Found,

    /// <summary>
    /// The way around is blocked as well. The walker needs a new path from the navigator, and then asks again.
    /// </summary>
    OffPath,

    /// <summary>There is no way around now. The walker stays on its path, and the search is repeated later.</summary>
    NoWay,

    /// <summary>The walker was led around many times and came no nearer to its goal, so its walk ends.</summary>
    Stalled,
}
