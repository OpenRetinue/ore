// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.AI.Fleeing;

/// <summary>What somebody who wants to flee can do.</summary>
public enum FleeAnswer
{
    /// <summary>There is nowhere to run, and the danger is near. Fighting back is one answer to this.</summary>
    Cornered,

    /// <summary>There is nowhere to run, but the danger is not near. Stay, and look again after a while.</summary>
    Stay,

    /// <summary>Run to the place that was found.</summary>
    Run,
}
