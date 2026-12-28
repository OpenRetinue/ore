// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Parties;

/// <summary>Where somebody is who belongs to a group with a roster.</summary>
public enum RosterPlace
{
    /// <summary>In the group, and so in the world.</summary>
    Party,

    /// <summary>In its reserve, and not in the world.</summary>
    Reserve,
}
