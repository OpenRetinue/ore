// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;

namespace Ore.Simulation.Regions;

/// <summary>
/// How far a source reaches: a radius across, and limits above and below it. Separate limits keep a floor above or a cellar
/// below asleep while the ground beside the source is awake.
/// </summary>
/// <param name="Radius">How far across, in metres.</param>
/// <param name="Above">How far up.</param>
/// <param name="Below">How far down.</param>
public readonly record struct ReachShape(float Radius, float Above, float Below)
{
    /// <summary>The same distance in every direction.</summary>
    public static ReachShape Round(float radius) => new(radius, radius, radius);

    /// <summary>This shape, grown by <paramref name="margin"/> on every side.</summary>
    public ReachShape Grow(float margin) => new(Radius + margin, Above + margin, Below + margin);

    /// <summary>Whether <paramref name="point"/> is within reach of <paramref name="source"/>.</summary>
    public bool Holds(Vector3 source, Vector3 point)
    {
        float rise = point.Y - source.Y;
        if (rise > Above || -rise > Below)
        {
            return false;
        }
        float x = point.X - source.X;
        float z = point.Z - source.Z;
        return (x * x) + (z * z) <= Radius * Radius;
    }

    internal bool HoldsFromAny(List<Vector3> sources, Vector3 point)
    {
        foreach (Vector3 source in sources)
        {
            if (Holds(source, point))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Whether this shape lies within <paramref name="other"/>.</summary>
    public bool IsWithin(ReachShape other) => Radius <= other.Radius && Above <= other.Above && Below <= other.Below;

    internal bool IsValid => Radius >= 0 && Above >= 0 && Below >= 0 && float.IsFinite(Radius + Above + Below);
}
