// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using Godot;

namespace Ore.Godot;

/// <summary>Keeps the pose that a clip has left the bones in, and blends it away over whatever the clips show after it. The transition of an animation tree knows two clips, and drops the
/// older one as soon as a third begins.</summary>
internal sealed class PoseBlendOut(Skeleton3D skeleton)
{
    private readonly Vector3[] _positions = new Vector3[skeleton.GetBoneCount()];
    private readonly Quaternion[] _turns = new Quaternion[skeleton.GetBoneCount()];
    private float _from;
    private float _seconds;

    public float SecondsLeft { get; private set; }

    public bool IsOver => SecondsLeft <= 0;

    // How much of the kept pose is shown.
    private float Share => IsOver ? 0 : _from * Mathf.SmoothStep(0, 1, SecondsLeft / _seconds);

    /// <summary>Takes the pose that is shown now.</summary>
    public void Begin(float seconds)
    {
        for (int bone = 0; bone < _positions.Length; bone++)
        {
            (_positions[bone], _turns[bone]) = Find(bone);
        }
        (_from, _seconds, SecondsLeft) = (1, seconds, seconds);
    }

    /// <summary>Lets what is left go within so many seconds.</summary>
    public void Hurry(float seconds)
    {
        if (SecondsLeft > seconds)
        {
            (_from, _seconds, SecondsLeft) = (Share, seconds, seconds);
        }
    }

    /// <summary>Lets go of the pose at once.</summary>
    public void End() => SecondsLeft = 0;

    /// <summary>Shows one frame. It belongs into a modifier of the skeleton, which gives the pose of the clips back afterwards.</summary>
    public void Step(float seconds)
    {
        SecondsLeft -= seconds;
        Show();
    }

    /// <summary>Puts the bones where they are shown.</summary>
    public void Show()
    {
        if (IsOver)
        {
            return;
        }
        for (int bone = 0; bone < _positions.Length; bone++)
        {
            (Vector3 position, Quaternion turn) = Find(bone);
            skeleton.SetBonePosePosition(bone, position);
            skeleton.SetBonePoseRotation(bone, turn);
        }
    }

    /// <summary>Finds where a bone is shown, in the skeleton, outside of the modifier.</summary>
    public Transform3D FindGlobalPose(int bone)
    {
        Transform3D pose = Transform3D.Identity;
        for (int at = bone; at >= 0; at = skeleton.GetBoneParent(at))
        {
            (Vector3 position, Quaternion turn) = Find(at);
            pose = new Transform3D(new Basis(turn) * Basis.FromScale(skeleton.GetBonePoseScale(at)), position) * pose;
        }
        return pose;
    }

    private (Vector3 Position, Quaternion Turn) Find(int bone)
    {
        (Vector3 position, Quaternion turn) = (skeleton.GetBonePosePosition(bone), skeleton.GetBonePoseRotation(bone).Normalized());
        float share = Share;
        return share > 0 ? (position.Lerp(_positions[bone], share), turn.Slerp(_turns[bone], share).Normalized()) : (position, turn);
    }
}
