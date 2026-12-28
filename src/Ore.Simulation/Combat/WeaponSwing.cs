// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Content.Formulas;

namespace Ore.Simulation.Combat;

/// <summary>One of several ways to strike with a weapon, such as from above, with times of its own. One is drawn for each use of an ability that strikes with the weapon.</summary>
/// <param name="Id">Its name, by which whoever shows the use finds the clip.</param>
public sealed record WeaponSwing(DefinitionId Id)
{
    /// <summary>How likely it is beside the others.</summary>
    public double Weight { get; init; } = 1;

    /// <summary>What the times of the ability read in place of the <see cref="WeaponNumbers.Numbers"/> of the same name. All else reads those of the weapon.</summary>
    public OrderedDictionary<string, Formula> Numbers { get; init; } = [];
}
