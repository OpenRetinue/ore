// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.State;

namespace Ore.Simulation.Trade;

/// <summary>Somebody has looked at a group of a store, and its goods are there.</summary>
/// <param name="Store">The store.</param>
/// <param name="Group">The group.</param>
/// <param name="Visitor">Who looked at it, or the default for nobody.</param>
/// <param name="Lost">How many piles found no room in the store, and were not made.</param>
public readonly record struct StockDrawn(EntityId Store, DefinitionId Group, EntityId Visitor, int Lost)
{
    /// <summary>Whether they were drawn just now, and not at an earlier visit.</summary>
    public bool IsNew { get; init; } = true;
}
