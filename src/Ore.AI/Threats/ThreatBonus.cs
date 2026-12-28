// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Content.Formulas;
using Ore.Simulation;
using Ore.Simulation.Combat;
using Ore.Simulation.Facts;
using Ore.Simulation.Rules;

namespace Ore.AI.Threats;

/// <summary>Whose threat a <see cref="ThreatBonus"/> changes.</summary>
public enum ThreatSide
{
    /// <summary>What its owner is to others.</summary>
    Made,

    /// <summary>What others are to its owner.</summary>
    Felt,
}

/// <summary>Changes how much of a threat its owner, or whoever wears it, becomes to others, or others to them, while a condition holds. Content calls it
/// <c>ai:threat-bonus</c>, which <see cref="ThreatRules.AddThreat"/> adds.</summary>
/// <param name="Of">Whose threat it changes.</param>
public sealed record ThreatBonus(ThreatSide Of) : RuleParameters
{
    /// <summary>The kinds of what was done that it is about, or none for all.</summary>
    public IReadOnlyList<DefinitionId> Kinds { get; init; } = [];

    /// <summary>What it adds.</summary>
    public double Add { get; init; }

    /// <summary>What it adds as a share, such as 0.5 for half as much again.</summary>
    public double Share { get; init; }

    /// <summary>What it multiplies by, 0 or more.</summary>
    public double Factor { get; init; } = 1;

    /// <summary>When it counts, read with <c>amount</c> and the roles <c>source</c> for whoever makes the threat and <c>target</c> for whoever feels it, or
    /// null for always.</summary>
    public Condition? When { get; init; }
}

internal sealed class ThreatBonusRule(FactNames names) : Rule<ThreatBonus>, IContribute<ThreatMade>
{
    private readonly FactNames _names = names;

    protected override string? FindFault(ThreatBonus parameters) =>
        !double.IsFinite(parameters.Add) || !double.IsFinite(parameters.Share) || !(parameters.Factor >= 0 && double.IsFinite(parameters.Factor))
            ? "what it adds is finite, and its factor is 0 or more"
            : parameters.When is { } when && _names.RolesIn(when).Any(static role => role is not (CombatRules.Source or CombatRules.Target or ThreatAmount.Role))
                ? "its condition reads a role that a threat does not have: there are only the '" + CombatRules.Source + "' and the '" + CombatRules.Target + "'"
            : NoticedBy.FindFault(parameters.Kinds);

    public void Contribute(RuleAnswer rule, in ThreatMade question, Role role, Contributions to)
    {
        ThreatBonus bonus = Parameters(rule);
        if (!(bonus.Of == ThreatSide.Made ? role.IsSource : role.IsTarget) || !IsAbout(bonus.Kinds, question.Kind) || !Holds(rule.World, bonus, question))
        {
            return;
        }
        to.Add(bonus.Add);
        to.Scale(bonus.Share);
        to.Multiply(bonus.Factor);
    }

    private static bool IsAbout(IReadOnlyList<DefinitionId> kinds, DefinitionId kind)
    {
        for (int index = 0; index < kinds.Count; index++)
        {
            if (kinds[index] == kind)
            {
                return true;
            }
        }
        return kinds.Count == 0;
    }

    private bool Holds(WorldView world, ThreatBonus bonus, in ThreatMade question)
    {
        if (bonus.When is not { } when)
        {
            return true;
        }
        FactScope scope = FactScope.Rent(_names, world, (CombatRules.Source, question.Source), (CombatRules.Target, question.Observer));
        scope.About = ThreatAmount.Of(question.Amount);
        try
        {
            return when.Holds(scope);
        }
        finally
        {
            scope.Return();
        }
    }
}
