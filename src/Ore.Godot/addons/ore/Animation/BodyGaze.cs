// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using System;
using System.Collections.Generic;
using Godot;
using Ore.Presentation.Bodies;

namespace Ore.Godot;

/// <summary>Turns the bones of a model to what the body looks at, from the pose that the clip gives in each frame.</summary>
internal sealed class BodyGaze
{
    private readonly Skeleton3D _skeleton;
    private readonly Transform3D _bodyFromSkeleton;
    private readonly Quaternion _turnOfSkeleton;
    private readonly GazeMotion _motion;
    private readonly Part[] _parts;
    private readonly int _head;

    private BodyGaze(GazeDefinition definition, Skeleton3D skeleton, in Transform3D bodyFromSkeleton, Part[] parts, int head, float temper)
    {
        (_skeleton, _bodyFromSkeleton, _parts, _head) = (skeleton, bodyFromSkeleton, parts, head);
        _turnOfSkeleton = bodyFromSkeleton.Basis.GetRotationQuaternion();
        _motion = new GazeMotion(definition, temper);
    }

    /// <summary>Where it looks, in world space, or null to let go.</summary>
    public Vector3? Target { get; set; }

    /// <summary>Whether the chest takes its share.</summary>
    public bool TurnsChest { get; set; }

    /// <summary>How much of the turn the chest takes instead, or null.</summary>
    public float? Chest { get; set; }

    /// <summary>Whether <see cref="Target"/> is another one than before, for which the head waits. The next frame takes it.</summary>
    public bool IsNewTarget { get; set; }

    /// <summary>Whether it has let go and no bone is turned.</summary>
    public bool IsOver => _motion.IsOver;

    /// <summary>Finds the bones in a skeleton.</summary>
    /// <param name="definition">The bones.</param>
    /// <param name="skeleton">Of the model.</param>
    /// <param name="bodyFromSkeleton">Where the skeleton is in the body.</param>
    /// <param name="fault">Gets what is wrong with a bone, or null.</param>
    /// <param name="temper">How the body differs from others: see <see cref="GazeMotion"/>.</param>
    public static BodyGaze? TryCreate(GazeDefinition definition, Skeleton3D skeleton, in Transform3D bodyFromSkeleton, out string? fault, float temper = 0.5f)
    {
        List<Part> parts = [];
        int above = -1;
        fault = null;
        foreach ((PartKind kind, GazeBone? wanted) in new[] { (PartKind.Chest, definition.Chest), (PartKind.Neck, definition.Neck), (PartKind.Head, definition.Head) })
        {
            if (wanted is not null)
            {
                fault ??= Add(kind, wanted.Bone, 0, bodyFromSkeleton);
                above = parts.Count > 0 ? parts[^1].Bone : -1;
            }
        }
        for (int eye = 0; eye < definition.Eyes.Count; eye++)
        {
            fault ??= Add(PartKind.Eye, definition.Eyes[eye].Bone, eye, bodyFromSkeleton);
        }
        return fault is null ? new BodyGaze(definition, skeleton, bodyFromSkeleton, [.. parts], parts.FindIndex(static part => part.Kind == PartKind.Head), temper) : null;

        string? Add(PartKind kind, string name, int eye, in Transform3D bodyFromSkeleton)
        {
            int bone = skeleton.FindBone(name);
            if (bone < 0)
            {
                return $"has no bone '{name}'";
            }
            if (above >= 0 && !skeleton.IsBelow(bone, above))
            {
                return $"has the bone '{name}' not below '{skeleton.GetBoneName(above)}'";
            }
            Quaternion rest = (bodyFromSkeleton.Basis.GetRotationQuaternion() * skeleton.GetBoneGlobalRest(bone).Basis.GetRotationQuaternion()).Normalized();
            parts.Add(new Part(kind, bone, eye, rest.Inverse() * Vector3.Back));
            return null;
        }
    }

    /// <summary>Begins anew with no bone turned: see <see cref="GazeMotion.Reset"/>.</summary>
    public void Reset(bool cuts) => _motion.Reset(cuts);

    /// <summary>Names the bones that it turns, without the eyes, on which nothing hangs.</summary>
    public void AddTo(TurnedBones turned)
    {
        foreach (Part part in _parts)
        {
            if (part.Kind != PartKind.Eye)
            {
                turned.Add(part.Bone);
            }
        }
    }

    /// <summary>Turns the bones for one frame. It belongs into a modifier of the skeleton, which gives the pose of the clip back afterwards.</summary>
    public void Turn(float seconds)
    {
        foreach (Part part in _parts)
        {
            part.Pose = _skeleton.GetBoneGlobalPose(part.Bone);
        }
        Transform3D head = _parts[_head].Pose;
        Vector3? way = Target is { } target ? _bodyFromSkeleton * ((_skeleton.GetGlobalTransformInterpolated().AffineInverse() * target) - head.Origin) - _bodyFromSkeleton.Origin : null;
        _motion.Step(seconds, way?.ToNumerics(), TurnsChest, Chest, IsNewTarget);
        IsNewTarget = false;
        System.Numerics.Vector3 ahead = AheadOf(_parts[_head]).ToNumerics();
        Quaternion before = Quaternion.Identity;
        foreach (Part part in _parts)
        {
            Quaternion turn;
            if (part.Kind == PartKind.Eye)
            {
                System.Numerics.Vector3 aheadOfEye = (before * AheadOf(part)).ToNumerics();
                turn = _motion.TurnEye(part.Eye, ref aheadOfEye).ToGodot();
            }
            else
            {
                turn = (part.Kind switch
                {
                    PartKind.Chest => _motion.TurnChest(ref ahead),
                    PartKind.Neck => _motion.TurnNeck(ref ahead),
                    _ => _motion.TurnHead(ref ahead),
                }).ToGodot();
            }
            // The turn is one of the body. Below the bones that have turned before, this is the same in the frame of the bone itself.
            Quaternion pose = (_turnOfSkeleton * part.Pose.Basis.GetRotationQuaternion()).Normalized();
            Quaternion own = pose.Inverse() * before.Inverse() * turn * before * pose;
            _skeleton.SetBonePoseRotation(part.Bone, (_skeleton.GetBonePoseRotation(part.Bone) * own).Normalized());
            if (part.Kind != PartKind.Eye)
            {
                before = (turn * before).Normalized();
            }
        }
    }

    private Vector3 AheadOf(Part part) => _turnOfSkeleton * (part.Pose.Basis.GetRotationQuaternion() * part.Ahead);

    private enum PartKind
    {
        Chest,
        Neck,
        Head,
        Eye,
    }

    /// <param name="kind">What it is.</param>
    /// <param name="bone">Its bone in the skeleton.</param>
    /// <param name="eye">Which of the eyes it is.</param>
    /// <param name="ahead">Where it looks, in the frame of the bone.</param>
    private sealed class Part(PartKind kind, int bone, int eye, Vector3 ahead)
    {
        public PartKind Kind => kind;

        public int Bone => bone;

        public int Eye => eye;

        public Vector3 Ahead => ahead;

        /// <summary>The pose that the clip gives in this frame, in the skeleton.</summary>
        public Transform3D Pose { get; set; }
    }
}
