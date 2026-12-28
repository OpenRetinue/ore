// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <summary>Says which items need something of their wearer. One whose need fails stays on and does nothing.</summary>
internal interface IItemNeeds
{
    bool HasNeeds(WorldView world, EntityId item);

    /// <summary>The reasons of the needs that do not hold.</summary>
    IReadOnlyList<DefinitionId> FindUnmet(WorldView world, EntityId wearer, EntityId item);
}
