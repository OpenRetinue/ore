// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Trade;

/// <summary>Fills a group of a store from its table, and ends. A game attaches it to the store when somebody looks at the group. Once that has
/// happened, all who come later see the same: it is refused with <c>ore:same-as-present</c>, or only notes the visit for a group that <see cref="StoreGroup.Restocks"/>. <see cref="StockDrawn"/> tells that the goods are there.</summary>
/// <param name="Group">The group, by its name in <see cref="Store.Stock"/>.</param>
/// <param name="Visitor">Who looks at it, or the default for nobody.</param>
public sealed record DrawStock(DefinitionId Group, WeakId Visitor = default) : RuleParameters
{
    /// <summary>Whether it is filled anew also if its goods are there.</summary>
    public bool Anew { get; init; }
}
