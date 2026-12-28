// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;

namespace Ore.Presentation.Maps;

/// <summary>The edge of a map, around its middle. For icons that stay whole at the edge, make it smaller by half an icon.</summary>
public readonly record struct MapFrame
{
    private readonly Vector2 _half;
    private readonly bool _isRound;

    private MapFrame(Vector2 half, bool isRound)
    {
        if (!(half.X > 0 && half.Y > 0))
        {
            throw new ArgumentOutOfRangeException(nameof(half), half, "A map has a size above 0.");
        }
        (_half, _isRound) = (half, isRound);
    }

    /// <summary>The edge of a round map.</summary>
    /// <param name="radius">In pixels.</param>
    /// <exception cref="ArgumentOutOfRangeException">It is not above 0.</exception>
    public static MapFrame Round(float radius) => new(new Vector2(radius), isRound: true);

    /// <summary>The edge of a rectangular map.</summary>
    /// <param name="size">The whole width and height, in pixels.</param>
    /// <exception cref="ArgumentOutOfRangeException">One is not above 0.</exception>
    public static MapFrame Rectangle(Vector2 size) => new(size / 2, isRound: false);

    /// <summary>Says where to draw a marker: where it is, or on the edge towards it if it is outside.</summary>
    /// <param name="point">Where it is, from the middle of the map, as of <see cref="MapProjection.ToMap"/>.</param>
    public MapSpot Place(Vector2 point)
    {
        Vector2 parts = Vector2.Abs(point) / _half;
        float beyond = _isRound ? parts.Length() : MathF.Max(parts.X, parts.Y);
        bool isOutside = beyond > 1;
        return new MapSpot(isOutside ? point / beyond : point, isOutside, MathF.Atan2(point.X, -point.Y));
    }
}
