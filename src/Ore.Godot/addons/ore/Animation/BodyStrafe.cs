// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using System;
using System.Collections.Generic;
using Godot;
using Ore.Presentation.Bodies;

namespace Ore.Godot;

/// <summary>Turns the legs of a body towards where it goes and the spine back, from the pose that the clip gives in each frame.</summary>
internal sealed class BodyStrafe
{
    // In radians. Further round, the waist looks wrung, and it looks better if the feet slide a little.
    private const float Most = 1.05f;

    // In seconds that the legs are behind.
    private const float Lag = 0.12f;

    private const float Nothing = 0.002f;

    private readonly Skeleton3D _skeleton;
    private readonly Vector3 _up;
    private readonly int[] _bones;
    private readonly Transform3D[] _poses;
    private float _turned;

    private BodyStrafe(Skeleton3D skeleton, Vector3 up, int[] bones)
    {
        (_skeleton, _up, _bones) = (skeleton, up, bones);
        _poses = new Transform3D[bones.Length];
    }

    /// <summary>How far the legs are to turn, in radians and to the left above 0.</summary>
    public float Goal { get; set; }

    /// <summary>Whether no bone is turned and none is to be.</summary>
    public bool IsOver => _turned == 0 && Goal == 0;

    /// <summary>Finds the bones in a skeleton.</summary>
    /// <param name="definition">The bones.</param>
    /// <param name="skeleton">Of the model.</param>
    /// <param name="up">Which way is up in the skeleton.</param>
    /// <param name="fault">Gets what is wrong with a bone, or null.</param>
    public static BodyStrafe? TryCreate(StrafeDefinition definition, Skeleton3D skeleton, Vector3 up, out string? fault)
    {
        int[] bones = new int[definition.Spine.Count + 1];
        for (int index = 0; index < bones.Length; index++)
        {
            string name = index == 0 ? definition.Hips : definition.Spine[index - 1];
            bones[index] = skeleton.FindBone(name);
            fault = bones[index] < 0 ? $"has no bone '{name}'"
                : index > 0 && !skeleton.IsBelow(bones[index], bones[index - 1]) ? $"has the bone '{name}' not below '{skeleton.GetBoneName(bones[index - 1])}'"
                : null;
            if (fault is not null)
            {
                return null;
            }
        }
        fault = null;
        return new BodyStrafe(skeleton, up, bones);
    }

    /// <summary>Begins anew, with the legs turned already if nobody saw them before.</summary>
    public void Reset(bool cuts) => _turned = cuts ? Math.Clamp(Goal, -Most, Most) : 0;

    /// <summary>Names the bones that it turns.</summary>
    public void AddTo(TurnedBones turned)
    {
        foreach (int bone in _bones)
        {
            turned.Add(bone);
        }
    }

    /// <summary>Turns the bones for one frame. It belongs into a modifier of the skeleton, which gives the pose of the clip back afterwards.</summary>
    public void Turn(float seconds)
    {
        _turned = Mathf.Lerp(Math.Clamp(Goal, -Most, Most), _turned, MathF.Exp(-seconds / Lag));
        if (Goal == 0 && MathF.Abs(_turned) < Nothing)
        {
            _turned = 0;
        }
        for (int index = 0; index < _bones.Length; index++)
        {
            _poses[index] = _skeleton.GetBoneGlobalPose(_bones[index]);
        }
        for (int index = 0; index < _bones.Length; index++)
        {
            // All turn about the same axis, so what the bones below have turned changes nothing of the own turn of a bone.
            Quaternion turn = new(_up, index == 0 ? _turned : -_turned / (_bones.Length - 1));
            Quaternion pose = _poses[index].Basis.GetRotationQuaternion();
            _skeleton.SetBonePoseRotation(_bones[index], (_skeleton.GetBonePoseRotation(_bones[index]) * (pose.Inverse() * turn * pose)).Normalized());
        }
    }
}
