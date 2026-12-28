// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using BepuPhysics;
using BepuPhysics.Constraints;
using Ore.Physics.Ragdolls;

namespace Ore.Physics.Bepu;

/// <content>The strength of the joints: a servo beside the friction of each, only while they are driven.</content>
internal sealed partial class BepuRagdollWorld
{
    // How many times the weight that hangs from a joint it can hold with all its strength.
    private const float WeightsHeld = 2.5f;

    // In radians per second.
    private const float FastestDrive = 25;

    // Softer than the limits, which win where the two meet.
    private static readonly SpringSettings Pull = new(12, 1);

    public void Drive(RagdollHandle handle, ReadOnlySpan<JointDrive> drives)
    {
        Fall fall = FallOf(handle);
        if (drives.IsEmpty)
        {
            StopDriving(fall);
            return;
        }
        int count = fall.Skeleton.Bones.Length;
        if (drives.Length != count)
        {
            throw new ArgumentException($"The body has {count} bones.", nameof(drives));
        }
        for (int child = 1; child < count; child++)
        {
            if (!IsTurn(drives[child].Turn) || !(drives[child].Strength is >= 0 and <= 1))
            {
                throw new ArgumentException("A drive is a turn and a strength from 0 to 1.", nameof(drives));
            }
        }
        if (!fall.IsDriven)
        {
            FindTorques(fall.Skeleton, fall.Torques);
        }
        for (int child = 1; child < count; child++)
        {
            AngularServo servo = new()
            {
                TargetRelativeRotationLocalA = Quaternion.Normalize(drives[child].Turn),
                SpringSettings = Pull,
                ServoSettings = new ServoSettings(FastestDrive, 0, fall.Torques[child] * drives[child].Strength),
            };
            if (fall.IsDriven)
            {
                _world.Solver.ApplyDescription(fall.Drives[child], servo);
            }
            else
            {
                fall.Drives[child] = _world.Solver.Add(fall.Bodies[fall.Skeleton.Bones[child].Parent], fall.Bodies[child], servo);
            }
        }
        fall.IsDriven = true;
        Support(fall);
    }

    // The joints of a light bone such as the neck part when a whole body kicks below it. The origin of the held bone is a point of its parent too, which is held there as well, softly, since two stiff
    // holds make a weak body tremble at 30 steps a second.
    private void Support(Fall fall)
    {
        if (fall.HeldBone > 0 && !fall.IsSupported)
        {
            RagdollBone held = fall.Skeleton.Bones[fall.HeldBone];
            Vector3 inParent = held.RestPosition - new Vector3(0, fall.Skeleton.Bones[held.Parent].LengthMeters / 2, 0);
            fall.Support = _world.Solver.Add(
                fall.Holder,
                fall.Bodies[held.Parent],
                new BallSocket { LocalOffsetA = Vector3.Zero, LocalOffsetB = inParent, SpringSettings = Limits });
            fall.IsSupported = true;
        }
    }

    private void StopSupporting(Fall fall)
    {
        if (fall.IsSupported)
        {
            _world.Solver.Remove(fall.Support);
            fall.IsSupported = false;
        }
    }

    private void StopDriving(Fall fall)
    {
        StopSupporting(fall);
        if (fall.IsDriven)
        {
            for (int child = 1; child < fall.Skeleton.Bones.Length; child++)
            {
                _world.Solver.Remove(fall.Drives[child]);
            }
            fall.IsDriven = false;
        }
    }

    // From the weight that hangs from each joint in the rest pose, or that of the rest of the body if it is less, so that a strength means the same for a rat and for a giant.
    private static void FindTorques(RagdollSkeleton skeleton, Span<float> torques)
    {
        int count = skeleton.Bones.Length;
        Span<BonePose> rest = stackalloc BonePose[RagdollMotion.MostBones];
        Span<Vector3> moments = stackalloc Vector3[RagdollMotion.MostBones];
        Span<float> masses = stackalloc float[RagdollMotion.MostBones];
        skeleton.ReadRest(rest);
        for (int index = 0; index < count; index++)
        {
            RagdollBone bone = skeleton.Bones[index];
            masses[index] = bone.MassShare;
            moments[index] = (rest[index].Position + HalfAlong(bone, rest[index].Orientation)) * bone.MassShare;
        }
        for (int index = count - 1; index > 0; index--)
        {
            masses[skeleton.Bones[index].Parent] += masses[index];
            moments[skeleton.Bones[index].Parent] += moments[index];
        }
        for (int index = 1; index < count; index++)
        {
            float beyond = Vector3.Distance(moments[index], rest[index].Position * masses[index]);
            float before = Vector3.Distance(moments[0] - moments[index], rest[index].Position * (masses[0] - masses[index]));
            torques[index] = WeightsHeld * MathF.Min(beyond, before) / masses[0] * skeleton.MassKilograms * Gravity.MetersPerSecondSquared;
        }
    }

    private sealed partial class Fall
    {
        public ConstraintHandle[] Drives { get; } = new ConstraintHandle[RagdollMotion.MostBones];

        public float[] Torques { get; } = new float[RagdollMotion.MostBones];

        public bool IsDriven { get; set; }

        public ConstraintHandle Support { get; set; }

        public bool IsSupported { get; set; }
    }
}
