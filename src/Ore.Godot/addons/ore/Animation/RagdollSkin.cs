// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


#nullable enable

using System;
using System.Collections.Generic;
using Godot;
using Ore.Physics.Ragdolls;
using Ore.Simulation.Ragdolls;

namespace Ore.Godot;

/// <summary>Puts the bones of a model where a ragdoll has them: each bone of a <see cref="SkeletonDefinition"/> is found in the skeleton of the model by its name.
/// The bones of the model that the definition does not name keep their pose from their parent, as the fingers follow a hand.</summary>
internal sealed class RagdollSkin
{
    private readonly Skeleton3D _skeleton;
    private readonly int[] _bones;

    // The place of the parent of each bone in the definition, or -1.
    private readonly int[] _parents;

    // From the frame that a bone has in the definition to that of the bone of the model, in the bone itself, which are the same for all poses.
    private readonly Quaternion[] _offsets;

    // From where a ragdoll has each bone in its parent to where the clip has it there, for the first bone in the skeleton. A limb keeps its length on the way, which it would not if each bone
    // went its own way through the skeleton.
    private readonly Placement[] _apart;
    private readonly Placement[] _shown;

    private RagdollSkin(Skeleton3D skeleton, int[] bones, int[] parents, Quaternion[] offsets)
    {
        (_skeleton, _bones, _parents, _offsets) = (skeleton, bones, parents, offsets);
        _apart = new Placement[bones.Length];
        _shown = new Placement[bones.Length];
    }

    public int Count => _bones.Length;

    /// <summary>Finds the bones of a definition in a skeleton.</summary>
    /// <param name="definition">The bones, whose rest pose is that of the skeleton of the model when its body stands where it is drawn.</param>
    /// <param name="skeleton">Of the model.</param>
    /// <param name="bodyFromSkeleton">Where the skeleton is in the body, for the turn of the rest pose.</param>
    /// <param name="missing">Gets the name of a bone that the skeleton lacks, or null.</param>
    /// <returns>The skin, or null if a bone is missing.</returns>
    public static RagdollSkin? TryCreate(SkeletonDefinition definition, Skeleton3D skeleton, in Transform3D bodyFromSkeleton, out string? missing)
    {
        missing = null;
        int count = definition.Bones.Count;
        int[] bones = new int[count];
        int[] parents = new int[count];
        Quaternion[] offsets = new Quaternion[count];
        Quaternion[] rest = new Quaternion[count];
        Dictionary<string, int> indices = new(StringComparer.Ordinal);
        Quaternion turn = bodyFromSkeleton.Basis.GetRotationQuaternion();
        for (int index = 0; index < count; index++)
        {
            SkeletonBone bone = definition.Bones[index];
            if ((bones[index] = skeleton.FindBone(bone.Name)) < 0)
            {
                missing = bone.Name;
                return null;
            }
            indices[bone.Name] = index;
            Quaternion own = bone.RestOrientation.ToGodot().Normalized();
            parents[index] = bone.Parent is { } parent ? indices[parent] : -1;
            rest[index] = parents[index] < 0 ? own : (rest[parents[index]] * own).Normalized();
            Quaternion shown = turn * skeleton.GetBoneGlobalRest(bones[index]).Basis.GetRotationQuaternion();
            offsets[index] = (rest[index].Inverse() * shown).Normalized();
        }
        return new RagdollSkin(skeleton, bones, parents, offsets);
    }

    /// <summary>Takes how far the pose that the bones have now is from that of a ragdoll, for <see cref="Place"/> to blend away. Taken once, the bones go the way of the ragdoll from the
    /// first frame.</summary>
    /// <param name="poses">That of the ragdoll, as for <see cref="Place"/>.</param>
    /// <param name="skeletonFromWorld">The inverse of where the skeleton is.</param>
    /// <param name="isKept">Whether to begin from what <see cref="Keep"/> took, and not from what the skeleton has.</param>
    public void Capture(ReadOnlySpan<BonePose> poses, in Transform3D skeletonFromWorld, bool isKept = false)
    {
        Quaternion skeletonTurn = skeletonFromWorld.Basis.GetRotationQuaternion();
        Span<Placement> falls = stackalloc Placement[_bones.Length];
        Span<Placement> clip = stackalloc Placement[_bones.Length];
        for (int index = 0; index < _bones.Length; index++)
        {
            falls[index] = Find(index, poses[index], skeletonFromWorld, skeletonTurn);
            clip[index] = isKept ? _shown[index] : Placement.Of(_skeleton.GetBoneGlobalPose(_bones[index]));
            Placement from = InParent(falls, index);
            Placement to = InParent(clip, index);
            _apart[index] = new(to.Position - from.Position, (from.Turn.Inverse() * to.Turn).Normalized());
        }
    }

    /// <summary>Takes the pose that the bones have now, for <see cref="Capture"/>.</summary>
    public void Keep()
    {
        for (int index = 0; index < _bones.Length; index++)
        {
            _shown[index] = Placement.Of(_skeleton.GetBoneGlobalPose(_bones[index]));
        }
    }

    /// <summary>Puts the bones back in their rest pose, since a clip has no track for a bone that it does not move.</summary>
    public void Reset()
    {
        foreach (int bone in _bones)
        {
            _skeleton.ResetBonePose(bone);
        }
    }

    /// <summary>Reads where the bones are, as a ragdoll would have them there: the other way round from <see cref="Place"/>.</summary>
    /// <param name="poses">Gets one for each bone.</param>
    /// <param name="bodyFromSkeleton">Where the skeleton is in the body.</param>
    public void Read(Span<BonePose> poses, in Transform3D bodyFromSkeleton)
    {
        Quaternion turn = bodyFromSkeleton.Basis.GetRotationQuaternion();
        for (int index = 0; index < _bones.Length; index++)
        {
            Transform3D pose = _skeleton.GetBoneGlobalPose(_bones[index]);
            Vector3 position = bodyFromSkeleton * pose.Origin;
            Quaternion own = (turn * pose.Basis.GetRotationQuaternion() * _offsets[index].Inverse()).Normalized();
            poses[index] = new(position.ToNumerics(), own.ToNumerics());
        }
    }

    /// <summary>Works out where the bones are shown, each from its parent, for <see cref="Draw"/> and <see cref="FindMove"/>.</summary>
    /// <param name="poses">One for each bone, in world space and in the order of the definition.</param>
    /// <param name="skeletonFromWorld">The inverse of where the skeleton is drawn.</param>
    /// <param name="blend">How much of the poses is shown, from 0 for one that is as far from them as <see cref="Capture"/> found to 1.</param>
    public void Place(ReadOnlySpan<BonePose> poses, in Transform3D skeletonFromWorld, float blend)
    {
        Quaternion skeletonTurn = skeletonFromWorld.Basis.GetRotationQuaternion();
        Span<Placement> falls = stackalloc Placement[_bones.Length];
        for (int index = 0; index < _bones.Length; index++)
        {
            falls[index] = Find(index, poses[index], skeletonFromWorld, skeletonTurn);
            if (blend >= 1)
            {
                _shown[index] = falls[index];
                continue;
            }
            Placement own = InParent(falls, index);
            own = new(own.Position + (_apart[index].Position * (1 - blend)), (own.Turn * Quaternion.Identity.Slerp(_apart[index].Turn, 1 - blend)).Normalized());
            _shown[index] = _parents[index] < 0 ? own : own.From(_shown[_parents[index]]);
        }
    }

    /// <summary>Puts the bones where <see cref="Place"/> found them.</summary>
    public void Draw()
    {
        for (int index = 0; index < _bones.Length; index++)
        {
            _skeleton.SetBoneGlobalPose(_bones[index], _shown[index].ToTransform());
        }
    }

    /// <summary>Finds how far <see cref="Draw"/> would move a bone in the skeleton, which goes along with the nearest bone of the definition above it.</summary>
    public Transform3D FindMove(int bone)
    {
        for (int above = bone; above >= 0; above = _skeleton.GetBoneParent(above))
        {
            if (Array.IndexOf(_bones, above) is >= 0 and int index)
            {
                return _shown[index].ToTransform() * _skeleton.GetBoneGlobalPose(above).AffineInverse();
            }
        }
        return Transform3D.Identity;
    }

    private Placement InParent(ReadOnlySpan<Placement> places, int index) => _parents[index] < 0 ? places[index] : places[index].In(places[_parents[index]]);

    private Placement Find(int index, in BonePose pose, in Transform3D skeletonFromWorld, Quaternion skeletonTurn) =>
        new(skeletonFromWorld * pose.Position.ToGodot(), (skeletonTurn * (pose.Orientation.ToGodot().Normalized() * _offsets[index])).Normalized());

    // Without the scale that a clip may give a bone.
    private readonly record struct Placement(Vector3 Position, Quaternion Turn)
    {
        public static Placement Of(in Transform3D pose) => new(pose.Origin, pose.Basis.GetRotationQuaternion());

        public Placement In(in Placement parent)
        {
            Quaternion back = parent.Turn.Inverse();
            return new(back * (Position - parent.Position), (back * Turn).Normalized());
        }

        public Placement From(in Placement parent) => new(parent.Position + (parent.Turn * Position), (parent.Turn * Turn).Normalized());

        public Transform3D ToTransform() => new(new Basis(Turn), Position);
    }
}
