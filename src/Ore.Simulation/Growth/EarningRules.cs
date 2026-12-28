// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Attributes;
using Ore.Simulation.Commands;
using Ore.Simulation.Definitions;
using Ore.Simulation.Facts;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;

namespace Ore.Simulation.Growth;

/// <summary>The setup call for experience that is earned in fights.</summary>
public static class EarningRules
{
    /// <summary>Adds the rule <see cref="EarnExperience"/>, which a game attaches to its world.</summary>
    /// <param name="setup">The game.</param>
    /// <param name="attributes">What rises.</param>
    /// <param name="options">What the game brings.</param>
    /// <exception cref="ArgumentException">It is added already.</exception>
    public static void AddEarning(this GameSetup setup, GameAttributes attributes, EarningOptions options)
    {
        ArgumentNullException.ThrowIfNull(setup);
        ArgumentNullException.ThrowIfNull(attributes);
        ArgumentNullException.ThrowIfNull(options);
        StateSchemaBuilder states = setup.Rules.States;
        Earning earning = new(
            attributes,
            options,
            setup.Facts,
            states.AddState("growth:credit", 1, GrowthForms.Default.Credit, isLasting: true),
            states.AddList("growth:harmed-by", 1, GrowthForms.Default.HarmBySide));
        setup.Rules.AddOperation("growth:credit-harm", earning.CreditHarm);
        setup.Rules.AddOperation("growth:credit-healing", earning.CreditHealing);
        setup.Rules.AddOperation("growth:credit-kill", earning.CreditKill);
        setup.Rules.AddRule("growth:earn", 1, new EarnExperienceRule(earning));
        setup.Rules.AddRule("growth:share", 1, new ShareExperienceRule(earning));
        setup.Commands.Add(
            "share_experience",
            [CommandParameter.Actor("who"), CommandParameter.Definition("attribute", id => attributes.Find(id) is { Grows: not null } found ? found : null, "an attribute that grows"), CommandParameter.Formula("amount", least: 0)],
            static call => new Attach(call["who"], new ShareExperience(new(call.GetDefinition<AttributeDefinition>("attribute")), call.GetNumber("amount"))),
            waits: false);
        if (options.ForKills is { } id)
        {
            attributes.NamedInCode.Add(new(id));
        }
        setup.AddLastStep(() => setup.Content.FindAll<ITrains>(nested: true)
            .SelectMany(static one => one.Value.Trained.OfType<DefinitionReference<AttributeDefinition>>(), static (one, trained) => (At: one, trained.Definition))
            .Where(static one => one.Definition.Grows is null)
            .Select(static one => one.At.Problem($"'{one.Definition.Id}' does not grow with experience, so nothing can train it.")));
        setup.AddLastStep(() => setup.Content.FindAll<EntityDefinition>()
            .Where(one => one.Value.Worth is { } worth && setup.Facts.RolesIn(worth).Any(static role => role != FactNames.Owner))
            .Select(static one => one.Problem("The worth reads the entity alone, so it has no names with a role such as 'target.level'.", ".worth")));
    }
}
