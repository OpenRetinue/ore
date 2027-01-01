// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Godot;
using Ore.Content;
using Ore.Physics.Ragdolls;
using Ore.Simulation.Ragdolls;

namespace Ore.Godot;

/// <summary>Makes the <see cref="ClipPoses"/> of a body from its model and its clips, to be written to the folder of the poses. Make them again when a clip, the model or
/// the skeleton changes.</summary>
public static class PoseWriter
{
    // A scale of the bones themselves is not known to a ragdoll.
    private const float MostOffScale = 0.01f;

    /// <summary>Reads the poses of clips as the model of a body shows them.</summary>
    /// <param name="skeleton">The bones that the body falls with, made from the same model at the same height.</param>
    /// <param name="model">The model, which is in the tree.</param>
    /// <param name="clips">The names of the clips.</param>
    /// <param name="stands">The clip of standing, which is one of them.</param>
    /// <param name="lies">The clip of falling, in whose last pose whoever is down lies, which is one of them, or null.</param>
    /// <param name="posesPerSecond">How many poses are read for a second.</param>
    /// <exception cref="ArgumentException">The model lacks a bone of the skeleton or a clip, a clip scales a bone, or the clip of standing is not among them.</exception>
    public static ClipPoses Make(SkeletonDefinition skeleton, BodyModel model, IEnumerable<string> clips, string stands, string? lies = null, float posesPerSecond = 30)
    {
        ArgumentNullException.ThrowIfNull(skeleton);
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(clips);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(posesPerSecond);
        Skeleton3D drawn = model.Skeleton ?? throw new ArgumentException("The model is not in the tree.", nameof(model));
        Transform3D bodyFromSkeleton = model.GlobalTransform.AffineInverse() * drawn.GlobalTransform;
        RagdollSkin skin = RagdollSkin.TryCreate(skeleton, drawn, bodyFromSkeleton, out string? missing)
            ?? throw new ArgumentException($"The model has no bone '{missing}'.", nameof(model));
        int[] parents = FindParents(skeleton);
        SortedDictionary<string, string> texts = new(StringComparer.Ordinal);
        foreach (string clip in clips.Distinct())
        {
            Animation animation = model.FindClip(clip) ?? throw new ArgumentException($"The model has no clip '{clip}'.", nameof(clips));
            texts[clip] = ClipPoses.ToText(Read(clip, animation, drawn, skin, bodyFromSkeleton, parents, posesPerSecond), parents.Length);
        }
        drawn.ResetBonePoses();
        if (!texts.ContainsKey(stands))
        {
            throw new ArgumentException($"The clip of standing, '{stands}', is not among the clips.", nameof(stands));
        }
        return new ClipPoses { Id = skeleton.Id, Skeleton = new(skeleton), PosesPerSecond = posesPerSecond, Stands = stands, Lies = lies, Clips = texts };
    }

    /// <summary>Writes the poses as a file of the folder of the poses, a clip to a line.</summary>
    public static string ToJson(IEnumerable<ClipPoses> definitions)
    {
        ArgumentNullException.ThrowIfNull(definitions);
        StringBuilder text = new("[");
        string next = "\n";
        foreach (ClipPoses poses in definitions)
        {
            text.Append(CultureInfo.InvariantCulture, $"{next}  {{\n    \"id\": \"{poses.Id.Value}\",\n    \"skeleton\": \"{poses.Skeleton.Id.Value}\",\n    \"posesPerSecond\": {poses.PosesPerSecond},\n");
            text.Append(CultureInfo.InvariantCulture, $"    \"stands\": \"{poses.Stands}\",\n");
            if (poses.Lies is { } lies)
            {
                text.Append(CultureInfo.InvariantCulture, $"    \"lies\": \"{lies}\",\n");
            }
            text.Append("    \"clips\": {\n");
            text.AppendJoin(",\n", poses.Clips.Select(static clip => $"      \"{clip.Key}\": \"{clip.Value}\""));
            text.Append("\n    }\n  }");
            next = ",\n";
        }
        return text.Append("\n]\n").ToString();
    }

    // As the player of the clips does it: a bone without a track is in its rest pose, and the places are scaled to the model.
    private static BonePose[] Read(string clip, Animation animation, Skeleton3D drawn, RagdollSkin skin, in Transform3D bodyFromSkeleton, int[] parents, float posesPerSecond)
    {
        int count = Math.Max(1, (int)MathF.Ceiling((float)animation.Length * posesPerSecond - 0.01f)) + 1;
        BonePose[] poses = new BonePose[count * parents.Length];
        BonePose[] world = new BonePose[parents.Length];
        for (int pose = 0; pose < count; pose++)
        {
            double at = Math.Min(pose / posesPerSecond, animation.Length);
            drawn.ResetBonePoses();
            for (int track = 0; track < animation.GetTrackCount(); track++)
            {
                using NodePath path = animation.TrackGetPath(track);
                int bone = drawn.FindBone(path.GetConcatenatedSubNames());
                if (bone < 0 || !animation.TrackIsEnabled(track))
                {
                    continue;
                }
                switch (animation.TrackGetType(track))
                {
                    case Animation.TrackType.Position3D:
                        drawn.SetBonePosePosition(bone, animation.PositionTrackInterpolate(track, at) * drawn.MotionScale);
                        break;
                    case Animation.TrackType.Rotation3D:
                        drawn.SetBonePoseRotation(bone, animation.RotationTrackInterpolate(track, at));
                        break;
                    case Animation.TrackType.Scale3D when (animation.ScaleTrackInterpolate(track, at) - Vector3.One).Length() > MostOffScale:
                        throw new ArgumentException($"The clip '{clip}' scales the bone '{drawn.GetBoneName(bone)}'.", nameof(clip));
                }
            }
            skin.Read(world, bodyFromSkeleton);
            for (int bone = 0; bone < parents.Length; bone++)
            {
                poses[(pose * parents.Length) + bone] = parents[bone] < 0
                    ? world[bone]
                    : new(default, System.Numerics.Quaternion.Normalize(System.Numerics.Quaternion.Conjugate(world[parents[bone]].Orientation) * world[bone].Orientation));
            }
        }
        return poses;
    }

    private static int[] FindParents(SkeletonDefinition skeleton)
    {
        List<string> names = [.. skeleton.Bones.Select(static bone => bone.Name)];
        return [.. skeleton.Bones.Select(bone => bone.Parent is null ? -1 : names.IndexOf(bone.Parent))];
    }
}
