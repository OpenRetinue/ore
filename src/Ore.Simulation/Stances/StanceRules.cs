// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Commands;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;

namespace Ore.Simulation.Stances;

/// <summary>The setup call for the stances of groups.</summary>
public static class StanceRules
{
    private static readonly Refusal InNoGroup = new("they are in no group");

    /// <summary>Adds the stances of the content, the rules <c>stances:offered</c> for a group that has them and <c>stances:chosen</c> for one that chooses by
    /// itself, and the commands <c>stance {who} {to} {alone}</c> and <c>set_group_fact {who} {fact} {to} {add}</c>. It comes after <see cref="RuleSchemaBuilder.AddGroups"/>.</summary>
    /// <param name="setup">The game.</param>
    /// <param name="folder">The folder of the stances, which may be empty.</param>
    /// <exception cref="InvalidOperationException">Groups are not declared yet.</exception>
    public static GroupStances AddStances(this GameSetup setup, string folder = "stances")
    {
        ArgumentNullException.ThrowIfNull(setup);
        RuleSchemaBuilder rules = setup.Rules;
        if (!rules.HasGroups)
        {
            throw new InvalidOperationException("Stances are declared after groups.");
        }
        DefinitionCatalog<StanceDefinition> catalog = setup.Content.AddDefinitions<StanceDefinition>(folder, optional: true);
        GroupStances stances = new(rules.States.AddState("stances:own", 1, RuleForms.Default.DefinitionId, isLasting: true));
        rules.AddOperation("stances:set", stances.Set);
        rules.AddRule("stances:offered", 1, new OffersStancesRule(stances));
        rules.AddRule("stances:given", 1, new InStanceRule());
        GroupNumbers.AddTo(setup.Facts);
        FactCommands.Add(setup.Commands, setup.Facts, "set_group_fact", static (rule, call, giver) =>
        {
            if (call.World.TryGetGroup(call["who"], out EntityId group))
            {
                giver.Follow(rule.SetFact(FactCommands.RequestOf(call, group)));
            }
            else
            {
                giver.Follow(rule.Refused(InNoGroup));
            }
        });
        rules.AddRule("stances:chosen", 1, new ChoosesStanceRule(stances, setup.Facts), StanceForms.Default.ChoosesStanceState);
        setup.Commands.Add(
            "stance",
            [CommandParameter.Somebody("who"), CommandParameter.Definition("to", catalog).AsOptional(), CommandParameter.Flag("alone").AsOptional()],
            stances.Set,
            static call => new SetStance(
                (call.Has("alone") && call.GetFlag("alone")) || !call.World.TryGetGroup(call["who"], out EntityId group) ? call["who"] : group,
                call.Has("to") ? call.GetDefinition<StanceDefinition>("to").Id : default));
        return stances;
    }
}
