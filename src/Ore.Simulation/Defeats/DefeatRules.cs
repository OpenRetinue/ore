// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Actors;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;

namespace Ore.Simulation.Defeats;

/// <summary>The setup call for the defeat of groups.</summary>
public static class DefeatRules
{
    /// <summary>Adds the rule <c>groups:defeat</c>, with which a group is defeated when none of its members can go on. It comes after
    /// <see cref="RuleSchemaBuilder.AddGroups"/>.</summary>
    /// <param name="setup">The game.</param>
    /// <param name="life">The life of the members.</param>
    /// <exception cref="InvalidOperationException">Groups are not declared yet.</exception>
    public static GroupDefeats AddDefeats(this GameSetup setup, Life life)
    {
        ArgumentNullException.ThrowIfNull(setup);
        ArgumentNullException.ThrowIfNull(life);
        RuleSchemaBuilder rules = setup.Rules;
        if (!rules.HasGroups)
        {
            throw new InvalidOperationException("The defeat of groups is declared after groups.");
        }
        GroupDefeats defeats = new(rules.States.AddState("groups:defeat-stage", 1, DefeatForms.Default.DefeatStage, isLasting: true));
        TellOperation<ReturnsFromDefeat> tellReturn = new(static told => told.Who);
        TellOperation<MembersGetUp> getUp = new(static told => told.Group);
        rules.AddOperation("groups:change-defeat", defeats.Change);
        rules.AddOperation("groups:tell-return", tellReturn);
        rules.AddOperation("groups:get-up", getUp);
        rules.AddRule("groups:defeat", 1, new CanBeDefeatedRule(defeats, life, setup.Facts, tellReturn, getUp));
        return defeats;
    }
}
