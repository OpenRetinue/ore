// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using BepuPhysics;
using BepuPhysics.Collidables;
using BepuPhysics.Trees;

namespace Ore.Physics.Bepu;

/// <summary>Takes the top of the ground whose fraction of the ray is nearest to the middle.</summary>
internal struct GroundRay : IRayHitHandler
{
    private const float Middle = 0.5f;

    public GroundRay()
    {
    }

    public float Distance { get; private set; } = float.PositiveInfinity;

    public float Fraction { get; private set; }

    public Vector3 Normal { get; private set; }

    public StaticHandle Piece { get; private set; }

    public readonly bool AllowTest(CollidableReference collidable) => true;

    // Not asked for the triangles of a mesh when a ray is cast.
    public readonly bool AllowTest(CollidableReference collidable, int childIndex) => true;

    public void OnRayHit(
        in RayData ray, ref float maximumT, float t, Vector3 normal, CollidableReference collidable, int childIndex)
    {
        float distance = Math.Abs(t - Middle);
        if (distance < Distance || (distance == Distance && t < Fraction))
        {
            (Distance, Fraction, Normal, Piece) = (distance, t, normal, collidable.StaticHandle);
        }
    }
}
