// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Definitions;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;

namespace Ore.Simulation.Groups;

/// <summary>The setup call for groups that somebody joins by the name of the group.</summary>
public static class BelongingRules
{
    /// <summary>Adds the rule <c>groups:belongs</c>, by which somebody joins the group with a name as soon as they are there. It comes after <see cref="RuleSchemaBuilder.AddGroups"/>.</summary>
    /// <param name="setup">The game.</param>
    /// <param name="entities">What the groups are made from.</param>
    /// <exception cref="InvalidOperationException">Groups are not declared yet.</exception>
    public static void AddBelonging(this GameSetup setup, EntityDefinitions entities)
    {
        ArgumentNullException.ThrowIfNull(setup);
        ArgumentNullException.ThrowIfNull(entities);
        if (!setup.Rules.HasGroups)
        {
            throw new InvalidOperationException("Who belongs together is declared after groups.");
        }
        setup.Rules.AddRule("groups:belongs", 1, new BelongsToRule(entities));
        setup.AddLastStep(() => setup.Content.FindAll<BelongsTo>().Where(static one => !one.Value.What.Definition.IsGroup)
            .Select(static one => one.Problem($"'{one.Value.What.Id}' is no group, so nobody can belong to it.", ".what")));
    }
}
