// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Facts;

/// <summary>What has a value of a fact.</summary>
public enum FactOwner
{
    /// <summary>The world, so that there is one value.</summary>
    World,

    /// <summary>Each entity for itself, such as the mood of each smith.</summary>
    Actor,
}
