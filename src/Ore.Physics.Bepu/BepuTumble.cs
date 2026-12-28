// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
using System.Numerics;
using BepuPhysics;
using BepuPhysics.Collidables;
using BepuPhysics.Constraints;
using BepuPhysics.Trees;
using BepuUtilities.Memory;
using Ore.Physics.Shapes;
using Ore.Physics.Tumbling;

namespace Ore.Physics.Bepu;

/// <summary>Moves one box at a time in the world of the ground, which has nothing else that moves. The box is there only for the step.</summary>
/// <remarks>The contacts of Bepu are springs without a coefficient of restitution. So they stop the box, and a pass after each step gives every contact that struck its share of the speed back,
/// solved over all contacts together, as Box2D does it.</remarks>
internal sealed class BepuTumble
{
    /// <summary>How Bepu solves a step. Fewer let a box of 1 cm tremble, or pass through the ground.</summary>
    private static readonly SolveDescription Solving = new(1, 4);

    private const float InnerStepsPerSecond = 240;
    private const int Passes = 10;

    // In metres per second. Slower contacts do not bounce, so that the box comes to rest.
    private const float LeastSpeed = 0.5f;

    private readonly TumbleContacts.Found _found = new();
    private readonly List<StaticHandle> _others = [];

    // The first step of a process compiles much of Bepu, about a quarter of a second. That belongs to loading, not to the first drop.
    private static readonly Lazy<bool> Compiled = new(RunOnce);

    public BepuTumble(bool isReady = false) => _ = isReady || Compiled.Value;

    public TumbleContacts Contacts => new(_found);

    public void Run(Simulation world, in TumblingBox box, ReadOnlySpan<SolidBox> others, float seconds, ref TumbleMotion motion, out TumbleStrike strike)
    {
        foreach (SolidBox other in others)
        {
            Vector3 size = other.Shape.Size;
            _others.Add(world.Statics.Add(new StaticDescription(other.Center, other.Shape.Orientation, world.Shapes.Add(new Box(size.X, size.Y, size.Z)))));
        }
        Box shape = new(box.Size.X, box.Size.Y, box.Size.Z);
        TypedIndex shapeIndex = world.Shapes.Add(shape);
        BodyHandle handle = world.Bodies.Add(BodyDescription.CreateDynamic(
            new RigidPose(motion.Position, Quaternion.Normalize(motion.Orientation)),
            new BodyVelocity(motion.Velocity, motion.AngularVelocity),
            shape.ComputeInertia(1),
            shapeIndex,
            new BodyActivityDescription(-1)));
        BodyReference body = world.Bodies[handle];
        int steps = Math.Max(1, (int)MathF.Ceiling((seconds * InnerStepsPerSecond) - 0.01f));
        float inner = seconds / steps;
        (_found.Friction, _found.Seconds) = (box.Friction, inner);
        strike = default;
        for (int step = 0; step < steps; step++)
        {
            Vector3 before = body.Pose.Position;
            _found.Count = 0;
            world.Timestep(inner);
            GiveBack(body, box.Elasticity, inner, before, ref strike);
            KeepAbove(world, body, before, Math.Min(Math.Min(box.Size.X, box.Size.Y), box.Size.Z) / 2);
        }
        motion = new(body.Pose.Position, body.Pose.Orientation, body.Velocity.Linear, body.Velocity.Angular);
        world.Bodies.Remove(handle);
        world.Shapes.Remove(shapeIndex);
        foreach (StaticHandle other in _others)
        {
            TypedIndex solid = world.Statics[other].Shape;
            world.Statics.Remove(other);
            world.Shapes.Remove(solid);
        }
        _others.Clear();
    }

    public static Simulation MakeWorld(BufferPool pool, BepuTumble tumble)
    {
        Simulation world = Simulation.Create(pool, tumble.Contacts, new RagdollMotionCallbacks(), Solving);
        world.Deterministic = true;
        return world;
    }

    private static bool RunOnce()
    {
        using BufferPool pool = new();
        BepuTumble tumble = new(isReady: true);
        using Simulation world = MakeWorld(pool, tumble);
        pool.Take(2, out Buffer<Triangle> triangles);
        triangles[0] = new(new(-5, 0, -5), new(5, 0, -5), new(5, 0, 5));
        triangles[1] = new(new(-5, 0, -5), new(5, 0, 5), new(-5, 0, 5));
        world.Statics.Add(new StaticDescription(Vector3.Zero, world.Shapes.Add(new Mesh(triangles, Vector3.One, pool))));
        SolidBox other = new(new BoxShape(Vector3.One, Quaternion.Identity), new(1, 0, 0));
        for (int turn = 0; turn < 3; turn++)
        {
            TumbleMotion motion = new(new(0, 0.3f, 0), Quaternion.CreateFromYawPitchRoll(turn, turn, 0), new(0, -2 - (20 * turn), 0), Vector3.UnitX);
            for (int step = 0; step < 30; step++)
            {
                tumble.Run(world, new(new(1, 0.1f, 0.1f), 0.3f, 0.4f), [other], 1 / 30f, ref motion, out _);
            }
        }
        return true;
    }

    private void GiveBack(BodyReference body, float elasticity, float seconds, Vector3 before, ref TumbleStrike strike)
    {
        bool isStruck = false;
        ReadOnlySpan<TumbleContacts.Contact> contacts = _found.Contacts.AsSpan(0, _found.Count);
        foreach (ref readonly TumbleContacts.Contact contact in contacts)
        {
            if (contact.Speed >= LeastSpeed && contact.Depth + (contact.Speed * seconds) >= 0)
            {
                isStruck = true;
                strike = contact.Speed > strike.Speed ? new(before + contact.Offset, contact.Normal, contact.Speed) : strike;
            }
        }
        if (!isStruck)
        {
            return;
        }
        Span<float> given = stackalloc float[contacts.Length];
        given.Clear();
        for (int pass = 0; pass < Passes; pass++)
        {
            for (int index = 0; index < contacts.Length; index++)
            {
                (Vector3 offset, Vector3 normal, float speed, float depth) = contacts[index];
                // One that does not strike yet may close its gap, and no more.
                float wanted = depth + (speed * seconds) < 0 ? depth / seconds : speed >= LeastSpeed ? elasticity * speed : 0;
                body.GetVelocityForOffset(offset, out Vector3 velocity);
                body.ComputeInverseInertia(out BepuUtilities.Symmetric3x3 inverse);
                Vector3 arm = Vector3.Cross(offset, normal);
                BepuUtilities.Symmetric3x3.TransformWithoutOverlap(arm, inverse, out Vector3 turned);
                float total = MathF.Max(0, given[index] + ((wanted - Vector3.Dot(velocity, normal)) / (body.LocalInertia.InverseMass + Vector3.Dot(arm, turned))));
                body.ApplyImpulse(normal * (total - given[index]), offset);
                given[index] = total;
            }
        }
    }

    // Triangles are solid from one side, so a thin box that turns fast could end up behind them.
    private static void KeepAbove(Simulation world, BodyReference body, Vector3 before, float half)
    {
        ref RigidPose pose = ref body.Pose;
        Nearest ray = new();
        world.RayCast(before, pose.Position - before, 1, world.BufferPool, ref ray);
        if (ray.Fraction <= 1)
        {
            pose.Position = before + ((pose.Position - before) * ray.Fraction) + (ray.Normal * half);
            ref Vector3 velocity = ref body.Velocity.Linear;
            velocity -= ray.Normal * MathF.Min(0, Vector3.Dot(velocity, ray.Normal));
        }
    }

    private struct Nearest : IRayHitHandler
    {
        public Nearest()
        {
        }

        public float Fraction { get; private set; } = float.PositiveInfinity;

        public Vector3 Normal { get; private set; }

        public readonly bool AllowTest(CollidableReference collidable) => collidable.Mobility == CollidableMobility.Static;

        public readonly bool AllowTest(CollidableReference collidable, int childIndex) => true;

        public void OnRayHit(in RayData ray, ref float maximumT, float t, Vector3 normal, CollidableReference collidable, int childIndex)
        {
            if (t < Fraction)
            {
                (Fraction, Normal, maximumT) = (t, Vector3.Normalize(normal), t);
            }
        }
    }
}
