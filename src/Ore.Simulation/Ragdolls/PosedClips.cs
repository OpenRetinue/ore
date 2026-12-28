// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Physics.Ragdolls;

namespace Ore.Simulation.Ragdolls;

/// <summary>The clips of a skeleton, ready to be read: where they have its bones at a moment, and how fast those move.</summary>
internal sealed class PosedClips
{
    // The fastest limb against its parent in clips at their own speed: a hook 50, other blows and jumps 28 to 38, a run 36, a walk 7. So it leaves
    // the blows as they are and holds what haste adds.
    private const float MostRadiansPerSecond = 40;

    private readonly RagdollSkeleton _skeleton;
    private readonly float _posesPerSecond;
    private readonly Dictionary<string, BonePose[]> _clips = new(StringComparer.Ordinal);
    private readonly BonePose[] _stands;

    public PosedClips(ClipPoses poses, RagdollSkeleton skeleton)
    {
        (_skeleton, _posesPerSecond) = (skeleton, poses.PosesPerSecond);
        foreach ((string clip, string text) in poses.Clips)
        {
            _clips[clip] = ClipPoses.FromText(text, skeleton.Bones.Length)
                ?? throw new ArgumentException($"The clip '{clip}' has no whole poses.", nameof(poses));
        }
        _stands = _clips[poses.Stands];
        Poses = poses;
        Lies = poses.Lies is { } lies ? new ClipMoment(lies, poses.GetSeconds(lies)!.Value, 0, Repeats: false) : null;
    }

    public ClipPoses Poses { get; }

    /// <summary>How somebody lies who is down, if the content says it.</summary>
    public ClipMoment? Lies { get; }

    [NoAllocation]
    public bool Has(string clip) => _clips.ContainsKey(clip);

    /// <summary>Reads how the bones move, in the frame of the body. As a whole they move nowhere, since that is for the body and not for its clip.</summary>
    /// <param name="moment">What the body plays, or null if it stands.</param>
    /// <param name="stepSeconds">The time over which the speed is taken.</param>
    /// <param name="bones">Gets the motion of each bone.</param>
    [NoAllocation]
    public void Read(ClipMoment? moment, float stepSeconds, Span<BoneMotion> bones)
    {
        ClipMoment now = moment ?? default;
        BonePose[] poses = now.Clip is { } clip && _clips.TryGetValue(clip, out BonePose[]? found) ? found : _stands;
        float seconds = ReferenceEquals(poses, _stands) && now.Clip is null ? 0 : now.Seconds;
        int count = _skeleton.Bones.Length;
        Span<BonePose> after = stackalloc BonePose[RagdollMotion.MostBones];
        Span<BonePose> before = stackalloc BonePose[RagdollMotion.MostBones];
        Sample(poses, seconds, now.Repeats, after);
        Sample(poses, seconds - (now.Rate * stepSeconds), now.Repeats, before);

        Vector3 momentum = Vector3.Zero;
        float shares = 0;
        for (int index = 0; index < count; index++)
        {
            RagdollBone bone = _skeleton.Bones[index];
            Vector3 turning = SpeedBetween(before[index].Orientation, after[index].Orientation, stepSeconds);
            if (bone.Parent < 0)
            {
                // Its place only moves the whole.
                bones[index] = new(after[index].Position, after[index].Orientation, Vector3.Zero, turning);
            }
            else
            {
                BoneMotion parent = bones[bone.Parent];
                Vector3 toJoint = Vector3.Transform(bone.RestPosition, parent.Orientation);
                bones[index] = new(
                    parent.Position + toJoint,
                    Quaternion.Normalize(parent.Orientation * after[index].Orientation),
                    parent.Velocity + Vector3.Cross(parent.AngularVelocity, toJoint),
                    parent.AngularVelocity + Vector3.Transform(turning, parent.Orientation));
            }
            BoneMotion own = bones[index];
            Vector3 toCentre = Vector3.Transform(new Vector3(0, bone.LengthMeters / 2, 0), own.Orientation);
            momentum += (own.Velocity + Vector3.Cross(own.AngularVelocity, toCentre)) * bone.MassShare;
            shares += bone.MassShare;
        }
        Vector3 mean = momentum / shares;
        for (int index = 0; index < count; index++)
        {
            bones[index] = bones[index] with { Velocity = bones[index].Velocity - mean };
        }
    }

    // The turn from one to the other in the frame of the parent, the shorter way round.
    private static Vector3 SpeedBetween(Quaternion from, Quaternion to, float seconds)
    {
        Quaternion turn = to * Quaternion.Conjugate(from);
        Vector3 axis = new(turn.X, turn.Y, turn.Z);
        float sine = axis.Length();
        if (sine < 1e-6f)
        {
            return Vector3.Zero;
        }
        float angle = 2 * MathF.Atan2(sine, MathF.Abs(turn.W));
        return axis * (MathF.CopySign(1, turn.W) * MathF.Min(angle / seconds, MostRadiansPerSecond) / sine);
    }

    private void Sample(BonePose[] poses, float seconds, bool repeats, Span<BonePose> into)
    {
        int count = _skeleton.Bones.Length;
        int last = (poses.Length / count) - 1;
        float at = float.IsFinite(seconds) ? seconds * _posesPerSecond : 0;
        at = repeats && last > 0 ? at - (MathF.Floor(at / last) * last) : at;
        at = Math.Clamp(at, 0, last);
        int first = (int)at;
        int second = Math.Min(first + 1, last);
        for (int index = 0; index < count; index++)
        {
            BonePose from = poses[(first * count) + index];
            BonePose to = poses[(second * count) + index];
            into[index] = new(Vector3.Lerp(from.Position, to.Position, at - first), Quaternion.Slerp(from.Orientation, to.Orientation, at - first));
        }
    }
}
