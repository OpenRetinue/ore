// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Runtime.Intrinsics;

namespace Ore.Navigation;

/// <summary>Circles that a straight way may meet, laid out so that many are tested in a row.</summary>
/// <param name="most">How many there is room for.</param>
internal sealed class CirclesInTheWay(int most)
{
    private readonly float[] _x = new float[most + Vector128<float>.Count];
    private readonly float[] _y = new float[most + Vector128<float>.Count];
    private readonly float[] _radius = new float[most + Vector128<float>.Count];

    public int Count { get; private set; }

    public void Clear() => Count = 0;

    public void Add(Vector2 center, float radius)
    {
        (_x[Count], _y[Count], _radius[Count]) = (center.X, center.Y, radius);
        Count++;
    }

    /// <summary>Finds the first circle from an index on that a way goes into.</summary>
    /// <returns>Its index, or -1.</returns>
    public int FindMet(Vector2 from, Vector2 to, int first) =>
        Vector128.IsHardwareAccelerated ? FindMetInVectors(from, to, first) : FindMetOneByOne(from, to, first);

    // Gives what the vectors give, to the last bit.
    internal int FindMetOneByOne(Vector2 from, Vector2 to, int first)
    {
        Vector2 way = to - from;
        float squared = way.LengthSquared();
        ReadOnlySpan<float> xs = _x.AsSpan(0, Count);
        ReadOnlySpan<float> ys = _y.AsSpan(0, xs.Length);
        ReadOnlySpan<float> radii = _radius.AsSpan(0, xs.Length);
        for (int i = first; i < xs.Length; i++)
        {
            Vector2 center = new(xs[i], ys[i]);
            float share = squared == 0 ? 0 : Math.Clamp(Vector2.Dot(center - from, way) / squared, 0, 1);
            if (Vector2.Distance(center, from + (way * share)) < radii[i])
            {
                return i;
            }
        }
        return -1;
    }

    internal int FindMetInVectors(Vector2 from, Vector2 to, int first)
    {
        Vector2 way = to - from;
        float squared = way.LengthSquared();
        Vector128<float> fromX = Vector128.Create(from.X);
        Vector128<float> fromY = Vector128.Create(from.Y);
        Vector128<float> wayX = Vector128.Create(way.X);
        Vector128<float> wayY = Vector128.Create(way.Y);
        for (int i = first; i < Count; i += Vector128<float>.Count)
        {
            Vector128<float> x = Vector128.Create(_x.AsSpan(i));
            Vector128<float> y = Vector128.Create(_y.AsSpan(i));
            Vector128<float> share = squared == 0
                ? Vector128<float>.Zero
                : Vector128.Clamp((((x - fromX) * wayX) + ((y - fromY) * wayY)) / squared, Vector128<float>.Zero, Vector128<float>.One);
            Vector128<float> asideX = x - (fromX + (wayX * share));
            Vector128<float> asideY = y - (fromY + (wayY * share));
            Vector128<float> distance = Vector128.Sqrt((asideX * asideX) + (asideY * asideY));
            uint met = Vector128.LessThan(distance, Vector128.Create(_radius.AsSpan(i))).ExtractMostSignificantBits();
            if (met != 0)
            {
                // What lies behind the last circle is left over from an earlier use.
                int index = i + BitOperations.TrailingZeroCount(met);
                return index < Count ? index : -1;
            }
        }
        return -1;
    }
}
