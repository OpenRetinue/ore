// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation;
using Ore.Simulation.State;

namespace Ore.AI.Decisions;

/// <summary>Whether a world has ever had a brain that counts enemies from their order on, see <see cref="AttackMoment.Order"/>. While it has none, nobody has to be told of an order.</summary>
internal sealed class CountingFromOrder
{
    // The brains of a world that was loaded are told of nothing, so they are looked for once.
    private CountingFromOrder(WorldView world)
    {
        List<EntityId> brains = [];
        world.FindRules<Brain>(brains);
        IsThere = brains.Exists(brain => ((Brain)world.GetParameters(brain)).CountsFromOrder);
    }

    public bool IsThere { get; private set; }

    public static CountingFromOrder In(WorldView world) => world.PerWorld(static world => new CountingFromOrder(world));

    /// <summary>Notes a brain before it is attached.</summary>
    public void Note(Brain brain) => IsThere |= brain.CountsFromOrder;
}
