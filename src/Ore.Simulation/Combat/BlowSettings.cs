// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content.Formulas;
using Ore.Simulation.Facts;

namespace Ore.Simulation.Combat;

/// <summary>The steps of a blow that a game chooses, and the limits of resistance. Content gives it in the file that
/// <see cref="CombatRules.AddBlowSteps"/> names; a game that has none keeps the defaults.</summary>
public sealed record BlowSettings
{
    /// <summary>The steps by which a target avoids a blow that would hit, in order.</summary>
    public IReadOnlyList<AvoidanceStep> Avoidance { get; init; } = [];

    /// <summary>The steps that lower what a blow does after resistance, in order, such as armour.</summary>
    public IReadOnlyList<MitigationStep> Mitigation { get; init; } = [];

    /// <summary>The most share of any kind that is resisted, or null for no limit but that of the kind. 1 is all of it.</summary>
    public double? MostResisted { get; init; }

    /// <summary>The least share of any kind that is resisted, or null for no limit but that of the kind. Below 0 the harm grows.</summary>
    public double? LeastResisted { get; init; }

    internal static readonly BlowSettings None = new();

    /// <param name="names">The names of the game, or null for steps made in code, which read none.</param>
    internal IEnumerable<(string Member, string Fault)> FindFaults(FactNames? names)
    {
        IEnumerable<(string Member, Formula Formula)> formulas = Avoidance
            .Select(static (step, index) => ($"$.avoidance[{index}].chance", step?.Chance ?? Formula.FromNumber(0)))
            .Concat(Mitigation.SelectMany(static (step, index) => (step?.Formulas ?? []).Select(one => ($"$.mitigation[{index}]{one.Member}", one.Formula))));
        foreach ((string member, Formula formula) in formulas.Where(static one => !one.Formula.IsConstant))
        {
            if (names is null)
            {
                yield return (member, "Only a step from content can read names.");
            }
            else if (names.RolesIn(formula).Any(static role => role is not (CombatRules.Source or CombatRules.Target)))
            {
                yield return (member, $"A blow has only the '{CombatRules.Source}' and the '{CombatRules.Target}', as in '{CombatRules.Target}.strength'.");
            }
        }
        for (int index = 0; index < Avoidance.Count; index++)
        {
            if (Avoidance[index] is null)
            {
                yield return ($"$.avoidance[{index}]", "There is no step.");
            }
            else if (Avoidance[index].FindFault() is { } fault)
            {
                yield return ($"$.avoidance[{index}]", fault);
            }
        }
        for (int index = 0; index < Mitigation.Count; index++)
        {
            if (Mitigation[index] is null)
            {
                yield return ($"$.mitigation[{index}]", "There is no step.");
            }
            else if (Mitigation[index].FindFault() is { } fault)
            {
                yield return ($"$.mitigation[{index}]", fault);
            }
        }
        if (MostResisted is { } most && !double.IsFinite(most))
        {
            yield return ("$.mostResisted", "It is not finite.");
        }
        if (LeastResisted is { } least && (!double.IsFinite(least) || least > (MostResisted ?? double.PositiveInfinity)))
        {
            yield return ("$.leastResisted", "It is not finite, or above the most.");
        }
    }
}
