// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Abilities;

/// <summary>One use of an item in a plan of <see cref="Abilities.PlanGiving"/>.</summary>
/// <param name="User">Who uses it, on themselves.</param>
/// <param name="Item">The item, which another of the group may hold.</param>
/// <param name="OfUse">How much of what is missing it gives them.</param>
public readonly record struct PlannedGift(EntityId User, EntityId Item, double OfUse);
