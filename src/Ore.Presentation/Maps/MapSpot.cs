// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;

namespace Ore.Presentation.Maps;

/// <summary>Where a marker is drawn, from <see cref="MapFrame.Place"/>.</summary>
/// <param name="At">The point, in pixels from the middle of the map.</param>
/// <param name="IsOutside">Whether what it stands for is outside the map, so that the point is on the edge.</param>
/// <param name="Direction">Where it lies from the middle, in radians clockwise from up, such as to turn an arrow at the edge.</param>
public readonly record struct MapSpot(Vector2 At, bool IsOutside, float Direction);
