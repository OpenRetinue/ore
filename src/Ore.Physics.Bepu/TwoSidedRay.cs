// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using BepuPhysics;
using BepuPhysics.Collidables;
using BepuPhysics.CollisionDetection;
using BepuPhysics.Trees;
using BepuUtilities;
using Ore.Physics.Shapes;

namespace Ore.Physics.Bepu;

/// <summary>Takes the first hit of a ray, whichever side of a triangle it meets. Bepu's own ray passes a triangle from behind.</summary>
/// <param name="world">Has the ground.</param>
/// <param name="start">Where the ray begins.</param>
/// <param name="displacement">How far it goes.</param>
/// <param name="takesAny">Whether it ends with any hit, and not only with the nearest.</param>
internal struct TwoSidedRay(Simulation world, Vector3 start, Vector3 displacement, bool takesAny = false) : IBroadPhaseSweepTester, ISweepLeafTester
{
    private Mesh _mesh;
    private Matrix3x3 _orientation;
    private Vector3 _localStart;
    private Vector3 _localDisplacement;
    private StaticHandle _tested;

    public bool IsHit { get; private set; }

    public float Fraction { get; private set; } = float.PositiveInfinity;

    public Vector3 Normal { get; private set; }

    public StaticHandle Piece { get; private set; }

    public void Run() => world.BroadPhase.Sweep(start, start, displacement, 1, world.BufferPool, ref this);

    public void Test(CollidableReference collidable, ref float maximumT)
    {
        if (takesAny && IsHit)
        {
            return;
        }
        StaticReference piece = world.Statics[collidable.StaticHandle];
        RigidPose pose = piece.Pose;
        _tested = piece.Handle;
        _mesh = world.Shapes.GetShape<Mesh>(piece.Shape.Index);
        Matrix3x3.CreateFromQuaternion(pose.Orientation, out _orientation);
        Matrix3x3.TransformTranspose(start - pose.Position, _orientation, out _localStart);
        Matrix3x3.TransformTranspose(displacement, _orientation, out _localDisplacement);
        Vector3 halfSize = new(ShapeSweep.Tolerance);
        _mesh.Tree.Sweep(_localStart - halfSize, _localStart + halfSize, _localDisplacement, maximumT, world.BufferPool, ref this);
        maximumT = takesAny && IsHit ? 0 : Math.Min(maximumT, Fraction);
    }

    public void TestLeaf(int leafIndex, ref float maximumT)
    {
        if (takesAny && IsHit)
        {
            return;
        }
        ref Triangle corners = ref _mesh.Triangles[leafIndex];
        if ((Triangle.RayTest(corners.A, corners.B, corners.C, _localStart, _localDisplacement, out float fraction, out Vector3 normal)
                || Triangle.RayTest(corners.A, corners.C, corners.B, _localStart, _localDisplacement, out fraction, out normal))
            && fraction <= maximumT)
        {
            maximumT = takesAny ? 0 : fraction;
            Matrix3x3.Transform(normal, _orientation, out normal);
            (IsHit, Fraction, Normal, Piece) = (true, fraction, Vector3.Normalize(normal), _tested);
        }
    }
}
