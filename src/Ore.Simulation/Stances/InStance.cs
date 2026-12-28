// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Stances;

/// <summary>For whom the rules of a stance are.</summary>
internal enum StancePart
{
    Group,
    Member,
    Leader,
    Summoned,
}

/// <summary>Gives its owner the rules of a stance for as long as it lasts. The group attaches it.</summary>
internal sealed record InStance(EntityId Group, DefinitionReference<StanceDefinition> Stance, StancePart Part) : RuleParameters;

internal sealed class InStanceRule : Rule<InStance>, IReactTo<Attached>, IReactTo<Awoke>
{
    private static readonly Refusal InStanceAlready = new("they are in this stance already") { Kind = new("ore:same-as-present") };

    internal static readonly StackId Stack = new("stances:given");

    protected internal override Lifetime? GetLifetime(InStance parameters) => Lifetime.UntilRemoved;

    protected internal override StackId? GetStack(InStance parameters) => Stack;

    protected internal override StackAnswer Meet(PresentRule present, in ArrivingRule<InStance> arriving) =>
        arriving.Parameters.Equals(present.Parameters) ? StackAnswer.KeepPresent(InStanceAlready) : StackAnswer.Replace;

    public void React(RuleContext rule, in Attached happened) => Give(rule);

    // What it gave has ended if the owner was dead, and is still there if they were away.
    public void React(RuleContext rule, in Awoke happened)
    {
        using RentedList<EntityId> given = new();
        rule.World.FindRulesAttachedBy(rule.Id, given.List);
        if (given.List.Count == 0)
        {
            Give(rule);
        }
    }

    private static void Give(RuleContext rule)
    {
        StanceDefinition stance = Parameters(rule).Stance.Definition;
        OrderedDictionary<string, RuleParameters> rules = Parameters(rule).Part switch
        {
            StancePart.Group => stance.Group,
            StancePart.Leader => stance.Leader,
            StancePart.Summoned => stance.Summoned ?? stance.Members,
            _ => stance.Members,
        };
        for (int index = 0; index < rules.Count; index++)
        {
            rule.Attach(rule.Owner, rules.GetAt(index).Value, Lasts.WithRule);
        }
    }
}
