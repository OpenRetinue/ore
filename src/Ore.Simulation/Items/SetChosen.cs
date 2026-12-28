// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Items;

/// <summary>Told when somebody uses another set. The rules of the items that were put away fall asleep, and those of the others wake.
/// </summary>
/// <param name="Wearer">Who wears the sets.</param>
/// <param name="Before">The index of the set that was in use.</param>
/// <param name="After">The index of the set that is in use now.</param>
public readonly record struct SetChosen(EntityId Wearer, int Before, int After);
