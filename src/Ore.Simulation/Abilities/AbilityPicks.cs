// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Abilities;

/// <summary>Which of the targets for whom an ability is of use a brain takes.</summary>
public enum AbilityPicks
{
    /// <summary>The one where its area reaches the most, and among those the one with the highest <see cref="AbilityAi.Weight"/>.</summary>
    Best,

    /// <summary>The first in the order in which the brain tries them, whomever the area reaches there.</summary>
    First,
}
