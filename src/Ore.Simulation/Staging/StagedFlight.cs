// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Navigation;
using Ore.Physics;
using Ore.Simulation.State;

namespace Ore.Simulation.Staging;

/// <summary>How what a scene lets fly gets from one place to another, and goes on from there.</summary>
internal static class StagedFlight
{
    public const float LongestSecondsPast = 2;
    public const float UsualGravity = 9.81f;

    // An arc that leaves and arrives on time, wherever its end has moved.
    public static Vector3 GetPoint(Vector3 from, Vector3 to, float seconds, float gravity, float after) =>
        seconds > 0 && after < seconds ? Vector3.Lerp(from, to, after / seconds) + (Vector3.UnitY * (gravity / 2 * after * (seconds - after))) : to;

    public static Vector3 GetVelocity(Vector3 from, Vector3 to, float seconds, float gravity, float after) =>
        seconds > 0 ? ((to - from) / seconds) + (Vector3.UnitY * (gravity / 2 * (seconds - (2 * after)))) : default;

    /// <summary>How it is turned on its way and afterwards, in the picture as in the simulation, which know different hands.</summary>
    /// <param name="way">Its way.</param>
    /// <param name="pointsAhead">Whether it points the way it flies.</param>
    /// <param name="before">How it was turned as the way began, or null if it was not there.</param>
    /// <param name="held">How whoever has it at the end is turned, or null if nobody has it.</param>
    /// <param name="arrived">What <see cref="GetArrived"/> gave as it arrived, or null to go by the way as it is now.</param>
    /// <param name="after">After how many seconds.</param>
    public static Quaternion GetTurn(in StagedFall way, bool pointsAhead, Quaternion? before, Quaternion? held, Quaternion? arrived, float after)
    {
        const float TurnsAheadIn = 0.1f;
        bool isThere = way.Seconds <= 0 || after >= way.Seconds;
        if (isThere)
        {
            return (arrived ?? GetArrived(way, pointsAhead, held)) is { } turn ? Quaternion.Normalize((held ?? Quaternion.Identity) * turn) : held ?? before ?? Quaternion.Identity;
        }
        if (pointsAhead && TurnAlong(GetVelocity(way.From, way.To, way.Seconds, way.Gravity, after)) is { } ahead)
        {
            return before is { } from && after < TurnsAheadIn ? Quaternion.Slerp(from, ahead, after / TurnsAheadIn) : ahead;
        }
        Quaternion begins = before ?? held ?? Quaternion.Identity;
        return Quaternion.Slerp(begins, held ?? begins, after / way.Seconds);
    }

    /// <summary>How what points ahead is turned at the end of its way, as seen by whoever has it there. It keeps that. Null for all else, which is turned as they are.</summary>
    public static Quaternion? GetArrived(in StagedFall way, bool pointsAhead, Quaternion? held) =>
        pointsAhead && TurnAlong(GetVelocity(way.From, way.To, way.Seconds, way.Gravity, way.Seconds)) is { } ahead ? Quaternion.Conjugate(held ?? Quaternion.Identity) * ahead : null;

    // With +Z ahead. Null if it does not move.
    private static Quaternion? TurnAlong(Vector3 velocity) => velocity.LengthSquared() > 1e-4f
        ? Quaternion.CreateFromYawPitchRoll(MathF.Atan2(velocity.X, velocity.Z), -MathF.Atan2(velocity.Y, (velocity with { Y = 0 }).Length()), 0) : null;

    /// <summary>It loses most of its speed and falls to the ground on which whoever stopped it stands.</summary>
    public static StagedFall BounceBack(WorldView world, EntityId by, Vector3 at, Vector3 velocity)
    {
        const float ShareOfSpeed = 0.15f;
        const float FastestBack = 3;
        const float Upward = 1.5f;
        Vector3 back = -(velocity with { Y = 0 }) * ShareOfSpeed;
        back *= FastestBack / Math.Max(back.Length(), FastestBack);
        return Fall(at, back with { Y = Upward }, world.TryGetPlace(by, out NavigationPlace place) ? Math.Max(0, at.Y - place.Position.Y) : 1);
    }

    /// <summary>It falls to the ground on which its holder stands, or to what is solid below it.</summary>
    public static StagedFall Drop(WorldView world, EntityId holder, Vector3 at, float speed)
    {
        const float Deepest = 100;
        float height = holder != default && world.Exists(holder) && world.TryGetPlace(holder, out NavigationPlace place) ? at.Y - place.Position.Y
            : at.Y - world.FindFirstSolid(at, at - (Vector3.UnitY * Deepest), SolidFor.Shots).Y;
        return Fall(at, new(0, -speed, 0), height is > 0 and < Deepest ? height : 0);
    }

    /// <summary>It goes on until something solid, which is looked for along a few pieces of its arc.</summary>
    /// <returns>Its way, and whether something solid has stopped it.</returns>
    public static (StagedFall Way, bool IsStopped) FlyOn(WorldView world, Vector3 at, Vector3 velocity, float gravity, float longest)
    {
        const int Pieces = 8;
        float seconds = longest / Pieces;
        Vector3 before = at;
        for (int piece = 1; piece <= Pieces; piece++)
        {
            Vector3 after = PointOf(at, velocity, gravity, seconds * piece);
            Vector3 solid = world.FindFirstSolid(before, after, SolidFor.Shots);
            if (solid != after)
            {
                float there = seconds * (piece - 1 + (Vector3.Distance(before, solid) / Vector3.Distance(before, after)));
                return (new(at, PointOf(at, velocity, gravity, there), there, gravity), true);
            }
            before = after;
        }
        return (new(at, before, longest, gravity), false);
    }

    private static StagedFall Fall(Vector3 at, Vector3 velocity, float height)
    {
        const float LongestSeconds = 3;
        float seconds = Math.Min((velocity.Y + MathF.Sqrt((velocity.Y * velocity.Y) + (2 * UsualGravity * height))) / UsualGravity, LongestSeconds);
        return new(at, PointOf(at, velocity, UsualGravity, seconds), seconds, UsualGravity, IsToGround: true);
    }

    private static Vector3 PointOf(Vector3 from, Vector3 velocity, float gravity, float seconds) => from + (velocity * seconds) - (Vector3.UnitY * (gravity / 2 * seconds * seconds));
}

/// <summary>A way that nothing changes any more.</summary>
/// <param name="From">Where it begins.</param>
/// <param name="To">Where it ends.</param>
/// <param name="Seconds">How long it takes.</param>
/// <param name="Gravity">What bends it.</param>
/// <param name="IsToGround">Whether it ends on the ground.</param>
internal readonly record struct StagedFall(Vector3 From, Vector3 To, float Seconds, float Gravity, bool IsToGround = false);
