// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Staging;

/// <summary>How a blow ends whose end a scene decides.</summary>
public enum StagedOutcome
{
    /// <summary>It lands.</summary>
    Hit,

    /// <summary>It passes beside them.</summary>
    Missed,

    /// <summary>It is stopped.</summary>
    Blocked,

    /// <summary>What comes stays there and strikes nobody, such as an arrow that is caught. No <see cref="StagedEnd"/> is told.</summary>
    Stays,

    /// <summary>What comes turns there, and flies on to strike whoever loosed it, or somebody else. That is the end of another blow, by whoever has turned it.</summary>
    Returned,
}
