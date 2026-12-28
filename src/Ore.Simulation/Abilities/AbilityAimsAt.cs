// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Abilities;

/// <summary>Where a brain aims an ability that takes a point.</summary>
public enum AbilityAimsAt
{
    /// <summary>At an enemy, or at the ground under them if it takes no enemy as target.</summary>
    Enemy,

    /// <summary>At the ground under the user, wherever the enemies are, such as to call somebody to their side.</summary>
    Self,
}
