// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Orders;

namespace Ore.Simulation.Items;

/// <summary>How a game has items handed over.</summary>
public sealed record HandOverOptions
{
    /// <summary>The orders that the walk to the other and the giving become part of.</summary>
    public required ActorOrders Orders { get; init; }

    /// <summary>How far one body may be from the other, along the ground and between their sides.</summary>
    public required float ReachMeters { get; init; }

    /// <summary>How long it takes from holding the item out to the other having it.</summary>
    public float Seconds { get; init; }
}
