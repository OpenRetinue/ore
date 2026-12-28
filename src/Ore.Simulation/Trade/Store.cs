// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Content.Formulas;
using Ore.Simulation.Rules;

namespace Ore.Simulation.Trade;

/// <summary>Its owner trades: a merchant, a chest that sells or a machine. Content calls it <c>items:store</c>. Each price has a formula for one of an item in each
/// amount in which it is paid, such as gold and iron. They read the <c>item</c>, the <c>store</c> and the <c>visitor</c>, as in
/// <c>{ "gold": "item.value * (1.5 - visitor.charm / 100)" }</c>.</summary>
public sealed record Store : RuleParameters
{
    /// <summary>What a visitor pays for an item of the store, by the ids of the amounts. A store without it sells nothing.</summary>
    public OrderedDictionary<string, Formula> Price { get; init; } = [];

    /// <summary>What a visitor gets for an item of theirs, by the ids of the amounts. A store without it buys nothing.</summary>
    public OrderedDictionary<string, Formula> Pays { get; init; } = [];

    /// <summary>What it has, in groups with a name for each. What it carries and no group has is its own, and so is what it wears.</summary>
    public OrderedDictionary<DefinitionId, StoreGroup> Stock { get; init; } = [];
}
