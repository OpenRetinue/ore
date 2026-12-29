// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Combat;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;

namespace Ore.Simulation.Items;

/// <summary>The setup call for items that belong together.</summary>
public static class ItemSetRules
{
    /// <summary>Adds the folder of the <see cref="ItemSetDefinition"/>s, whose rules act for whoever wears enough of their pieces.</summary>
    /// <param name="setup">The game.</param>
    /// <param name="folder">The folder, which may be empty.</param>
    /// <exception cref="ArgumentException">They are added already.</exception>
    public static ItemSets AddItemSets(this GameSetup setup, string folder = "item_sets")
    {
        ArgumentNullException.ThrowIfNull(setup);
        ItemSets sets = new(
            setup.Content.AddDefinitions<ItemSetDefinition>(folder, optional: true, check: FindFaults), () => setup.Entities, setup.Rules.States.AddFlag("ore:carries-item-set", isLasting: true));
        setup.Rules.ItemSets = sets;
        setup.AddFirstStep(() =>
        {
            if (setup.Entities is { } entities)
            {
                entities.ItemSets = sets;
            }
        });
        setup.AddLastStep(() => setup.Content.FindAll<ItemSetDefinition>().SelectMany(found => FindStepsOutOfReach(found, sets.GetPieces(found.Value.Id).Count)));
        return sets;
    }

    private static IEnumerable<DefinitionFault> FindFaults(ItemSetDefinition set)
    {
        for (int index = 0; index < set.Steps.Count; index++)
        {
            ItemSetStep step = set.Steps[index];
            if (step.Pieces.Least < 1)
            {
                yield return new($"$.steps[{index}].pieces", "A step begins with 1 piece or more.");
            }
            foreach ((string name, RuleParameters rule) in step.Gives)
            {
                if (rule is WeaponHarm or WeaponNumberBonus)
                {
                    yield return new($"$.steps[{index}].gives.{name}", "It is about the blows of one weapon, and a set is none.");
                }
            }
        }
    }

    private static IEnumerable<ContentProblem> FindStepsOutOfReach(FoundValue<ItemSetDefinition> set, int pieces) =>
        set.Value.Steps.Index().Where(step => step.Item.Pieces.Least > pieces)
            .Select(step => set.Problem($"Nobody can wear so many: '{set.Value.Id}' has {pieces} different pieces.", $".steps[{step.Index}].pieces"));
}
