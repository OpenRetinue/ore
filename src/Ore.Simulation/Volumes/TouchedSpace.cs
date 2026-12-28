// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Physics;
using Ore.Physics.Shapes;

namespace Ore.Simulation.Volumes;

/// <summary>Where the middle of an upright body can be while it touches a volume: the shape of the volume, wider by the body on all sides.</summary>
/// <param name="shape">The shape of the volume.</param>
/// <param name="body">The body.</param>
internal readonly struct TouchedSpace(VolumeShape shape, CylinderShape body) : IConvexShape
{
    private readonly VolumeShape _shape = shape;
    private readonly CylinderShape _body = body;

    public bool Contains(Vector3 position, Vector3 middle) => Vector3.Distance(middle - position, GetClosestPoint(middle - position)) <= ShapeSweep.Tolerance;

    public BoundingBox GetBounds(Vector3 position)
    {
        BoundingBox bounds = _shape.GetBounds(position);
        Vector3 beyond = new(_body.Radius, _body.Height / 2, _body.Radius);
        return new(bounds.Min - beyond, bounds.Max + beyond);
    }

    public Vector3 GetClosestPoint(Vector3 point)
    {
        if (_shape.Kind == VolumeShapeKind.Sphere)
        {
            return StepBack(_body.GetClosestPoint(point), point, _shape.Size.X / 2);
        }
        // Both are upright, so the height is apart from the rest.
        Vector3 level = point with { Y = 0 };
        Vector3 closest = StepBack(_shape.GetClosestPoint(level), level, _body.Radius);
        float half = (_shape.Size.Y + _body.Height) / 2;
        return closest with { Y = Math.Clamp(point.Y, -half, half) };
    }

    private static Vector3 StepBack(Vector3 from, Vector3 to, float most)
    {
        Vector3 way = to - from;
        float length = way.Length();
        return length <= most ? to : from + (way * (most / length));
    }
}
