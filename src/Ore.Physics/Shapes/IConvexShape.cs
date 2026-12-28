// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;

namespace Ore.Physics.Shapes;

/// <summary>A solid shape around the origin. It is convex: a straight line enters and leaves it at most once.</summary>
public interface IConvexShape
{
    /// <summary>The bounds of the shape when its centre is at a position.</summary>
    BoundingBox GetBounds(Vector3 position);

    /// <summary>
    /// The point of the shape that is nearest to another, which is the other one itself when that is inside the shape.
    /// </summary>
    Vector3 GetClosestPoint(Vector3 point);
}
