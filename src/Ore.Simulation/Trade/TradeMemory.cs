// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Trade;

/// <summary>What was paid for an item in its last trade. A pile with a visitor keeps the lower of what was paid for its parts, so that nobody gets back more than they gave.</summary>
internal sealed class TradeMemory : ItemMemory<TradedPart>
{
    protected internal override bool EndsWith(WorldView world, EntityId holder) => IsStore(world, holder);

    protected internal override bool IsWrittenBy(WorldView world, EntityId asker) => IsStore(world, asker);

    protected internal override void Join(IReadOnlyList<TradedPart> pile, IReadOnlyList<TradedPart> other, List<TradedPart> joined) => joined.AddRange(LowerOf(pile, other));

    /// <summary>The lower of two in each amount, where one that is missing is 0.</summary>
    public static IEnumerable<TradedPart> LowerOf(IReadOnlyList<TradedPart> one, IReadOnlyList<TradedPart> other) =>
        one.Join(other, static part => part.Amount, static part => part.Amount, static (part, second) => part with { By = Math.Min(part.By, second.By) });

    private static bool IsStore(WorldView world, EntityId holder) => holder != default && world.Exists(holder) && world.FindParameters<Store>(holder) is not null;
}
