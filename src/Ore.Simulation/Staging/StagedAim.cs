// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Simulation.Abilities;
using Ore.Simulation.Definitions;
using Ore.Simulation.State;

namespace Ore.Simulation.Staging;

/// <summary>Where a staged blow is aimed.</summary>
internal static class StagedAim
{
    /// <summary>Where a blow ends on the body of its target, or beside it if it misses.</summary>
    /// <param name="world">The world.</param>
    /// <param name="blow">The blow.</param>
    /// <param name="from">Where it comes from.</param>
    /// <param name="radius">Half of the width of what comes.</param>
    /// <param name="point">Where it ends.</param>
    /// <returns>False if the target is nowhere.</returns>
    public static bool TryFind(WorldView world, StagedBlow blow, Vector3 from, float radius, out Vector3 point)
    {
        if (!TryFindMiddle(world, blow.Target, from, out point))
        {
            return false;
        }
        Vector3 way = (point - from) with { Y = 0 };
        float meters = way.Length();
        if (meters >= 1e-3f)
        {
            way /= meters;
            float touches = AbilityReach.RadiusOf(world, blow.Target) + radius;
            point += blow.PassesBy is { } by ? Vector3.Cross(way, Vector3.UnitY) * (touches + by) : -way * Math.Min(touches + blow.StopsBefore, meters);
        }
        return true;
    }

    public static Vector3 FindMiddleOfUser(WorldView world, EntityId user) => world.TryGetPlace(user, out _) ? PlannedEffect.MiddleOf(world, user) : default;

    private static bool TryFindMiddle(WorldView world, EntityId target, Vector3 from, out Vector3 middle)
    {
        middle = default;
        if (!world.Exists(target))
        {
            return false;
        }
        if (world.TryGetAim(target, out TargetShape shape))
        {
            middle = shape.GetStruckPoint(from);
            return true;
        }
        if (world.TryGetPlaceOnGround(target, out _) || world.IsVolume(target))
        {
            middle = EntityMaker.PlaceAt(world, target).Place.Position;
            return true;
        }
        return false;
    }
}
