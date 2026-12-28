// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;

namespace Ore.Navigation;

/// <summary>What every way of avoiding others has in common.</summary>
public static class Avoidance
{
    // Between two who stand close, taking away one part can bring back another, so it is done more than once.
    private const int Passes = 4;

    // In metres per second. Those who were put into each other part in a way that can be drawn.
    private const float MostPushSpeed = 4;

    // In metres. Nearer than this to the middle of a way is on it.
    private const float OnTheWay = 1e-3f;

    /// <summary>
    /// Takes away the part of a velocity that leads into those who keep their place. In one step the walker comes as
    /// near as touching them, at any length of the step, and it can still slide past. One that is inside is led out.
    /// </summary>
    /// <param name="walker">Who moves.</param>
    /// <param name="neighbors">
    /// Those around it, without those on another floor, since heights do not count. The ones without
    /// <see cref="AvoidanceAgent.KeepsPlace"/> do not count either.
    /// </param>
    /// <param name="velocity">Where it would go, in metres per second.</param>
    /// <param name="maxSpeed">In metres per second.</param>
    /// <param name="stepSeconds">How long the velocity is kept.</param>
    public static Vector3 KeepOut(
        in AvoidanceAgent walker,
        ReadOnlySpan<AvoidanceAgent> neighbors,
        Vector3 velocity,
        float maxSpeed,
        float stepSeconds)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maxSpeed);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(stepSeconds);
        velocity.Y = 0;
        for (int pass = 0; pass < Passes; pass++)
        {
            foreach (ref readonly AvoidanceAgent other in neighbors)
            {
                if (TryGetGap(walker, other, out Vector3 away, out float gap))
                {
                    float least = Math.Min(-gap / stepSeconds, maxSpeed);
                    velocity += away * Math.Max(0, least - Vector3.Dot(velocity, away));
                }
            }
        }
        float speed = velocity.Length();
        if (speed > maxSpeed)
        {
            velocity *= maxSpeed / speed;
        }

        // Where the passes found no way past all of them, a shorter step is left, or none.
        float share = 1;
        foreach (ref readonly AvoidanceAgent other in neighbors)
        {
            if (TryGetGap(walker, other, out Vector3 away, out float gap))
            {
                float nearer = -Vector3.Dot(velocity, away) * stepSeconds;
                gap = Math.Max(0, gap);
                if (nearer > gap)
                {
                    share = Math.Min(share, gap / nearer);
                }
            }
        }
        return velocity * share;
    }

    /// <summary>
    /// How those who overlap a walker push it away, and nothing if nobody does. Sampling velocities keeps walkers from
    /// meeting but does not part them. Those who keep their place do not push, since <see cref="KeepOut"/> leads out of
    /// them, and two at exactly the same point stay together.
    /// </summary>
    /// <param name="walker">Who is pushed.</param>
    /// <param name="neighbors">Those around it, without those on another floor, since heights do not count.</param>
    /// <param name="stepSeconds">How long the velocity is kept.</param>
    public static Vector3 Push(in AvoidanceAgent walker, ReadOnlySpan<AvoidanceAgent> neighbors, float stepSeconds)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(stepSeconds);
        Vector3 push = Vector3.Zero;
        foreach (ref readonly AvoidanceAgent other in neighbors)
        {
            Vector3 away = walker.Position - other.Position;
            away.Y = 0;
            float distance = away.Length();
            float overlap = walker.Radius + other.Radius - distance;
            if (!other.KeepsPlace && overlap > 0 && distance > 0)
            {
                float share = other.HasPrecedence ? 1 : WeightOf(other) / (WeightOf(walker) + WeightOf(other));
                push += away * (overlap * share / (distance * stepSeconds));
            }
        }
        return push;
    }

    /// <summary>
    /// Finds the two ways on which somebody who stands lets somebody with precedence past: across the way of that one, until both can pass. Pushed along the line between the
    /// two, whoever is met head-on would be shoved ahead without end.
    /// </summary>
    /// <param name="walker">Who makes way.</param>
    /// <param name="other">Who comes.</param>
    /// <param name="aside">To the side on which the walker is already, or to the right of the way of the other if it is on it.</param>
    /// <param name="acrossTheWay">To the other side.</param>
    /// <returns>False if the other has no precedence, goes nowhere, or has the walker beside or behind it.</returns>
    public static bool TryFindWaysAside(in AvoidanceAgent walker, in AvoidanceAgent other, out Vector3 aside, out Vector3 acrossTheWay)
    {
        aside = acrossTheWay = default;
        Vector3 forward = other.WantedVelocity with { Y = 0 };
        Vector3 away = (walker.Position - other.Position) with { Y = 0 };
        if (!other.HasPrecedence || forward == Vector3.Zero || Vector3.Dot(away, forward) <= 0)
        {
            return false;
        }
        Vector3 right = Vector3.Normalize(Vector3.Cross(forward, Vector3.UnitY));
        float toRight = Vector3.Dot(away, right);
        float reach = walker.Radius + other.Radius;
        Vector3 side = toRight > -OnTheWay ? right : -right;
        aside = side * Math.Max(0, reach - Math.Abs(toRight));
        acrossTheWay = -side * (reach + Math.Abs(toRight));
        return true;
    }

    /// <summary>How somebody who overlaps a walker pushes it on one of its <see cref="TryFindWaysAside">ways aside</see>, as fast as they come. What is left of the overlap
    /// after that is taken off as by <see cref="Push"/>.</summary>
    /// <param name="walker">Who is pushed.</param>
    /// <param name="other">Who comes.</param>
    /// <param name="aside">The way aside.</param>
    /// <param name="stepSeconds">How long the velocity is kept.</param>
    public static Vector3 PushAside(in AvoidanceAgent walker, in AvoidanceAgent other, Vector3 aside, float stepSeconds)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(stepSeconds);
        Vector3 away = (walker.Position - other.Position) with { Y = 0 };
        float reach = walker.Radius + other.Radius;
        float length = aside.Length();
        if (away.Length() >= reach || length == 0)
        {
            return Push(walker, [other], stepSeconds);
        }
        Vector3 side = aside / length;
        // No farther than until they touch.
        float beside = Vector3.Dot(away, side);
        float ahead = (away - (side * beside)).Length();
        float needed = MathF.Sqrt(Math.Max(0, (reach * reach) - (ahead * ahead))) - beside;
        float speed = (other.WantedVelocity with { Y = 0 }).Length();
        Vector3 step = side * Math.Min(needed, speed * stepSeconds);
        return (step / stepSeconds) + Push(walker with { Position = walker.Position + step }, [other], stepSeconds);
    }

    /// <summary>
    /// How fast a push moves a walker at most, in metres per second, however slowly it walks. Whoever it makes way for does
    /// not outrun that.
    /// </summary>
    /// <param name="walker">Who is pushed.</param>
    /// <param name="neighbors">As for <see cref="Push"/>.</param>
    public static float GetMostPushSpeed(in AvoidanceAgent walker, ReadOnlySpan<AvoidanceAgent> neighbors)
    {
        float most = MostPushSpeed;
        foreach (ref readonly AvoidanceAgent other in neighbors)
        {
            Vector3 away = walker.Position - other.Position;
            away.Y = 0;
            if (other.HasPrecedence && away.Length() < walker.Radius + other.Radius)
            {
                most = Math.Max(most, new Vector2(other.WantedVelocity.X, other.WantedVelocity.Z).Length());
            }
        }
        return most;
    }

    private static float WeightOf(in AvoidanceAgent agent) => agent.Weight ?? (agent.Radius * agent.Radius);

    private static bool TryGetGap(
        in AvoidanceAgent walker, in AvoidanceAgent other, out Vector3 away, out float gap)
    {
        away = walker.Position - other.Position;
        away.Y = 0;
        float distance = away.Length();
        gap = distance - walker.Radius - other.Radius;
        if (!other.KeepsPlace || distance == 0)
        {
            return false;
        }
        away /= distance;
        return true;
    }
}
