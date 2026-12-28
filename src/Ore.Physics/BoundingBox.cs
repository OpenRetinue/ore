// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;

namespace Ore.Physics;

/// <summary>A box along the axes, from its lowest to its highest corner.</summary>
public readonly record struct BoundingBox(Vector3 Min, Vector3 Max)
{
    internal bool IsValid =>
        Vector3.LessThanOrEqualAll(Min, Max)
        && Vector3.GreaterThanAll(Min, new Vector3(float.NegativeInfinity))
        && Vector3.LessThanAll(Max, new Vector3(float.PositiveInfinity));
}
