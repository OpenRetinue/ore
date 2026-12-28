// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Movement;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Orders;

/// <summary>What else moves the body of an order.</summary>
internal enum BodyHolder
{
    None,

    /// <summary>Something that is over soon, such as a throw.</summary>
    Passing,

    /// <summary>Another walk, or <see cref="Steer"/>.</summary>
    Mover,
}

internal static class BodyHolders
{
    /// <param name="world">The world.</param>
    /// <param name="body">Whose body.</param>
    /// <param name="moves">The claim on it.</param>
    /// <param name="own">The walk of the order, or the default.</param>
    public static BodyHolder Find(WorldView world, EntityId body, ConditionKind moves, EntityId own)
    {
        foreach (HeldClaim claim in world.GetClaims(body, moves))
        {
            if (claim.Rule != own)
            {
                return world.GetParameters(claim.Rule) is IMover ? BodyHolder.Mover : BodyHolder.Passing;
            }
        }
        return BodyHolder.None;
    }
}
