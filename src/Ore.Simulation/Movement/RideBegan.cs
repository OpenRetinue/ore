// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Navigation;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Movement;

/// <summary>A body rides on a platform from now on, since that leaves with them or they came aboard on the way (<see cref="MovePlatform"/>). By the time that it is told the platform has moved
/// on.</summary>
/// <param name="Body">Who rides, also somebody who is dead or sleeps.</param>
/// <param name="Platform">The platform.</param>
/// <param name="Frame">Where the platform was as they came aboard.</param>
public readonly record struct RideBegan(EntityId Body, EntityId Platform, PlatformFrame Frame)
{
    /// <summary>Lets a place in the world go along if it was on the deck as the ride began, such as one that a rule remembers.</summary>
    /// <param name="world">Reads the state of the world.</param>
    /// <param name="place">The place, from before the ride.</param>
    /// <param name="kept">The place on the deck.</param>
    /// <returns>Whether it was on the deck, and the platform is still there.</returns>
    public bool TryKeep(WorldView world, in NavigationPlace place, out KeptPlace kept)
    {
        ArgumentNullException.ThrowIfNull(world);
        kept = default;
        if (!world.IsVolume(Platform))
        {
            return false;
        }
        Vector3 offset = Frame.ToDeck(place.Position);
        if (!PlatformRunner.Turned(world.GetVolume(Platform).Shape, 0).Contains(Vector3.Zero, offset))
        {
            return false;
        }
        kept = new(Platform, offset);
        return true;
    }
}
