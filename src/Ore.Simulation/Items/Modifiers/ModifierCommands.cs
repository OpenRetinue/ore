// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Commands;
using Ore.Simulation.Definitions;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;

namespace Ore.Simulation.Items.Modifiers;

/// <summary>The command that raises an item by a rarity.</summary>
internal static class ModifierCommands
{
    private static readonly Refusal NotTheirs = new("they do not have such an item") { Kind = ItemRefusals.Elsewhere };

    public static void AddTo(GameSetup setup, ItemModifiers modifiers) =>
        setup.Commands.Add(
            "upgrade_item",
            [
                CommandParameter.Somebody("who").AsPresent(),
                CommandParameter.Known(
                    "item", "an item or a mark of one",
                    name => DefinitionId.TryCreate(name, out DefinitionId id) && setup.Entities?.All.Any(one => one.IsItem && (one.Id == id || one.Marks.Contains(id))) == true),
            ],
            (rule, call, giver) =>
            {
                EntityId item = Find(rule.World, setup.Entities!, modifiers, call["who"], new DefinitionId(call.GetText("item")));
                if (item == default)
                {
                    giver.Follow(rule.Refused(NotTheirs));
                    return;
                }
                giver.Follow(modifiers.Upgrade(rule, item, by: call["who"]));
            });

    // What is worn comes first, and one that can be raised before any that cannot.
    private static EntityId Find(WorldView world, EntityDefinitions entities, ItemModifiers modifiers, EntityId who, DefinitionId name)
    {
        List<EntityId> all = [];
        world.FindHeld(who, all);
        List<EntityId> inside = [];
        for (int index = 0; index < all.Count; index++)
        {
            world.FindHeld(all[index], inside);
            all.AddRange(inside);
        }
        return all.Where(item => entities.TryGet(world, item, out EntityDefinition? what) && (what.Id == name || what.Marks.Contains(name)))
            .OrderBy(item => modifiers.FindUpgrade(world, item, out _) is null ? 0 : 1)
            .ThenBy(item => world.GetSlots(item).IsEmpty ? 1 : 0)
            .FirstOrDefault();
    }
}
