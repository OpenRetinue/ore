// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;

namespace Ore.Navigation;

/// <summary>
/// Proposes how a walker passes others. It remembers nothing, so all walkers of a step can be asked in any order, each
/// with the positions and velocities of the step before.
/// </summary>
public interface IAvoidance
{
    /// <summary>How many of the nearest it weighs, such as in a crowd. Of those who are farther, it may be given only the ones who do not walk and the ones who overlap the
    /// walker.</summary>
    int MostNeighbors => int.MaxValue;

    /// <summary>The velocity that comes closest to the wanted one without running into anybody.</summary>
    /// <remarks>
    /// A walker that then goes somewhere else, as at a wall, can still walk into somebody who keeps its place. Pass
    /// that velocity through <see cref="Avoidance.KeepOut"/> first.
    /// </remarks>
    /// <param name="walker">Who moves.</param>
    /// <param name="neighbors">
    /// Whom it avoids, the nearest first and without itself. Leave out those that it has precedence over, and those on
    /// another floor, since heights do not count. One whose body it overlaps pushes it away, but two at exactly the same
    /// point stay together, so put walkers down beside each other.
    /// </param>
    /// <param name="edges">The borders of the ground nearby, the nearest first.</param>
    /// <param name="maxSpeed">
    /// How fast it walks at most, in metres per second. A push can be faster, up to <see cref="Avoidance.GetMostPushSpeed"/>.
    /// </param>
    /// <param name="forcesItsWay">
    /// Whether the walker only lets itself be pushed and goes where it wants otherwise. Two groups that meet in a
    /// narrow door can wait for each other without end, unless those that have not come forward for a while do this.
    /// </param>
    /// <returns>A horizontal velocity. The caller still keeps the walker on the ground.</returns>
    Vector3 ProposeVelocity(
        in AvoidanceAgent walker,
        ReadOnlySpan<AvoidanceAgent> neighbors,
        ReadOnlySpan<GroundEdge> edges,
        float maxSpeed,
        bool forcesItsWay);
}
