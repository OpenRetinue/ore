// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Facts;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Definitions;

/// <summary>Reads the needs of items from their definitions.</summary>
internal sealed class ItemNeeds(EntityDefinitions definitions) : IItemNeeds
{
    public bool HasNeeds(WorldView world, EntityId item) =>
        definitions.TryGet(world, item, out EntityDefinition? definition) && definition.Needs.Count > 0;

    public IReadOnlyList<DefinitionId> FindUnmet(WorldView world, EntityId wearer, EntityId item)
    {
        if (!definitions.TryGet(world, item, out EntityDefinition? definition) || definition.Needs.Count == 0)
        {
            return [];
        }
        FactScope scope = FactScope.Rent(definitions.Names, world, FactNames.Owner, wearer);
        try
        {
            List<DefinitionId>? unmet = null;
            for (int index = 0; index < definition.Needs.Count; index++)
            {
                if (!definition.Needs[index].If.Holds(scope))
                {
                    (unmet ??= []).Add(definition.Needs[index].Reason);
                }
            }
            return unmet ?? (IReadOnlyList<DefinitionId>)[];
        }
        finally
        {
            scope.Return();
        }
    }
}
