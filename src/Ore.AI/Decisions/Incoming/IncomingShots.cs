// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Physics.Shapes;
using Ore.Simulation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Projectiles;
using Ore.Simulation.State;

namespace Ore.AI.Decisions.Incoming;

/// <summary>The shots of enemies that come towards somebody.</summary>
internal static class IncomingShots
{
    /// <summary>What formulas call <see cref="GetSecondsToNext"/>.</summary>
    internal const string Name = "seconds_to_shot";

    /// <summary>What an ability calls it for its target.</summary>
    internal const string NameOfTarget = "target." + Name;

    // How far a straight piece may be from the arc, in metres.
    private const float MaxSag = 0.05f;

    private const int MaxPieces = 64;

    /// <summary>How soon the next one reaches somebody, or infinity if none comes. Walls do not count, and neither does that they walk
    /// on.</summary>
    [NoAllocation]
    public static float GetSecondsToNext(BrainOptions options, WorldView world, EntityId who)
    {
        float next = float.PositiveInfinity;
        if (world.IsAway(who) || !(world.TryGetHitbox(who, out TargetShape body) || world.TryGetTarget(who, out body)))
        {
            return next;
        }
        ReachingShots shots = ReachingShots.Of(world);
        (int first, int count) = shots.Find(world, who, body);
        for (int index = first; index < first + count; index++)
        {
            (EntityId one, float seconds) = shots[index];
            if (seconds < next && world.Exists(one) && !world.IsAway(one) && Abilities.GetSourceOfShot(world, one) is var source && world.Exists(source) && world.CanTarget(source, who) && options.IsHostile(world, source, who))
            {
                next = seconds;
            }
        }
        return next;
    }

    /// <summary>How soon a shot reaches a space, or infinity if it does not.</summary>
    [NoAllocation]
    internal static float GetSeconds(in Projectile shot, in TargetShape body, bool isTarget)
    {
        if (shot.Acceleration is not { } acceleration)
        {
            return GetSeconds(shot, body, isTarget, shot.Seconds, shot.TurnRate is null ? shot.Gravity : 0);
        }
        float speed = shot.Velocity.Length();
        if (speed == 0)
        {
            return float.PositiveInfinity;
        }
        // It flies straight, so it is looked for with the speed that it has now, over as long a way.
        float atThisSpeed = GetSeconds(shot, body, isTarget, acceleration.GetMeters(speed, shot.Seconds) / speed, gravity: 0);
        return acceleration.GetSeconds(speed, atThisSpeed * speed);
    }

    [NoAllocation]
    private static float GetSeconds(in Projectile shot, in TargetShape body, bool isTarget, float most, float gravity)
    {
        float seconds = GetSecondsOnItsWay(shot, body, most, gravity);
        if (isTarget && float.IsPositiveInfinity(seconds))
        {
            seconds = GetSecondsToward(shot, body, falls: gravity > 0);
        }
        return seconds <= most ? seconds : float.PositiveInfinity;
    }

    // Whom it touches already is struck, or was and is passed.
    [NoAllocation]
    private static float GetSecondsOnItsWay(in Projectile shot, in TargetShape body, float most, float gravity)
    {
        int count = (int)Math.Clamp(Math.Ceiling(most * Math.Sqrt(gravity / (8 * MaxSag))), 1, MaxPieces);
        Vector3 from = shot.Position;
        for (int piece = 1; piece <= count; piece++)
        {
            float seconds = most * piece / count;
            Vector3 to = shot.Position + (shot.Velocity * seconds) - new Vector3(0, gravity * seconds * seconds / 2, 0);
            if (body.Sweep(from, to - from, shot.Radius, out SweepHit hit))
            {
                float reached = most * (piece - 1 + hit.EnterFraction) / count;
                return reached > 0 ? reached : float.PositiveInfinity;
            }
            from = to;
        }
        return float.PositiveInfinity;
    }

    // For one that is aimed at them and would pass them as it flies now, since they walk or it follows them.
    [NoAllocation]
    private static float GetSecondsToward(in Projectile shot, in TargetShape body, bool falls)
    {
        Vector3 from = falls ? shot.Position with { Y = body.Middle.Y } : shot.Position;
        Vector3 velocity = falls ? shot.Velocity with { Y = 0 } : shot.Velocity;
        Vector3 way = body.GetClosestPoint(from) - from;
        float distance = way.Length() - shot.Radius;
        return distance > 0 && Vector3.Dot(way, velocity) > 0 ? distance / velocity.Length() : float.PositiveInfinity;
    }
}
