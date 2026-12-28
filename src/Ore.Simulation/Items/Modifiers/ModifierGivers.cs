// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using Ore.Content;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Items.Modifiers;

/// <summary>Lets the rules that a modifier gives count whenever their item does, beside those that skills give.</summary>
internal sealed class ModifierGivers(IRuleGivers? others, ItemModifiers modifiers) : IRuleGivers
{
    public bool IsKnown(DefinitionId name) => others?.IsKnown(name) == true;

    public bool IsGiven(WorldView world, EntityId who, DefinitionId giver) =>
        world.IsItem(who) ? modifiers.Catalog.TryGet(giver, out _) : others?.IsGiven(world, who, giver) == true;

    public bool CanDecide(RuleParameters rule) => others?.CanDecide(rule) != false;
}
