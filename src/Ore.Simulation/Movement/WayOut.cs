// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Navigation;

namespace Ore.Simulation.Movement;

/// <summary>Leads a walker out of those who keep their place, such as after it was put among them.</summary>
internal static class WayOut
{
    // In metres. Less than this is touching, or else those who part in a crowd would never come to rest.
    private const float LeastOverlap = 0.01f;

    private const float Margin = 1e-3f;

    // They stay the same, so that the way gets shorter with each step and ends.
    private static readonly Vector3[] Directions =
    [
        .. Enumerable.Range(0, 32).Select(index => index * MathF.Tau / 32).Select(
            angle => new Vector3(MathF.Sin(angle), 0, MathF.Cos(angle))),
    ];

    public static bool IsNeeded(in AvoidanceAgent walker, ReadOnlySpan<AvoidanceAgent> others) =>
        Overlaps(walker, others, onlyKeepers: true);

    /// <summary>Whether a body is inside another by more than a touch.</summary>
    public static bool Overlaps(in AvoidanceAgent body, ReadOnlySpan<AvoidanceAgent> others, bool onlyKeepers = false)
    {
        foreach (ref readonly AvoidanceAgent other in others)
        {
            float reach = body.Radius + other.Radius - LeastOverlap;
            if ((other.KeepsPlace || !onlyKeepers)
                && Flat(other.Position - body.Position).LengthSquared() < reach * reach)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Whether a step leads into somebody, such as where a wall has turned it aside.</summary>
    public static bool EndsInside(in AvoidanceAgent walker, ReadOnlySpan<AvoidanceAgent> others, Vector3 end)
    {
        foreach (ref readonly AvoidanceAgent other in others)
        {
            float distance = Flat(other.Position - end).Length();
            if (other.KeepsPlace
                && distance < walker.Radius + other.Radius - Margin
                && distance < Flat(other.Position - walker.Position).Length())
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>The shortest straight way along the ground to a place that is free of all, or null.</summary>
    public static Vector3? Find(
        INavigator navigator, int agentType, NavigationPlace place, in AvoidanceAgent walker, ReadOnlySpan<AvoidanceAgent> others)
    {
        Vector3? best = null;
        float least = float.PositiveInfinity;
        foreach (Vector3 direction in Directions)
        {
            float length = GetLength(walker, others, direction, least);
            if (length < least)
            {
                Vector3 way = direction * length;
                NavigationPlace reached = navigator.MoveAlong(agentType, place, place.Position + way);
                if (Flat(place.Position + way - reached.Position).Length() <= Margin)
                {
                    best = way;
                    least = length;
                }
            }
        }
        return best;
    }

    // Stops at a length that is no shorter than the least so far, since it only grows.
    private static float GetLength(in AvoidanceAgent walker, ReadOnlySpan<AvoidanceAgent> others, Vector3 direction, float least)
    {
        float length = 0;
        bool isInside;
        do
        {
            isInside = false;
            foreach (ref readonly AvoidanceAgent other in others)
            {
                if (!other.KeepsPlace)
                {
                    continue;
                }
                Vector3 toOther = Flat(other.Position - walker.Position);
                float along = Vector3.Dot(toOther, direction);
                float reach = walker.Radius + other.Radius;
                float half = (reach * reach) - (toOther.LengthSquared() - (along * along));
                if (half > 0)
                {
                    half = MathF.Sqrt(half);
                    if (length > along - half && length < along + half)
                    {
                        length = along + half + Margin;
                        isInside = true;
                    }
                }
            }
        }
        while (isInside && length < least);
        return length;
    }

    private static Vector3 Flat(Vector3 value) => value with { Y = 0 };
}
