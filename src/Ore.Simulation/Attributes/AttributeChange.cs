// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Content.Formulas;
using Ore.Simulation.Facts;
using Ore.Simulation.Rules;

namespace Ore.Simulation.Attributes;

/// <summary>Changes the current value of an attribute of its owner, or of whoever wears the item, is in the volume or belongs to the group. Content calls
/// it <c>attributes:change</c>, as in <c>{ "rule": "attributes:change", "of": "strength", "add": 5 }</c>. The formulas read whoever has the attribute.
/// </summary>
/// <param name="Of">The attribute.</param>
public sealed record AttributeChange(DefinitionReference<AttributeDefinition> Of) : RuleParameters
{
    /// <summary>What is added at first.</summary>
    public Formula? Add { get; init; }

    /// <summary>A share that is added to those of others, such as 0.2 for a fifth more.</summary>
    public Formula? Share { get; init; }

    /// <summary>By what the result is multiplied then.</summary>
    public Formula? Factor { get; init; }

    /// <summary>What it is at least, after all that is added and multiplied.</summary>
    public Formula? AtLeast { get; init; }

    /// <summary>What it is at most, after all that is added and multiplied.</summary>
    public Formula? AtMost { get; init; }

    /// <summary>What it is, whatever others contribute, unless one of them has a higher <see cref="Priority"/>.</summary>
    public Formula? Set { get; init; }

    /// <summary>Which <see cref="Set"/> counts if several rules have one: that with the highest number, and of equal ones that of the rule attached last.</summary>
    public int Priority { get; init; }

    internal IEnumerable<Formula> Formulas => new[] { Add, Share, Factor, AtLeast, AtMost, Set }.OfType<Formula>();
}

internal sealed class AttributeChangeRule(FactNames names) : Rule<AttributeChange>, IContribute<AttributeValue>, INamesAttributes<AttributeChange>
{
    private readonly FactNames _names = names;

    // Formulas tell of all that they read.
    public bool IsSteady => true;

    public void NameAttributes(AttributeChange parameters, List<DefinitionId> attributes) => attributes.Add(parameters.Of.Id);

    public void Contribute(RuleAnswer rule, in AttributeValue question, Role role, Contributions to)
    {
        AttributeChange change = Parameters(rule);
        FactScope scope = FactScope.Rent(_names, rule.World, FactNames.Owner, question.Who);
        scope.Rule = rule.Id;
        try
        {
            if (change.Add is { } add)
            {
                to.Add(add.Evaluate(scope));
            }
            if (change.Share is { } share)
            {
                to.Scale(share.Evaluate(scope));
            }
            if (change.Factor is { } factor)
            {
                to.Multiply(factor.Evaluate(scope));
            }
            if (change.AtLeast is { } least)
            {
                to.AtLeast(least.Evaluate(scope));
            }
            if (change.AtMost is { } most)
            {
                to.AtMost(most.Evaluate(scope));
            }
            if (change.Set is { } set)
            {
                to.Set(set.Evaluate(scope), change.Priority);
            }
        }
        finally
        {
            scope.Return();
        }
    }
}
