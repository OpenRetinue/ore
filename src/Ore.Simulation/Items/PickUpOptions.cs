// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Orders;
using Ore.Simulation.State;

namespace Ore.Simulation.Items;

/// <summary>How a game has items picked up.</summary>
public sealed record PickUpOptions
{
    /// <summary>The orders that a walk to the item and the picking up become part of.</summary>
    public required ActorOrders Orders { get; init; }

    /// <summary>How far from the middle of a body the item may lie, along the ground.</summary>
    public required float ReachMeters { get; init; }

    /// <summary>The same for one item, above 0, such as more for a large one, or null for <see cref="ReachMeters"/>.</summary>
    public Func<WorldView, EntityId, float?>? GetReach { get; init; }

    /// <summary>How long it takes from closing the hand to having the item.</summary>
    public float Seconds { get; init; }
}
