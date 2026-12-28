// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;

namespace Ore.Presentation.Maps;

/// <summary>Turns points of the world into points of a map and back. On the map X goes right and Y down, in pixels from its middle. Heights do not count.</summary>
/// <param name="Middle">The place in the middle of the map, such as of whoever is led.</param>
/// <param name="Facing">The direction that is up on the map, as in <see cref="Simulation.Movement.Turning"/>. Half a turn has -Z up, and the facing of the camera turns the map with it.</param>
/// <param name="PixelsPerMeter">The zoom, above 0.</param>
public readonly record struct MapProjection(Vector3 Middle, float Facing, float PixelsPerMeter)
{
    /// <summary>Where a place is on the map, also outside its edge.</summary>
    public Vector2 ToMap(Vector3 place)
    {
        (float sin, float cos) = MathF.SinCos(Facing);
        (float x, float z) = (place.X - Middle.X, place.Z - Middle.Z);
        return PixelsPerMeter * new Vector2((z * sin) - (x * cos), -((x * sin) + (z * cos)));
    }

    /// <summary>Which place a point of the map shows, such as one that was clicked.</summary>
    /// <param name="point">The point, from the middle of the map.</param>
    /// <param name="height">The height that the place gets, such as that of whoever is to walk there.</param>
    public Vector3 ToWorld(Vector2 point, float height)
    {
        (float sin, float cos) = MathF.SinCos(Facing);
        (float right, float up) = (point.X / PixelsPerMeter, -point.Y / PixelsPerMeter);
        return new(Middle.X + (up * sin) - (right * cos), height, Middle.Z + (up * cos) + (right * sin));
    }

    /// <summary>How far to turn an icon that points up, in radians clockwise from -π to π, for somebody who faces a direction of the world.</summary>
    public float TurnOf(float facing) => MathF.IEEERemainder(Facing - facing, MathF.Tau);
}
