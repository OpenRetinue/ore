// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Navigation;
using Ore.Physics;
using Ore.Physics.Shapes;
using Ore.Simulation.State;

namespace Ore.Simulation.Abilities;

/// <summary>How far somebody is from what they aim at.</summary>
internal static class AbilityReach
{
    // On stairs a fighter still reaches the next one. Whoever reaches farther also reaches higher.
    private const float LeastHeight = 2;

    /// <summary>How high or low a target may be for a distance.</summary>
    public static float HeightFor(float meters) => Math.Max(LeastHeight, meters);

    public static NavigationPlace? PlaceOf(WorldView world, AbilityTarget target) =>
        target.Point ?? (world.Exists(target.Who) && world.TryGetPlace(target.Who, out NavigationPlace place) ? place
            : ShapeOf(world, target) is { } shape ? new NavigationPlace(shape.Bottom) : null);

    /// <summary>The radii of both bodies together.</summary>
    public static float WidthOf(WorldView world, EntityId user, AbilityTarget target) =>
        RadiusOf(world, user) + (target.Point is null ? RadiusOf(world, target.Who) : 0);

    /// <summary>The distance along the ground from one body to the other, or null if one of them is nowhere.</summary>
    public static float? Between(WorldView world, EntityId user, AbilityTarget target) =>
        world.TryGetPlace(user, out NavigationPlace own) && ShapeOf(world, target) is { } there ? there.GetDistanceAlongGround(own.Position, RadiusOf(world, user)) : null;

    public static bool IsWithin(WorldView world, EntityId user, AbilityTarget target, float meters) => IsWithin(world, user, target, meters, HeightFor(meters));

    public static bool IsWithin(WorldView world, EntityId user, AbilityTarget target, float meters, float height) =>
        Between(world, user, target) is { } distance && distance <= meters
            && Math.Abs(ShapeOf(world, target)!.Value.Bottom.Y - world.GetPlace(user).Position.Y) <= height;

    public static bool IsSeen(WorldView world, EntityId user, AbilityTarget target, bool seesHitbox) =>
        target.Point is { } point ? world.IsClearTo(user, point.Position)
            : seesHitbox ? world.IsClear(user, target.Who)
            : world.IsBodyClearFrom(user, world.GetPlace(user).Position, target.Who, SolidFor.Everything);

    /// <summary>Whether a shot of somebody has a clear line from a point, which for a target on the ground goes to the middle of a body like theirs that stands there.</summary>
    public static bool IsSeenFrom(WorldView world, EntityId user, Vector3 from, AbilityTarget target) =>
        target.Point is not { } point ? world.IsClear(from, target.Who)
            : world.IsClear(from, point.Position + new Vector3(0, world.TryGetBody(user, out CylinderShape body) ? body.Height / 2 : 0, 0));

    private static TargetShape? ShapeOf(WorldView world, AbilityTarget target) =>
        target.Point is { } point ? new TargetShape(default(CylinderShape), point.Position)
            : world.Exists(target.Who) && world.TryGetTarget(target.Who, out TargetShape shape) ? shape : null;

    /// <summary>The way along the ground from somebody to a point, of length 1, or where they face if they stand on it.</summary>
    public static Vector3 WayTo(WorldView world, EntityId user, Vector3 point)
    {
        Vector3 way = (point - world.GetPlace(user).Position) with { Y = 0 };
        return way.LengthSquared() > 1e-6f ? Vector3.Normalize(way) : PlannedEffect.Forward(world, user);
    }

    public static float RadiusOf(WorldView world, EntityId who) => world.TryGetBody(who, out CylinderShape body) ? body.Radius : 0;
}
