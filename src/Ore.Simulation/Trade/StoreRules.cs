// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Content.Formulas;
using Ore.Simulation.Amounts;
using Ore.Simulation.Definitions;
using Ore.Simulation.Facts;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;

namespace Ore.Simulation.Trade;

/// <summary>The setup call for stores and what their items are worth.</summary>
public static class StoreRules
{
    internal const string Value = "value";
    internal const string ValueIn = "value_in";

    /// <summary>Adds the rule <c>items:store</c>, the roles <c>item</c>, <c>store</c> and <c>visitor</c>, and what formulas read of an item: the names
    /// <c>value</c>, <c>item_level</c>, <c>rarity_rank</c> and <c>traded_for</c>, as in <c>item.value</c>, and the functions <c>value_in(amount)</c> and
    /// <c>traded_for_in(amount)</c>.</summary>
    /// <param name="setup">The game, after <see cref="EntityRules.AddEntities(GameSetup, EntityOptions?)"/>.</param>
    /// <exception cref="InvalidOperationException">The game has no entities yet.</exception>
    public static Stores AddStores(this GameSetup setup)
    {
        ArgumentNullException.ThrowIfNull(setup);
        EntityDefinitions entities = setup.Entities ?? throw new InvalidOperationException("The entities are added before the stores.");
        FactNames names = setup.Facts;
        ListKind<DefinitionId> drawn = setup.Rules.States.AddList("items:drawn-groups", 1, RuleForms.Default.DefinitionId, isLasting: true);
        StateKind<DrawnFor> group = setup.Rules.States.AddState("items:group-of-store", 2, TradeForms.Default.DrawnFor, isLasting: true, endsWithHolder: true);
        ListKind<TradedPart> traded = setup.Rules.States.AddList(
            "items:traded-for", 1, TradeForms.Default.TradedPart, isLasting: true, memory: new TradeMemory(),
            comesBackAs: parts => setup.Amounts?.Definitions.WithCurrentIds(parts, static part => new(part.Amount), static (part, id) => part with { Amount = id.Value }) ?? parts);
        Stores stores = new(names, entities, () => setup.Amounts, drawn, group, traded);
        names.AddRole(StoreRule.Item);
        names.AddRole(StoreRule.OfStore);
        names.AddRole(StoreRule.Visitor);
        names.AddActorNumber(Value, (world, item) => (float)stores.GetValue(world, item));
        names.AddFunction(ActorFunction.Of<AmountDefinition>(ValueIn, FormulaType.Number, (world, item, amount) => (float)stores.GetValue(world, item, amount.Id.Value), isSteady: false));
        names.AddActorNumber("item_level", static (world, item) => Stores.GetLevel(world, item));
        names.AddActorNumber("rarity_rank", (world, item) => stores.GetRank(world, item));
        names.AddActorNumber("traded_for", (world, item) => (float)stores.GetTradedFor(world, item));
        names.AddFunction(ActorFunction.Of<AmountDefinition>("traded_for_in", FormulaType.Number, (world, item, amount) => (float)stores.GetTradedFor(world, item, amount.Id.Value), isSteady: false));
        RememberTradeOperation remember = new(traded);
        setup.Rules.AddOperation("items:remember-trade", remember);
        setup.Rules.AddRule(StoreRule.Name, 1, new StoreRule(stores, remember));
        FillStockOperation fill = new(drawn);
        setup.Rules.AddOperation("items:fill-stock", fill);
        ForgetStockOperation forget = new(drawn);
        setup.Rules.AddOperation("items:forget-stock", forget);
        TellOperation<StockRefilled> refilled = new(static told => told.Store);
        setup.Rules.AddOperation("items:refill-stock", refilled);
        setup.Rules.AddRule(DrawStockRule.Name, 2, new DrawStockRule(stores, fill, forget));
        setup.Rules.AddRule(KeptStockRule.Name, 1, new KeptStockRule(stores, forget, refilled), TradeForms.Default.KeptStockState);
        setup.AddLastStep(() => stores.FindProblems(setup.Content));
        return stores;
    }
}
