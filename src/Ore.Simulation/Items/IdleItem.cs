// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.State;

namespace Ore.Simulation.Items;

/// <summary>An item that is worn and does nothing, since its wearer lacks what it needs.</summary>
/// <param name="Item">The item.</param>
/// <param name="Reasons">The reasons of its needs that do not hold.</param>
public readonly record struct IdleItem(EntityId Item, IReadOnlyList<DefinitionId> Reasons);
