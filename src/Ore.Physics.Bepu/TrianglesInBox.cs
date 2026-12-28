// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using BepuPhysics;
using BepuPhysics.Collidables;
using BepuUtilities;
using Ore.Physics.Shapes;

namespace Ore.Physics.Bepu;

/// <summary>Lists the triangles that touch a box. The trees of Bepu find those whose bounds do.</summary>
internal struct TrianglesInBox(
    BepuPhysics.Simulation world, Dictionary<StaticHandle, ulong> keys, BoundingBox box, List<GroundTriangle> found)
    : IBreakableForEach<CollidableReference>, IBreakableForEach<int>
{
    private static readonly Vector3 Margin = new(ShapeSweep.Tolerance);

    private Mesh _mesh;
    private RigidPose _pose;
    private ulong _key;

    public void Run() => world.BroadPhase.GetOverlaps(box.Min - Margin, box.Max + Margin, world.BufferPool, ref this);

    public bool LoopBody(CollidableReference collidable)
    {
        StaticReference piece = world.Statics[collidable.StaticHandle];
        _pose = piece.Pose;
        _key = keys[piece.Handle];
        _mesh = world.Shapes.GetShape<Mesh>(piece.Shape.Index);
        var toPiece = Quaternion.Conjugate(_pose.Orientation);
        Vector3 center = Vector3.Transform(((box.Min + box.Max) / 2) - _pose.Position, toPiece);
        Vector3 half = BepuGroundPiece.Turn(((box.Max - box.Min) / 2) + Margin, toPiece);
        _mesh.Tree.GetOverlaps(center - half, center + half, world.BufferPool, ref this);
        return true;
    }

    public bool LoopBody(int leafIndex)
    {
        ref Triangle corners = ref _mesh.Triangles[leafIndex];
        // A piece of a single triangle holds it twice.
        if (leafIndex == 1 && _mesh.Triangles.Length == 2 && IsSame(corners, _mesh.Triangles[0]))
        {
            return true;
        }
        // Bepu has them the other way round.
        TriangleShape triangle = new(ToWorld(corners.A), ToWorld(corners.C), ToWorld(corners.B));
        if (triangle.Touches(box))
        {
            found.Add(new(_key, triangle.A, triangle.B, triangle.C));
        }
        return true;
    }

    private static bool IsSame(in Triangle one, in Triangle other) => one.A == other.A && one.B == other.B && one.C == other.C;

    private readonly Vector3 ToWorld(Vector3 corner) => _pose.Position + Vector3.Transform(corner, _pose.Orientation);
}
