// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Navigation;

namespace Ore.Simulation.Projectiles;

/// <summary>Finds the velocity with which something has to leave to hit a point. Gravity pulls it down and nothing slows it.</summary>
public static class ProjectileAim
{
    // In seconds. Whoever walks moves by less than a centimetre in that time.
    private const float Precision = 1e-3f;

    private const int MaxSteps = 32;

    /// <summary>Finds the flatter of the two arcs to a point, which is also the faster one.</summary>
    /// <param name="from">Where it leaves.</param>
    /// <param name="to">The point to hit.</param>
    /// <param name="speed">In metres per second, above 0.</param>
    /// <param name="gravity">In metres per second squared, or 0 for a straight line.</param>
    /// <param name="velocity">With which it leaves.</param>
    /// <param name="seconds">How long it flies.</param>
    /// <returns>False if the point is out of reach, or is where it leaves.</returns>
    public static bool TryFind(Vector3 from, Vector3 to, float speed, float gravity, out Vector3 velocity, out float seconds)
    {
        Check(speed, gravity);
        Vector3 way = to - from;
        double distanceSquared = way.LengthSquared();

        // It is at the point when |way + gravity * t^2 / 2| = speed * t, which is a quadratic equation in t^2. The smaller
        // solution is written so that it also holds without gravity.
        double half = ((double)speed * speed) - ((double)gravity * way.Y);
        double root = (half * half) - ((double)gravity * gravity * distanceSquared);
        velocity = default;
        seconds = 0;
        if (!(distanceSquared > 0) || half <= 0 || root < 0)
        {
            return false;
        }
        double time = Math.Sqrt(2 * distanceSquared / (half + Math.Sqrt(root)));
        seconds = (float)time;
        velocity = (way / seconds) + new Vector3(0, (float)(gravity * time / 2), 0);
        return float.IsFinite(velocity.LengthSquared());
    }

    /// <summary>
    /// Finds the arc that meets somebody who walks on at the same speed. They stop at the end of their way, and a platform on which they ride carries them on.
    /// </summary>
    /// <param name="from">Where it leaves.</param>
    /// <param name="way">The corners of their way from where they are now, as <see cref="WorldView.GetCourse"/> tells them.</param>
    /// <param name="walkingSpeed">Theirs, in metres per second.</param>
    /// <param name="platformVelocity">How fast a platform carries them, as <see cref="WorldView.GetPlatformVelocity"/>, or zero.</param>
    /// <param name="aim">From their place to the point to hit, such as the middle of the body.</param>
    /// <param name="speed">In metres per second, above 0.</param>
    /// <param name="gravity">In metres per second squared, or 0 for a straight line.</param>
    /// <param name="velocity">With which it leaves.</param>
    /// <param name="seconds">How long it flies.</param>
    /// <returns>False if they are out of reach by then, or it is too slow to catch them.</returns>
    public static bool TryFindAhead(
        Vector3 from,
        ReadOnlySpan<NavigationPlace> way,
        float walkingSpeed,
        Vector3 platformVelocity,
        Vector3 aim,
        float speed,
        float gravity,
        out Vector3 velocity,
        out float seconds)
    {
        ArgumentOutOfRangeException.ThrowIfZero(way.Length, nameof(way));
        if (!(float.IsFinite(walkingSpeed) && walkingSpeed >= 0))
        {
            throw new ArgumentOutOfRangeException(nameof(walkingSpeed), walkingSpeed, "It is finite and not negative.");
        }
        float guess = 0;
        for (int step = 0; step < MaxSteps; step++)
        {
            if (!TryFind(from, GetPointAhead(way, walkingSpeed * guess) + (platformVelocity * guess) + aim, speed, gravity, out velocity, out seconds))
            {
                return false;
            }
            if (Math.Abs(seconds - guess) <= Precision)
            {
                return true;
            }
            guess = seconds;
        }
        velocity = default;
        seconds = 0;
        return false;
    }

    /// <summary>
    /// The velocity that comes farthest in the direction of a point that is out of reach, for whoever shoots all the same.
    /// </summary>
    /// <param name="from">Where it leaves.</param>
    /// <param name="to">The point.</param>
    /// <param name="speed">In metres per second, above 0.</param>
    public static Vector3 FindFarthest(Vector3 from, Vector3 to, float speed)
    {
        Check(speed, 0);
        Vector3 way = to - from;
        float distance = way.Length();

        // On level ground and on every slope, the best angle is half way between the slope and straight up.
        Vector3 between = distance > 0 ? (way / distance) + Vector3.UnitY : Vector3.UnitY;
        float length = between.Length();
        return length > 1e-4f ? between * (speed / length) : -Vector3.UnitY * speed;
    }

    /// <summary>Where somebody is who has gone so far on their way. They stop at its end.</summary>
    /// <param name="way">Its corners, at least one, as <see cref="WorldView.GetCourse"/> tells them.</param>
    /// <param name="distance">In metres.</param>
    public static Vector3 GetPointAhead(ReadOnlySpan<NavigationPlace> way, float distance)
    {
        for (int i = 1; i < way.Length; i++)
        {
            float length = Vector3.Distance(way[i - 1].Position, way[i].Position);
            if (distance < length)
            {
                return Vector3.Lerp(way[i - 1].Position, way[i].Position, distance / length);
            }
            distance -= length;
        }
        return way[^1].Position;
    }

    private static void Check(float speed, float gravity)
    {
        if (!(float.IsFinite(speed) && speed > 0))
        {
            throw new ArgumentOutOfRangeException(nameof(speed), speed, "It is finite and above 0.");
        }
        if (!(float.IsFinite(gravity) && gravity >= 0))
        {
            throw new ArgumentOutOfRangeException(nameof(gravity), gravity, "It is finite and not negative.");
        }
    }
}
