// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Items;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Trade;

/// <summary>The new goods that were asked for are there.</summary>
internal readonly record struct StockRefilled(EntityId Store, DefinitionId Group);

/// <summary>Whoever buys something endless gets the one that lay there, and the store a new one. So a trade need not know of it.</summary>
internal sealed class KeptStockRule(Stores stores, ForgetStockOperation forget, TellOperation<StockRefilled> tell)
    : Rule<KeptStock, KeptStockState>, IReactTo<StockDrawn>, IReactTo<StockForgotten>, IReactTo<ItemsChanged>, IReactTo<StockRefilled>, IReactTo<Awoke>, IReactToTimer<KeptStockRule.Clock>
{
    public const string Name = "items:kept-stock";

    private readonly Stores _stores = stores;
    private readonly ForgetStockOperation _forget = forget;
    private readonly TellOperation<StockRefilled> _tell = tell;

    internal enum Clock
    {
        Restock,
    }

    protected internal override Lifetime? GetLifetime(KeptStock parameters) => Lifetime.UntilRemoved;

    protected internal override bool IsLasting(KeptStock parameters) => true;

    public void React(RuleContext rule, in StockDrawn happened)
    {
        if (happened.Group == Parameters(rule).Group && Stores.FindGroup(rule.World, rule.Owner, happened.Group)?.Restocks is { } seconds)
        {
            rule.StartTimer(Clock.Restock, seconds, countsWhileAsleep: true);
        }
    }

    public void ReactToTimer(RuleContext rule, Clock timer, int times) => rule.Request(_forget, new StockForgotten(rule.Owner, Parameters(rule).Group));

    public void React(RuleContext rule, in StockForgotten happened)
    {
        if (happened.IsReplaced && happened.Group == Parameters(rule).Group)
        {
            rule.End();
        }
    }

    public void React(RuleContext rule, in Awoke happened) => Refill(rule);

    public void React(RuleContext rule, in ItemsChanged happened)
    {
        if (happened.Holder != rule.Owner)
        {
            return;
        }
        if (State(rule).IsAsked)
        {
            SetState(rule, new(IsAsked: true, IsStale: true));
            return;
        }
        Refill(rule);
    }

    public void React(RuleContext rule, in StockRefilled happened)
    {
        if (happened.Group != Parameters(rule).Group)
        {
            return;
        }
        bool isStale = State(rule).IsStale;
        SetState(rule, default);
        if (isStale)
        {
            Refill(rule);
        }
    }

    // Only when something has left.
    [IgnoreAllocation]
    private void Refill(RuleContext rule)
    {
        KeptStock kept = Parameters(rule);
        if (kept.Endless.Count == 0 || _stores.FindMissing(rule.World, rule.Owner, kept) is not { Count: > 0 } missing)
        {
            return;
        }
        SetState(rule, new(IsAsked: true, IsStale: false));
        foreach (NewEntity item in missing)
        {
            rule.Create(item, Lasts.ByItself);
        }
        rule.Request(_tell, new StockRefilled(rule.Owner, kept.Group));
    }
}
