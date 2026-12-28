// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
using System.Numerics;
using BepuPhysics;
using BepuPhysics.Collidables;
using BepuPhysics.CollisionDetection;
using BepuPhysics.Constraints;

namespace Ore.Physics.Bepu;

/// <summary>Stops a box at what is solid, and notes each contact as it was before the step.</summary>
internal struct TumbleContacts(TumbleContacts.Found found) : INarrowPhaseCallbacks
{
    private const int MostContacts = 64;

    private static readonly SpringSettings Stiff = new(120, 1);

    private Simulation _world = null!;

    public void Initialize(Simulation simulation) => _world = simulation;

    public readonly bool AllowContactGeneration(int workerIndex, CollidableReference a, CollidableReference b, ref float speculativeMargin) => true;

    public readonly bool AllowContactGeneration(int workerIndex, CollidablePair pair, int childIndexA, int childIndexB) => true;

    // The box is always the first of the two, since the other is static.
    public readonly bool ConfigureContactManifold<TManifold>(
        int workerIndex, CollidablePair pair, ref TManifold manifold, out PairMaterialProperties pairMaterial)
        where TManifold : unmanaged, IContactManifold<TManifold>
    {
        BodyReference body = _world.Bodies[pair.A.BodyHandle];
        for (int index = 0; index < manifold.Count && found.Count < MostContacts; index++)
        {
            manifold.GetContact(index, out Vector3 offset, out Vector3 normal, out float depth, out _);
            body.GetVelocityForOffset(offset, out Vector3 velocity);
            float speed = (Gravity.MetersPerSecondSquared * found.Seconds * normal.Y) - Vector3.Dot(velocity, normal);
            found.Contacts[found.Count++] = new(offset, normal, speed, depth);
        }
        pairMaterial = new PairMaterialProperties(found.Friction, 2, Stiff);
        return true;
    }

    public readonly bool ConfigureContactManifold(int workerIndex, CollidablePair pair, int childIndexA, int childIndexB, ref ConvexContactManifold manifold) => true;

    public readonly void Dispose()
    {
    }

    /// <param name="Offset">Where it is, from the middle of the box.</param>
    /// <param name="Normal">The direction away from the surface.</param>
    /// <param name="Speed">How fast the box comes towards the surface there.</param>
    /// <param name="Depth">How deep it is in the surface, or below 0 how far from it.</param>
    internal readonly record struct Contact(Vector3 Offset, Vector3 Normal, float Speed, float Depth);

    /// <summary>What the world and whoever steps it share, since Bepu keeps a copy of its callbacks.</summary>
    internal sealed class Found
    {
        public Contact[] Contacts { get; } = new Contact[MostContacts];

        public int Count { get; set; }

        public float Friction { get; set; }

        public float Seconds { get; set; }
    }
}
