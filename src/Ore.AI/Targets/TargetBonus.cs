// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.AI.Decisions;
using Ore.Content.Formulas;
using Ore.Simulation.Combat;
using Ore.Simulation.Facts;
using Ore.Simulation.Rules;

namespace Ore.AI.Targets;

/// <summary>Makes some enemies more or less worth attacking for its owner, whatever choice they are chosen by. All of them count together. Content calls it <c>ai:target-bonus</c>.</summary>
/// <param name="Add">What it adds to the score of an enemy, see <see cref="AgainstEnemies.Prefers"/>. Below 0 they are avoided.</param>
public sealed record TargetBonus(double Add) : RuleParameters
{
    /// <summary>For which enemies it counts, or null for all. It reads what <see cref="AgainstEnemies.Prefers"/> reads.</summary>
    public Condition? When { get; init; }
}

internal sealed class TargetBonusRule(FactNames names) : Rule<TargetBonus>
{
    private readonly FactNames _names = names;

    protected override string? FindFault(TargetBonus parameters) =>
        !double.IsFinite(parameters.Add) ? "'add' is finite"
        : parameters.When is { } when ? EnemyNames.FindFault("'when'", _names.RolesIn(when), _names.NamesRole(when, CombatRules.Source), hasShare: true)
        : null;
}
