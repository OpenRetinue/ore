// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Navigation;
using Ore.Simulation.Rules;

namespace Ore.Simulation.Volumes;

/// <summary>A rule that says which ground is open because of its owner, such as that of a platform at the stop where it stands. A <see cref="NavigationStop"/> is closed
/// while no rule says so.</summary>
/// <remarks>It is asked in each step before anybody moves and at the end, and after a load, also while it sleeps. So it works this out from the state and changes
/// nothing. If the owner is a volume, whoever stood on the ground when it closes comes to the nearest open ground, unless they ride on a platform.</remarks>
public interface IOpenGround
{
    /// <returns>The key of the ground, as in <see cref="INavigator.SetClosed"/>, or null for none.</returns>
    ulong? GetOpenGround(RuleAnswer rule);
}
