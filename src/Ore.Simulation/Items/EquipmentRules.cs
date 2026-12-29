// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Definitions;
using Ore.Simulation.Setup;

namespace Ore.Simulation.Items;

/// <summary>The setup call for who wears what and where.</summary>
public static class EquipmentRules
{
    /// <summary>Adds the folder of the <see cref="EquipmentLayout"/>s, which <see cref="EntityDefinition.Equipment"/> names, so that content says who wears what
    /// and where.</summary>
    /// <param name="setup">The game.</param>
    /// <param name="entities">The definitions, which say what an item takes.</param>
    /// <param name="folder">The folder of the layouts, which may be empty.</param>
    /// <exception cref="ArgumentException">They are added already, or the game gives <see cref="ItemOptions.LayoutOf"/> itself.</exception>
    public static Equipment AddEquipment(this GameSetup setup, EntityDefinitions entities, string folder = "equipment")
    {
        ArgumentNullException.ThrowIfNull(setup);
        ArgumentNullException.ThrowIfNull(entities);
        SlotNames names = setup.Rules.SlotNames;
        DefinitionCatalog<EquipmentLayout> layouts = setup.Content.AddDefinitions<EquipmentLayout>(folder, optional: true, check: FindFaults);
        Lazy<int> numbered = new(() =>
        {
            int count = layouts.All.SelectMany(static layout => layout.Slots.Keys).Distinct(StringComparer.Ordinal).Count();
            foreach (EquipmentLayout layout in count > SlotNames.Most ? [] : layouts.All)
            {
                names.Get(layout);
            }
            return count;
        });
        Equipment equipment = new(entities, names, numbered);
        setup.Rules.SetEquipment(equipment);
        setup.Equipment = equipment;
        setup.AddLastStep(() =>
        {
            // So that names are known before anybody wears something.
            if (numbered.Value > SlotNames.Most)
            {
                return [new ContentProblem { Path = folder, Code = ContentErrors.Invalid, Message = $"The layouts have {numbered.Value} names of slots together, more than {SlotNames.Most}." }];
            }
            return FindFaultyItems();
        });
        return equipment;

        IEnumerable<ContentProblem> FindFaultyItems()
        {
            foreach (FoundValue<EntityDefinition> found in setup.Content.FindAll<EntityDefinition>().Where(static one => one.Value.Takes.Count > 0))
            {
                foreach (string what in found.Value.Takes.Keys.Where(what => !layouts.All.Any(layout =>
                    layout.Slots.ContainsKey(what) || (DefinitionId.TryCreate(what, out DefinitionId kind) && layout.Slots.ContainsValue(kind)))))
                {
                    yield return found.Problem($"No layout has a slot '{what}' or one of this kind.", $".takes.{what}");
                }
            }
        }

        static IEnumerable<DefinitionFault> FindFaults(EquipmentLayout layout)
        {
            if (layout.Slots.Keys.FirstOrDefault(name => string.IsNullOrWhiteSpace(name) || layout.Slots.Any(slot => slot.Value.Value == name && slot.Key != name)) is { } both)
            {
                yield return new($"$.slots.{both}", $"'{both}' is the name of a slot and a kind too, so an item could mean either.");
            }
            foreach (string kind in layout.Fills.Keys.Where(kind => !layout.Slots.Values.Any(one => one.Value == kind)))
            {
                yield return new($"$.fills.{kind}", $"No slot is of the kind '{kind}'.");
            }
            HashSet<string> seen = new(StringComparer.Ordinal);
            for (int index = 0; index < layout.Sets.Count; index++)
            {
                if (layout.Sets[index].Count == 0)
                {
                    yield return new($"$.sets[{index}]", "A set has a slot at least.");
                }
                foreach (string name in layout.Sets[index])
                {
                    if (!layout.Slots.ContainsKey(name))
                    {
                        yield return new($"$.sets[{index}]", $"There is no slot '{name}'.");
                    }
                    else if (!seen.Add(name))
                    {
                        yield return new($"$.sets[{index}]", $"The slot '{name}' is in a set already.");
                    }
                }
            }
        }
    }
}
