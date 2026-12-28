// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Combat;

/// <summary>How armour lowers a blow.</summary>
public enum ArmourMode
{
    /// <summary>By its value, down to nothing.</summary>
    Subtract,

    /// <summary>To the share that the blow has of itself and the armour together, so that armour counts less against big blows.</summary>
    Ratio,
}
