// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Runtime.CompilerServices;
using Ore.Simulation.Actors;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Abilities;

/// <summary>What the answer of a rule costs somebody, such as the shot that it turns away, by the names of <see cref="AbilityOptions.Amounts"/>.</summary>
internal sealed class AnswerCosts(Abilities abilities)
{
    private readonly Abilities _abilities = abilities;
    private readonly ConditionalWeakTable<IReadOnlyDictionary<string, float>, (Amount Amount, double Cost)[]> _costs = [];

    [IgnoreAllocation]
    public string? FindFault(IReadOnlyDictionary<string, float> costs) =>
        costs.Keys.FirstOrDefault(name => !_abilities.Amounts.ContainsKey(name)) is { } other ? $"the game has no amount '{other}' for abilities"
        : costs.Keys.Any(name => _abilities.Amounts[name] is Life) ? "it cannot cost life, since nobody would die of it"
        : costs.Values.Any(static cost => !(cost >= 0 && float.IsFinite(cost))) ? "'costs' are not below 0"
        : null;

    /// <summary>Has all of it paid if the answer is applied, or nothing if not all of it is there.</summary>
    /// <param name="rule">The rule that answers.</param>
    /// <param name="costs">What it costs.</param>
    /// <param name="payer">Who pays, or null for the owner of the rule or whoever wears it.</param>
    [NoAllocation]
    public bool TryPay(RuleAnswer rule, IReadOnlyDictionary<string, float> costs, EntityId? payer = null)
    {
        if (costs.Count == 0)
        {
            return true;
        }
        (Amount Amount, double Cost)[] each = AmountsOf(costs);
        foreach ((Amount amount, double cost) in each)
        {
            if ((payer is { } who ? rule.GetLeft(who, amount) : rule.GetLeft(amount)) < cost)
            {
                return false;
            }
        }
        foreach ((Amount amount, double cost) in each)
        {
            if (payer is { } who)
            {
                rule.PayIfApplied(who, amount, cost);
            }
            else
            {
                rule.PayIfApplied(amount, cost);
            }
        }
        return true;
    }

    // Once for each that content gives, and for each that comes from a save.
    [IgnoreAllocation]
    private (Amount Amount, double Cost)[] AmountsOf(IReadOnlyDictionary<string, float> costs)
    {
        if (!_costs.TryGetValue(costs, out (Amount, double)[]? each))
        {
            each = [.. costs.Select(one => (_abilities.Amounts[one.Key], (double)one.Value))];
            _costs.AddOrUpdate(costs, each);
        }
        return each;
    }
}
