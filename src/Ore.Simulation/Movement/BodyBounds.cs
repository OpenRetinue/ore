// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Navigation;
using Ore.Physics;
using Ore.Physics.Shapes;

namespace Ore.Simulation.Movement;

/// <summary>The space that a body takes up at its place, which is under its feet.</summary>
internal static class BodyBounds
{
    /// <summary>Returns false if the bounds are not finite.</summary>
    public static bool TryGet(CylinderShape body, in NavigationPlace place, out BoundingBox bounds)
    {
        bounds = body.GetBounds(place.Position + new Vector3(0, body.Height / 2, 0));
        return IsFinite(bounds.Min) && IsFinite(bounds.Max);
    }

    /// <summary>How far a point is from the surface of a body, or 0 inside it.</summary>
    public static float GetDistance(CylinderShape body, in NavigationPlace place, Vector3 point)
    {
        Vector3 fromCenter = point - place.Position - new Vector3(0, body.Height / 2, 0);
        return Vector3.Distance(fromCenter, body.GetClosestPoint(fromCenter));
    }

    public static bool IsFinite(Vector3 vector) =>
        float.IsFinite(vector.X) && float.IsFinite(vector.Y) && float.IsFinite(vector.Z);
}
