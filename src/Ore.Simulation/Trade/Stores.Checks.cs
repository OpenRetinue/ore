// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Content.Formulas;
using Ore.Simulation.Definitions;
using Ore.Simulation.Facts;
using Ore.Simulation.Rules;

namespace Ore.Simulation.Trade;

/// <content>What is wrong with a store or with the value of an item.</content>
public sealed partial class Stores
{
    internal string? FindFault(Store store)
    {
        if (store.Price.Count == 0 && store.Pays.Count == 0)
        {
            return "A store has a 'price', for what it sells, or 'pays', for what it buys, or both.";
        }
        foreach ((string id, Formula formula) in store.Price.Concat(store.Pays))
        {
            if (!Amounts.ContainsKey(id))
            {
                return NoAmount(id);
            }
            if (_names.RolesIn(formula).FirstOrDefault(static role => role is not (StoreRule.Item or StoreRule.OfStore or StoreRule.Visitor)) is { } other)
            {
                return $"A price reads the '{StoreRule.Item}', the '{StoreRule.OfStore}' and the '{StoreRule.Visitor}', each by its role in front as in '{StoreRule.Item}.{StoreRules.Value}', and not the '{other}'.";
            }
        }
        if (store.Stock.Values.Count(static group => group.TakesRest) > 1)
        {
            return "Only one group of a store takes the rest.";
        }
        foreach ((DefinitionId id, StoreGroup group) in store.Stock)
        {
            if (group is { Table: null, Takes.Count: 0, TakesRest: false })
            {
                return $"The group '{id}' never has anything. It has a 'table', or says what it 'takes', or has 'takesRest'.";
            }
            if (group.Restocks is { } seconds && !(group.Table is not null && seconds > 0 && float.IsFinite(seconds)))
            {
                return $"The group '{id}' has a 'table' to be filled from again, and 'restocks' after more than 0 seconds.";
            }
            if (group.Table is { } table && _entities.FindFaultOfStock(table.Definition) is { } fault)
            {
                return fault;
            }
        }
        return null;
    }

    /// <summary>Finds the values that cannot be read, and the prices that read what no item has.</summary>
    internal IEnumerable<ContentProblem> FindProblems(ContentCatalog content)
    {
        FoundValue<EntityDefinition>[] items = [.. content.FindAll<EntityDefinition>().Where(static one => one.Value.Value is not null)];
        bool isByAmount = items.Any(static one => one.Value.Value!.In.Count > 0);
        foreach (FoundValue<EntityDefinition> item in items)
        {
            ItemValue value = item.Value.Value!;
            if (value.Number is not null && isByAmount)
            {
                yield return item.Problem("Other items have a value for each amount, and a price can read only one of the two ways, so this one has it too, as in { \"gold\": 10 }.", ".value");
            }
            if (value.Number is { } number && FindFault(number) is { } fault)
            {
                yield return item.Problem(fault, ".value");
            }
            foreach ((string id, Formula formula) in value.In)
            {
                if ((Amounts.ContainsKey(id) ? FindFault(formula) : NoAmount(id)) is { } wrong)
                {
                    yield return item.Problem(wrong, $".value.{id}");
                }
            }
        }
        if (items.Length == 0)
        {
            yield break;
        }
        foreach (FoundValue<Store> store in content.FindAll<Store>(nested: true))
        {
            if (store.Value.Price.Concat(store.Value.Pays).Any(one => isByAmount ? ReadsNumber(one.Value) : ReadsByAmount(one.Value)))
            {
                yield return store.Problem(isByAmount
                    ? $"The items have a value for each amount, so a price reads '{StoreRule.Item}.{StoreRules.ValueIn}(gold)' and not '{StoreRule.Item}.{StoreRules.Value}', which is 0."
                    : $"The items have a single value, so a price reads '{StoreRule.Item}.{StoreRules.Value}' and not '{StoreRules.ValueIn}', which is 0.");
            }
        }
    }

    private static string NoAmount(string id) => $"There is no amount '{id}'.";

    private string? FindFault(Formula value) =>
        _names.RolesIn(value).Any(static role => role != FactNames.Owner) ? "The value reads the item alone, so it has no names with a role such as 'visitor.charm'. Those belong into the price of a store."
            : ReadsNumber(value) || ReadsByAmount(value) ? "The value cannot read itself."
            : null;

    private bool ReadsNumber(Formula formula) => formula.Variables.Any(variable => IsNamed(_names.Variables[variable].Name, StoreRules.Value));

    private bool ReadsByAmount(Formula formula) => formula.Functions.Any(function => IsNamed(_names.Functions[function].Name, StoreRules.ValueIn));

    // With or without a role in front.
    private static bool IsNamed(string read, string name) => read == name || read.EndsWith($".{name}", StringComparison.Ordinal);
}
