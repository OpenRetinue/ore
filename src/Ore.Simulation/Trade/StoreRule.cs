// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Items;
using Ore.Simulation.Rules;

namespace Ore.Simulation.Trade;

/// <summary>Says what is paid when somebody trades with its owner.</summary>
internal sealed class StoreRule(Stores stores, RememberTradeOperation remember) : Rule<Store>, IAskPayment, IReactTo<ItemsTraded>
{
    public const string Name = "items:store";

    public const string Item = "item";
    public const string OfStore = "store";
    public const string Visitor = "visitor";

    private readonly Stores _stores = stores;
    private readonly RememberTradeOperation _remember = remember;

    protected internal override Lifetime? GetLifetime(Store parameters) => Lifetime.UntilRemoved;

    protected internal override StackId? GetStack(Store parameters) => new(Name);

    protected internal override StackAnswer Meet(PresentRule present, in ArrivingRule<Store> arriving) => StackAnswer.Replace;

    public Refusal? AskPayment(RuleAnswer rule, in MoveItems request, List<Payment> payments) => _stores.AskPayment(rule.World, rule.Owner, Parameters(rule), request, payments);

    public void React(RuleContext rule, in ItemsTraded happened)
    {
        // Each by itself, since one may be used up in the same step.
        foreach (RememberTrade traded in _stores.ShareOut(rule.World, Parameters(rule), happened))
        {
            rule.Request(_remember, traded).MayBeRefused();
        }
    }

    protected internal override string? FindFault(Store parameters) => _stores.FindFault(parameters);
}
