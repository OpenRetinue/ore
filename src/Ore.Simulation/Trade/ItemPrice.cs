// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Trade;

/// <summary>Asks what one of an item costs of one amount in a trade. Rules of the store, of the visitor and of the world contribute to it through
/// <see cref="IContribute{TQuestion}"/>, such as for a discount of a guild.</summary>
/// <param name="Item">The item.</param>
/// <param name="Count">How many change hands, for a lower price of many.</param>
/// <param name="Store">Who trades.</param>
/// <param name="Visitor">Who comes to them.</param>
/// <param name="Side">Who sells.</param>
/// <param name="Amount">The amount in which it is paid, such as gold.</param>
/// <param name="Base">The price of one without any contribution.</param>
public readonly record struct ItemPrice(EntityId Item, int Count, EntityId Store, EntityId Visitor, TradeSide Side, Amount Amount, double Base);

internal sealed class ItemPriceValue : Value<ItemPrice>
{
    protected internal override void Describe(in ItemPrice question, QuestionScope scope)
    {
        scope.AddTarget(question.Store);
        scope.SetSource(question.Visitor);
        scope.SetMeans(question.Item);
    }

    protected internal override double GetBase(in ItemPrice question, WorldView world) => question.Base;
}
