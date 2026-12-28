// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using BepuPhysics;
using BepuPhysics.Collidables;
using BepuPhysics.CollisionDetection;
using BepuPhysics.Trees;
using Ore.Physics.Shapes;

namespace Ore.Physics.Bepu;

/// <summary>
/// Takes the first touch of a moving sphere. Bepu only finds the triangles on the way: its own sweep past a mesh passes
/// over some of them.
/// </summary>
internal struct SphereSweep(Simulation world, Vector3 start, Vector3 displacement, float radius)
    : IBroadPhaseSweepTester, ISweepLeafTester
{
    private Mesh _mesh;
    private Vector3 _localStart;
    private Vector3 _localDisplacement;
    private Vector3 _localNormal;
    private bool _isNearer;

    public bool IsHit { get; private set; }

    public float Fraction { get; private set; } = float.PositiveInfinity;

    public Vector3 Normal { get; private set; }

    public StaticHandle Piece { get; private set; }

    private readonly Vector3 HalfSize => new(radius + ShapeSweep.Tolerance);

    public void Run()
    {
        Vector3 halfSize = HalfSize;
        world.BroadPhase.Sweep(start - halfSize, start + halfSize, displacement, 1, world.BufferPool, ref this);
    }

    public void Test(CollidableReference collidable, ref float maximumT)
    {
        StaticReference piece = world.Statics[collidable.StaticHandle];
        RigidPose pose = piece.Pose;
        var toPiece = Quaternion.Conjugate(pose.Orientation);
        _mesh = world.Shapes.GetShape<Mesh>(piece.Shape.Index);
        _localStart = Vector3.Transform(start - pose.Position, toPiece);
        _localDisplacement = Vector3.Transform(displacement, toPiece);
        _isNearer = false;
        Vector3 halfSize = HalfSize;
        _mesh.Tree.Sweep(
            _localStart - halfSize, _localStart + halfSize, _localDisplacement, maximumT, world.BufferPool, ref this);
        if (_isNearer)
        {
            maximumT = Fraction;
            Piece = piece.Handle;
            Normal = Vector3.Transform(_localNormal, pose.Orientation);
        }
    }

    public void TestLeaf(int leafIndex, ref float maximumT)
    {
        ref Triangle corners = ref _mesh.Triangles[leafIndex];
        TriangleShape triangle = new(corners.A, corners.B, corners.C);
        if (!ShapeSweep.SweepSphere(triangle, Vector3.Zero, _localStart, _localDisplacement, radius, out SweepHit hit)
            || hit.EnterFraction >= Fraction)
        {
            return;
        }
        Vector3 center = _localStart + (_localDisplacement * hit.EnterFraction);
        _localNormal = hit.EnterFraction > 0
            ? Vector3.Normalize(center - triangle.GetClosestPoint(center))
            : Vector3.Zero;
        (IsHit, _isNearer, Fraction) = (true, true, hit.EnterFraction);
        maximumT = hit.EnterFraction;
    }
}
