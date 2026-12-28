// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Movement;

/// <summary>How a body that does not walk is in the way of walkers. Of several claims the last one here counts.</summary>
public enum BodyBlocking
{
    /// <summary>
    /// Walkers avoid it, and push it aside where there is no other way. They also push it while it is held, such as by a stun.
    /// It keeps its rules, such as the walk that it goes on with later, and is not turned. Those who may be moved part too where
    /// they were put into each other.
    /// </summary>
    /// <remarks>
    /// Whoever walks is pushed by other walkers whatever its own value is, unless its walk ignores others. The dead and those who
    /// are down are never pushed. Bodies that still overlap 10 seconds after the last put or walker, as where there is no room for all,
    /// stay so. A body that others overlap is not pushed as soon as it gets this value, but when somebody next comes to it.
    /// </remarks>
    MayBeMoved,

    /// <summary>
    /// Walkers go around it, and nobody gets through, such as through somebody who fights, sells or guards a door.
    /// </summary>
    KeepsPlace,

    /// <summary>Walkers do not notice it. This also counts for a body that walks. Whoever is dead, down,
    /// thrown or on a jump is never in the way.</summary>
    NotInTheWay,
}
