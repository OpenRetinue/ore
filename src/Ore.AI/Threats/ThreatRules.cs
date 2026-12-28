// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content.Formulas;
using Ore.Simulation.Combat;
using Ore.Simulation.Facts;
using Ore.Simulation.Setup;

namespace Ore.AI.Threats;

/// <summary>Lets content say how much of a threat something is.</summary>
public static class ThreatRules
{
    /// <summary>Adds the rules <see cref="FeelsThreat"/> and <see cref="ThreatBonus"/>, the command
    /// <c>change_threat {who} {of} {factor} {add} {shareOfGreatest}</c>, the roles <c>source</c>, <c>target</c> and
    /// <c>healed</c>, and the name <c>amount</c> for their formulas.</summary>
    /// <param name="setup">The game.</param>
    /// <param name="awareness">What <see cref="AwarenessRules.AddAwareness"/> has given.</param>
    /// <exception cref="ArgumentException">They are added already.</exception>
    public static void AddThreat(this GameSetup setup, Awareness awareness)
    {
        ArgumentNullException.ThrowIfNull(setup);
        ArgumentNullException.ThrowIfNull(awareness);
        FactNames names = setup.Facts;
        setup.Rules.AddRule("ai:threat", 1, new FeelsThreatRule(names, awareness));
        setup.Rules.AddRule("ai:threat-bonus", 1, new ThreatBonusRule(names));
        setup.Rules.AddRule("ai:change-threat", 1, new ChangesThreatRule(awareness));
        ChangesThreat.AddCommand(setup.Commands);
        names.AddRole(CombatRules.Source);
        names.AddRole(CombatRules.Target);
        names.AddRole(FeelsThreat.Healed);
        names.AddName(new GameName(ThreatAmount.Name, FormulaType.Number, static scope => scope.About is ThreatAmount amount ? (float)amount.Value : 0)
        {
            Roles = [ThreatAmount.Role],
        });
        awareness.Threats.Names = names;
    }
}
