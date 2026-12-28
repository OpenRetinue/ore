// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Characters.Equipment;
using Ore.Simulation.State;

namespace Ore.Simulation.Items;

/// <summary>Asks for somebody to use another of their <see cref="WeaponSets"/>. No item moves, so it needs neither room nor a requirement.
/// </summary>
/// <param name="Wearer">Who wears the sets.</param>
/// <param name="Number">The index of the set. Everybody begins with the first one.</param>
public readonly record struct ChooseSet(EntityId Wearer, int Number);
