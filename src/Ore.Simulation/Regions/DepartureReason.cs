// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Regions;

/// <summary>Why something is removed.</summary>
public enum DepartureReason
{
    /// <summary>Nobody was near it for long enough. Coming back in time keeps it.</summary>
    Away,

    /// <summary>It died, and its body goes whether anybody is near or not. Being brought back keeps it.</summary>
    Died,
}
