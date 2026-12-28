// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Facts;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Things;

/// <summary>How a game uses things.</summary>
public sealed record UsableOptions
{
    /// <summary>The mechanisms, which using a thing moves.</summary>
    public required Mechanisms Mechanisms { get; init; }

    /// <summary>The movement, by which somebody goes to a thing and turns to it.</summary>
    public required BodyMovement Movement { get; init; }

    /// <summary>The orders that going to a thing and using it become part of.</summary>
    public required ActorOrders Orders { get; init; }

    /// <summary>What <see cref="Usable.Needs"/> read, for the user, who comes first, and the thing. Without it they can read the
    /// facts of the world, and the user with the role <see cref="Usables.User"/>.</summary>
    public Func<WorldView, EntityId, EntityId, FactScope>? GetScope { get; init; }
}
