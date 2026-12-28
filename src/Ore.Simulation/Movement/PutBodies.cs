// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


namespace Ore.Simulation.Movement;

/// <summary>Asks for bodies to stand somewhere else at once, all of them or none. Without <see cref="Within"/> nothing checks
/// whether there is ground or room.
/// What moves one of them ends, such as a <see cref="Walk"/>, unless it asks for this itself.
/// Somebody away can be put somewhere too, and is there on the return.</summary>
/// <param name="Placements">The bodies, each once.</param>
public readonly record struct PutBodies(IReadOnlyList<BodyPlacement> Placements)
{
    /// <summary>
    /// How far from its place each body may come to stand, in metres, or null for exactly there. With it, each body in turn gets the
    /// nearest place where it can stand, is in nobody's way, and from where its own place is in a straight line along the ground.
    /// If one finds none, all is refused. Those who may be moved are in the way here too. Whoever is dead or
    /// <see cref="BodyBlocking.NotInTheWay"/> only needs the ground. Among many walls and bodies the search can give up before it has
    /// tried every place.
    /// </summary>
    public float? Within { get; init; }
}
