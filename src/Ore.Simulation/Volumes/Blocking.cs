// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Volumes;

/// <summary>What a volume closes.</summary>
[Flags]
public enum Blocking
{
    /// <summary>It closes nothing.</summary>
    None = 0,

    /// <summary>Nobody walks through it.</summary>
    Ground = 1,

    /// <summary>Nobody sees through it.</summary>
    Sight = 2,

    /// <summary>Nobody shoots through it.</summary>
    Shots = 4,
}
