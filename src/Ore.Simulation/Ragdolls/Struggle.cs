// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Physics.Ragdolls;

namespace Ore.Simulation.Ragdolls;

/// <summary>Where the joints of a body want to go that fights whatever holds it: the legs kick, the arms reach for the bone that is held, and the trunk arches and twists, in bursts with
/// pauses.</summary>
/// <remarks>The skeleton does not say what a leg is, so it is told by the rest pose: a chain of bones that ends beside the middle of the body is a limb, and one that reaches far down is a leg.
/// Anything else, such as a tail, moves with the trunk.</remarks>
internal sealed class Struggle
{
    // As shares of the height of the root in the rest pose.
    private const float BesideTheMiddle = 0.02f;
    private const float FarDown = 0.5f;

    // As a share of the limit, so that no joint fights it.
    private const float MostSwing = 0.95f;

    // How long everybody fights at first. It takes as long again until they rest as the noise has it.
    private const float BurstSeconds = 1;

    // Of the noise that all legs share. Each joint has keys of its own.
    private const int LegsKey = -1;

    private readonly RagdollSkeleton _skeleton;
    private readonly Joint[] _joints;
    private readonly List<Arm> _arms = [];

    public Struggle(RagdollSkeleton skeleton)
    {
        int count = skeleton.Bones.Length;
        _skeleton = skeleton;
        _joints = new Joint[count];
        var rest = new BonePose[count];
        skeleton.ReadRest(rest);
        for (int index = 1; index < count; index++)
        {
            _joints[index] = MakeJoint(skeleton.Bones[index], rest[index], Vector3.UnitZ, new(0, 0.6f, 0.35f, 0.6f), 1 + (index * 8), 1.1f);
        }
        float height = rest[0].Position.Y;
        for (int tip = 1; tip < count; tip++)
        {
            Vector3 end = EndOf(rest, tip);
            if (MathF.Abs(end.X) < BesideTheMiddle * height || CountChildren(skeleton, tip) > 0)
            {
                continue;
            }
            int first = tip;
            int longest = tip;
            for (int bone = skeleton.Bones[tip].Parent; bone > 0 && CountChildren(skeleton, bone) == 1; bone = skeleton.Bones[bone].Parent)
            {
                int next = ChildOf(skeleton, bone);
                int after = ChildOf(skeleton, longest);
                float length = skeleton.Bones[bone].LengthMeters + skeleton.Bones[next].LengthMeters;
                longest = after < 0 || length >= skeleton.Bones[longest].LengthMeters + skeleton.Bones[after].LengthMeters ? bone : longest;
                first = bone;
            }
            bool isLeg = end.Y < FarDown * height;
            int lower = ChildOf(skeleton, longest);
            for (int bone = first; bone >= 0; bone = ChildOf(skeleton, bone))
            {
                Vector3 bends = isLeg && bone == lower ? -Vector3.UnitZ : Vector3.UnitZ;
                Reach reach = isLeg
                    ? bone == longest ? new(0.3f, 0.6f, 0.15f, 0.3f) : bone == lower ? new(0.35f, 0.4f, 0.05f, 0.3f) : new(0, 0.3f, 0.1f, 0.3f)
                    : bone == longest || bone == lower ? new(0.25f, 0.3f, 0.3f, 0.4f) : new(0.1f, 0.3f, 0.3f, 0.4f);
                _joints[bone] = MakeJoint(skeleton.Bones[bone], rest[bone], bends, reach, 1 + (first * 8), isLeg ? 2.8f : 2.2f) with
                {
                    Turns = isLeg ? MathF.Sign(end.X) : 0,
                    Delay = bone == longest || bone < longest ? 0 : bone == lower ? 0.12f : 0.2f,
                };
            }
            if (!isLeg && lower >= 0)
            {
                _arms.Add(new(longest, lower, ChildOf(skeleton, lower), Vector3.Distance(rest[longest].Position, rest[lower].Position), skeleton.Bones[lower].LengthMeters, MathF.Sign(end.X)));
            }
        }
    }

    /// <summary>Where each joint is driven now.</summary>
    /// <param name="body">Whose it is, since no two bodies fight alike.</param>
    /// <param name="seconds">Since it began.</param>
    /// <param name="strength">From 0 to 1. Whoever is weaker kicks less far and rests for longer.</param>
    /// <param name="bones">Where the bones are now, in world space.</param>
    /// <param name="held">The bone that is held.</param>
    /// <param name="drives">Gets a drive for each bone.</param>
    [NoAllocation]
    public void Read(long body, double seconds, float strength, ReadOnlySpan<BonePose> bones, int held, Span<JointDrive> drives)
    {
        float effort = Ease(Math.Clamp((Noise(body, 0, seconds * 0.9) + 0.05f + (0.5f * strength)) / 0.4f, 0, 1));
        // Whoever is seized fights at once.
        effort = float.Lerp(1, effort, Ease((float)Math.Clamp((seconds - BurstSeconds) / BurstSeconds, 0, 1)));
        float amount = 0.15f + (0.85f * effort * (0.5f + (0.5f * strength)));
        drives[0] = new(Quaternion.Identity, 0);
        Span<float> reaches = stackalloc float[RagdollMotion.MostBones];
        Span<Vector3> goals = stackalloc Vector3[RagdollMotion.MostBones];
        Span<float> twists = stackalloc float[RagdollMotion.MostBones];
        reaches.Clear();
        twists.Clear();
        foreach (Arm arm in _arms)
        {
            int key = _joints[arm.Upper].Key;
            Vector3 pull = new Vector3(0.25f * Noise(body, key + 3, seconds * 2.5), 0.2f * Noise(body, key + 4, seconds * 2.5), 0.25f + (0.35f * Noise(body, key + 5, seconds * 2.5))) * effort;
            Aim(arm, bones, held, pull, goals, twists, reaches);
            // Now and then a hand loses its hold and beats about.
            float grips = Ease(Math.Clamp((Noise(body, key + 6, seconds * 0.7) + 0.6f) / 0.25f, 0, 1));
            reaches[arm.Upper] *= grips;
            reaches[arm.Lower] *= grips;
            if (arm.Hand >= 0)
            {
                reaches[arm.Hand] *= grips;
            }
        }
        for (int index = 1; index < _joints.Length; index++)
        {
            ref readonly Joint joint = ref _joints[index];
            double at = (seconds - joint.Delay) * joint.Rate;
            float bend = Noise(body, joint.Key, at);
            // The legs of both sides kick in turn.
            bend = joint.Turns == 0 ? bend : Math.Clamp((1.1f * joint.Turns * Noise(body, LegsKey, at)) + (0.6f * bend), -1, 1);
            Vector3 swing = (joint.Mean * (0.3f + (0.7f * effort))) + (((joint.Bend * bend) + (joint.Side * Noise(body, joint.Key + 1, at))) * amount);
            float reach = reaches[index];
            swing = Vector3.Lerp(swing, goals[index], reach);
            if (joint.BendAxis is { } axis)
            {
                float bent = Vector3.Dot(swing, axis);
                swing = (axis * Math.Clamp(bent, joint.BendLeast, joint.BendMost)) + Shorten(swing - (axis * bent), joint.Play);
            }
            else
            {
                swing = Shorten(swing, joint.Most);
            }
            float twist = (joint.Twist * amount * Noise(body, joint.Key + 2, at) * (1 - reach)) + (twists[index] * reach);
            float share = float.Lerp(0.2f + (0.8f * effort), 0.7f + (0.3f * effort), reach);
            drives[index] = new(Quaternion.Normalize(joint.Rest * TurnOf(swing) * Quaternion.CreateFromAxisAngle(Vector3.UnitY, twist)), strength * share);
        }
    }

    // The law of cosines for the elbow, which points down and outwards. It is worked out from where the shoulder is now, since a bent trunk would leave the hands too low.
    [NoAllocation]
    private void Aim(in Arm arm, ReadOnlySpan<BonePose> bones, int held, Vector3 pull, Span<Vector3> goals, Span<float> twists, Span<float> reaches)
    {
        Quaternion chest = bones[_skeleton.Bones[arm.Upper].Parent].Orientation;
        Vector3 forward = Vector3.Transform(Vector3.UnitZ, chest);
        Vector3 grip = bones[held].Position + Vector3.Transform(new Vector3(0, _skeleton.Bones[held].LengthMeters / 2, 0), bones[held].Orientation)
            + Vector3.Transform(new Vector3(arm.Side * 0.5f, 0, 1) * _skeleton.Bones[held].RadiusMeters, chest);
        // The wrist is beside the grip, on its own side.
        Vector3 way = grip + Vector3.Transform(new Vector3(arm.Side * 0.15f, -0.1f, 0.15f) * arm.LowerMeters, chest) + (Vector3.Transform(pull, chest) * arm.LowerMeters) - bones[arm.Upper].Position;
        (float upperMeters, float lowerMeters) = (arm.UpperMeters, arm.LowerMeters);
        float longest = upperMeters + lowerMeters;
        float reach = held == arm.Upper || held == arm.Lower || held == arm.Hand ? 0 : Math.Clamp(((1.3f * longest) - way.Length()) / (0.3f * longest), 0, 1);
        if (reach <= 0)
        {
            return;
        }
        // An elbow does not close all the way. What is nearer than that is reached from in front.
        float shortest = MathF.Sqrt((upperMeters * upperMeters) + (lowerMeters * lowerMeters) + (2 * upperMeters * lowerMeters * MathF.Cos(_joints[arm.Lower].Most))) + 0.001f;
        float missing = (shortest * shortest) - way.LengthSquared();
        if (missing > 0)
        {
            float ahead = Vector3.Dot(way, forward);
            way += forward * (MathF.Sqrt((ahead * ahead) + missing) - ahead);
        }
        float distance = way.Length();
        way /= distance;
        distance = MathF.Min(distance, longest * 0.99f);
        Vector3 elbow = Vector3.Transform(new Vector3(arm.Side, -1, 0), chest);
        elbow = Vector3.Normalize(elbow - (way * Vector3.Dot(elbow, way)));
        float cosine = Math.Clamp(((upperMeters * upperMeters) + (distance * distance) - (lowerMeters * lowerMeters)) / (2 * upperMeters * distance), -1, 1);
        Vector3 along = (way * cosine) + (elbow * MathF.Sqrt(1 - (cosine * cosine)));
        // From where the bone before it is now, since the weight of the forearm twists the upper arm.
        Vector3 wrist = bones[arm.Upper].Position + (way * distance);
        goals[arm.Upper] = SwingTo(chest * _joints[arm.Upper].Rest, along, _joints[arm.Upper].Most);
        goals[arm.Lower] = SwingTo(bones[arm.Upper].Orientation * _joints[arm.Lower].Rest, wrist - bones[arm.Lower].Position, _joints[arm.Lower].Most);
        twists[arm.Upper] = FindTwist(arm, chest, goals[arm.Upper], Vector3.Cross(along, way));
        reaches[arm.Upper] = reaches[arm.Lower] = reach;
        if (arm.Hand >= 0)
        {
            goals[arm.Hand] = SwingTo(bones[arm.Lower].Orientation * _joints[arm.Hand].Rest, grip - bones[arm.Hand].Position, _joints[arm.Hand].Most);
            reaches[arm.Hand] = reach;
        }
    }

    // An elbow that bends one way opens towards the grip only if the upper arm is twisted so that its axis is across the way there.
    [NoAllocation]
    private float FindTwist(in Arm arm, Quaternion chest, Vector3 swing, Vector3 across)
    {
        if (_joints[arm.Lower].BendAxis is not { } bend)
        {
            return 0;
        }
        Vector3 axis = Vector3.Transform(bend, _joints[arm.Lower].Rest);
        Vector3 wanted = Vector3.Transform(across, Quaternion.Conjugate(chest * _joints[arm.Upper].Rest * TurnOf(swing)));
        float twist = MathF.Atan2((axis.Z * wanted.X) - (axis.X * wanted.Z), (axis.X * wanted.X) + (axis.Z * wanted.Z));
        RagdollBone upper = _skeleton.Bones[arm.Upper];
        return Math.Clamp(twist, upper.TwistLeastRadians * MostSwing, upper.TwistMostRadians * MostSwing);
    }

    private Vector3 EndOf(ReadOnlySpan<BonePose> bones, int bone) =>
        bones[bone].Position + Vector3.Transform(new Vector3(0, _skeleton.Bones[bone].LengthMeters, 0), bones[bone].Orientation);

    private static Joint MakeJoint(in RagdollBone bone, in BonePose rest, Vector3 bends, in Reach reach, int key, float rate)
    {
        if (bone.BendAxis is { } given)
        {
            Vector3 axis = Vector3.Normalize(given);
            float most = bone.BendMostRadians >= -bone.BendLeastRadians ? bone.BendMostRadians : bone.BendLeastRadians;
            Vector3 across = Vector3.Cross(axis, Vector3.UnitY) * bone.SwingRadians;
            return new(bone.RestOrientation, axis * most * reach.Mean, axis * most * reach.Bend, across * reach.Side, 0, MathF.Abs(most) * MostSwing, key, rate)
            {
                BendAxis = axis,
                BendLeast = bone.BendLeastRadians * MostSwing,
                BendMost = bone.BendMostRadians * MostSwing,
                Play = bone.SwingRadians * MostSwing,
            };
        }
        Vector3 bend = AxisTowards(rest.Orientation, bends) * bone.SwingRadians;
        Vector3 side = Vector3.Cross(bend, Vector3.UnitY);
        float twist = MathF.Min(-bone.TwistLeastRadians, bone.TwistMostRadians) * reach.Twist;
        return new(bone.RestOrientation, bend * reach.Mean, bend * reach.Bend, side * reach.Side, twist, bone.SwingRadians * MostSwing, key, rate);
    }

    // The axis in the frame of the bone about which it bends that way.
    private static Vector3 AxisTowards(Quaternion bone, Vector3 way)
    {
        Quaternion back = Quaternion.Conjugate(bone);
        Vector3 axis = Vector3.Cross(Vector3.UnitY, Vector3.Transform(way, back));
        axis = axis.LengthSquared() < 0.1f ? Vector3.Cross(Vector3.UnitY, Vector3.Transform(Vector3.UnitY, back)) : axis;
        return Vector3.Normalize(axis);
    }

    // A swing is an axis across the bone, as long as the angle.
    private static Vector3 SwingTo(Quaternion bone, Vector3 way, float most)
    {
        Vector3 local = Vector3.Transform(way, Quaternion.Conjugate(bone));
        Vector3 axis = Vector3.Cross(Vector3.UnitY, local);
        float sine = axis.Length();
        return sine < 1e-5f ? Vector3.Zero : axis * (MathF.Min(most, MathF.Atan2(sine, local.Y)) / sine);
    }

    private static Vector3 Shorten(Vector3 swing, float most) => swing.Length() is var length && length > most ? swing * (most / length) : swing;

    private static Quaternion TurnOf(Vector3 swing) =>
        swing.Length() is > 1e-5f and float angle ? Quaternion.CreateFromAxisAngle(swing / angle, angle) : Quaternion.Identity;

    // From -1 to 1, smooth in between.
    private static float Noise(long body, int key, double at)
    {
        double knot = Math.Floor(at);
        return float.Lerp(NoiseAt(body, key, (long)knot), NoiseAt(body, key, (long)knot + 1), Ease((float)(at - knot)));
    }

    private static float NoiseAt(long body, int key, long knot)
    {
        ulong seed = (ulong)body;
        seed = RandomNumbers.Mix(ref seed) + (ulong)key;
        seed = RandomNumbers.Mix(ref seed) + (ulong)knot;
        return ((RandomNumbers.Mix(ref seed) >> 40) * (2f / (1 << 24))) - 1;
    }

    private static float Ease(float share) => share * share * (3 - (2 * share));

    private static int CountChildren(RagdollSkeleton skeleton, int bone) => skeleton.Bones.Count(one => one.Parent == bone);

    private static int ChildOf(RagdollSkeleton skeleton, int bone)
    {
        for (int index = bone + 1; index < skeleton.Bones.Length; index++)
        {
            if (skeleton.Bones[index].Parent == bone)
            {
                return index;
            }
        }
        return -1;
    }

    // As shares of the limits of the joint: how it is bent on the whole, and how far it goes to both sides of that.
    private readonly record struct Reach(float Mean, float Bend, float Side, float Twist);

    private readonly record struct Joint(Quaternion Rest, Vector3 Mean, Vector3 Bend, Vector3 Side, float Twist, float Most, int Key, float Rate)
    {
        // The side of a leg, or 0.
        public float Turns { get; init; }

        // In seconds, so that the knee follows the hip.
        public float Delay { get; init; }

        // Of a joint that bends one way, with its limits.
        public Vector3? BendAxis { get; init; }

        public float BendLeast { get; init; }

        public float BendMost { get; init; }

        // How far it gives to the sides.
        public float Play { get; init; }
    }

    private readonly record struct Arm(int Upper, int Lower, int Hand, float UpperMeters, float LowerMeters, float Side);
}
