// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <summary>Asks for something to return to the active world, with all that it holds. Its rules wake before anything else happens
/// to it: first each is told <see cref="Awoke"/>, then what fell due meanwhile is told, and then what ran out ends.</summary>
public readonly record struct ReturnToWorld(EntityId Entity)
{
    /// <summary>How far from where its body left it may come to stand, in metres, with the same choice as
    /// <see cref="Movement.PutBodies.Within"/>, or null for exactly there. If there is no room, it stays away.
    /// It counts as in the way even if a rule of its own says <see cref="Movement.BodyBlocking.NotInTheWay"/>, since that rule sleeps
    /// while it is away. What it holds is not moved along, and whoever left on a <see cref="Movement.Fling"/> or a
    /// <see cref="Movement.Jump"/> goes on with that.</summary>
    public float? Within { get; init; }
}
