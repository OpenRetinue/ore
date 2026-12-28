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
using Ore.Simulation.Ragdolls;

namespace Ore.Godot;

/// <summary>Makes the <see cref="SkeletonDefinition"/> of a model from its bones, to be written to the folder of the skeletons and tuned by hand:
/// the capsules are fitted to the distances between the bones, and the limits and the shares of mass come from a <see cref="BoneTemplate"/> for each
/// kind of bone.</summary>
public static class SkeletonWriter
{
    /// <summary>The height of the body that the radii of the templates are for.</summary>
    public const float ReferenceHeightMeters = 1.8f;

    private const float TwistOfSpine = 0.25f;

    /// <summary>The bones of a person on the rig that the Unreal mannequin made usual, with the proportions of an adult.</summary>
    public static IReadOnlyList<BoneTemplate> Humanoid { get; } =
    [
        new("pelvis", null, "spine_01", 0.13f, 0.14f, 0, 0),
        new("spine_01", "pelvis", "spine_02", 0.12f, 0.08f, 0.35f, TwistOfSpine),
        new("spine_02", "spine_01", "spine_03", 0.13f, 0.08f, 0.35f, TwistOfSpine),
        new("spine_03", "spine_02", "neck_01", 0.14f, 0.12f, 0.35f, TwistOfSpine),
        new("neck_01", "spine_03", "Head", 0.05f, 0.02f, 0.5f, 0.4f),
        new("Head", "neck_01", null, 0.1f, 0.06f, 0.6f, 0.6f, 0.1f),
        new("upperarm_l", "spine_03", "lowerarm_l", 0.045f, 0.03f, 1.8f, 1, 0),
        new("lowerarm_l", "upperarm_l", "hand_l", 0.04f, 0.02f, 0.3f, 0, BendsTowards: Vector3.ModelFront, BendRadians: 2.3f),
        new("hand_l", "lowerarm_l", "middle_01_l", 0.035f, 0.01f, 0.9f, 0.3f),
        new("upperarm_r", "spine_03", "lowerarm_r", 0.045f, 0.03f, 1.8f, 1, 0),
        new("lowerarm_r", "upperarm_r", "hand_r", 0.04f, 0.02f, 0.3f, 0, BendsTowards: Vector3.ModelFront, BendRadians: 2.3f),
        new("hand_r", "lowerarm_r", "middle_01_r", 0.035f, 0.01f, 0.9f, 0.3f),
        new("thigh_l", "pelvis", "calf_l", 0.08f, 0.1f, 1.5f, 0.6f),
        new("calf_l", "thigh_l", "foot_l", 0.06f, 0.05f, 0.1f, 0, BendsTowards: Vector3.ModelRear, BendRadians: 2.3f),
        new("foot_l", "calf_l", "ball_l", 0.045f, 0.02f, 0.7f, 0.2f),
        new("thigh_r", "pelvis", "calf_r", 0.08f, 0.1f, 1.5f, 0.6f),
        new("calf_r", "thigh_r", "foot_r", 0.06f, 0.05f, 0.1f, 0, BendsTowards: Vector3.ModelRear, BendRadians: 2.3f),
        new("foot_r", "calf_r", "ball_r", 0.045f, 0.02f, 0.7f, 0.2f),
    ];

    /// <summary>Makes the definition of the model of a body, as <see cref="BodyModel"/> draws it: scaled to the height of the body, at its feet.</summary>
    /// <param name="id">The id of the definition.</param>
    /// <param name="model">The scene of the model, which is in the tree and has a skeleton.</param>
    /// <param name="heightMeters">The height of the body.</param>
    /// <param name="massKilograms">The mass of the body.</param>
    /// <param name="template">The bones, or <see cref="Humanoid"/>.</param>
    /// <exception cref="ArgumentException">The model has no skeleton, or lacks a bone of the template.</exception>
    public static SkeletonDefinition Make(DefinitionId id, Node3D model, float heightMeters, float massKilograms, IReadOnlyList<BoneTemplate>? template = null)
    {
        ArgumentNullException.ThrowIfNull(model);
        Skeleton3D skeleton = model.FindFirst<Skeleton3D>()
            ?? throw new ArgumentException("The model has no skeleton.", nameof(model));
        float scale = heightMeters / ModelMeasures.Measure(model).Height;
        Transform3D bodyFromSkeleton = new Transform3D(Basis.FromScale(Vector3.One * scale), Vector3.Zero) * (model.GlobalTransform.AffineInverse() * skeleton.GlobalTransform);
        return Make(id, skeleton, bodyFromSkeleton, heightMeters, massKilograms, template);
    }

    /// <summary>Makes the definition of a model.</summary>
    /// <param name="id">The id of the definition.</param>
    /// <param name="skeleton">The skeleton of the model, in its rest pose.</param>
    /// <param name="bodyFromSkeleton">Where the skeleton is in the body, which is where the model is drawn: with its scale to the height of the body, at the
    /// feet.</param>
    /// <param name="heightMeters">The height of the body, for the sizes of the capsules.</param>
    /// <param name="massKilograms">The mass of the body.</param>
    /// <param name="template">The bones, or <see cref="Humanoid"/>.</param>
    /// <exception cref="ArgumentException">A bone of the template is not in the skeleton.</exception>
    public static SkeletonDefinition Make(DefinitionId id, Skeleton3D skeleton, in Transform3D bodyFromSkeleton, float heightMeters, float massKilograms, IReadOnlyList<BoneTemplate>? template = null)
    {
        ArgumentNullException.ThrowIfNull(skeleton);
        template ??= Humanoid;
        float scale = heightMeters / ReferenceHeightMeters;
        Quaternion turn = bodyFromSkeleton.Basis.GetRotationQuaternion();
        Dictionary<string, int> indices = [];
        Vector3[] origins = new Vector3[template.Count];
        Quaternion[] frames = new Quaternion[template.Count];
        for (int index = 0; index < template.Count; index++)
        {
            int bone = skeleton.FindBone(template[index].Name);
            if (bone < 0)
            {
                throw new ArgumentException($"The skeleton has no bone '{template[index].Name}'.", nameof(template));
            }
            indices[template[index].Name] = index;
            Transform3D rest = skeleton.GetBoneGlobalRest(bone);
            (origins[index], frames[index]) = (bodyFromSkeleton * rest.Origin, turn * rest.Basis.GetRotationQuaternion());
        }
        List<SkeletonBone> bones = [];
        for (int index = 0; index < template.Count; index++)
        {
            BoneTemplate bone = template[index];
            float length = bone.LengthMeters * scale;
            if (bone.Tip is not null)
            {
                int tip = skeleton.FindBone(bone.Tip);
                if (tip < 0)
                {
                    throw new ArgumentException($"The skeleton has no bone '{bone.Tip}'.", nameof(template));
                }
                Vector3 toTip = (bodyFromSkeleton * skeleton.GetBoneGlobalRest(tip).Origin) - origins[index];
                length = toTip.Length();
                frames[index] = Aim(frames[index], toTip);
            }
            int parent = bone.Parent is null ? -1 : indices[bone.Parent];
            Vector3 from = parent < 0 ? origins[index] : origins[index] - origins[parent];
            Quaternion within = parent < 0 ? frames[index] : frames[parent].Inverse() * frames[index];
            Vector3 position = parent < 0 ? from : frames[parent].Inverse() * from;
            (Vector3 bendAxis, float bent) = bone.BendsTowards is { } way && parent >= 0 ? FindBend(bone.Name, frames[parent], frames[index], way) : default;
            bones.Add(new SkeletonBone
            {
                Name = bone.Name,
                Parent = bone.Parent,
                RadiusMeters = bone.RadiusMeters * scale,
                LengthMeters = length,
                RestPosition = position.ToNumerics(),
                RestOrientation = within.ToNumerics(),
                MassShare = bone.MassShare,
                SwingRadians = bone.SwingRadians,
                TwistLeastRadians = -bone.TwistRadians,
                TwistMostRadians = bone.TwistRadians,
                BendAxis = bendAxis == default ? null : bendAxis.ToNumerics(),
                BendLeastRadians = bendAxis == default ? 0 : MathF.Min(0, -bent),
                BendMostRadians = bendAxis == default ? 0 : MathF.Max(0, bone.BendRadians - bent),
            });
        }
        return new SkeletonDefinition { Id = id, MassKilograms = massKilograms, Bones = bones };
    }

    /// <summary>Writes definitions as the file of a folder of skeletons, a bone to a line.</summary>
    public static string ToJson(IEnumerable<SkeletonDefinition> definitions)
    {
        ArgumentNullException.ThrowIfNull(definitions);
        StringBuilder text = new("[\n");
        foreach (SkeletonDefinition definition in definitions)
        {
            text.Append(CultureInfo.InvariantCulture, $"  {{\n    \"id\": \"{definition.Id.Value}\",\n    \"massKilograms\": {Number(definition.MassKilograms)},\n    \"bones\": [\n");
            text.AppendJoin(",\n", definition.Bones.Select(Write));
            text.Append("\n    ]\n  },\n");
        }
        if (text.Length > 2)
        {
            text.Length -= 2;
            text.Append('\n');
        }
        return text.Append("]\n").ToString();
    }

    // The frame of a bone is turned the shortest way that points its Y axis at the tip, which keeps the twist that the model gave it.
    private static Quaternion Aim(Quaternion frame, Vector3 toTip)
    {
        Vector3 axis = frame * Vector3.Up;
        Vector3 direction = toTip.Normalized();
        Vector3 about = axis.Cross(direction);
        if (about.LengthSquared() < 1e-10f)
        {
            return axis.Dot(direction) < 0 ? frame * new Quaternion(Vector3.Right, MathF.PI) : frame;
        }
        return new Quaternion(about.Normalized(), axis.AngleTo(direction)) * frame;
    }

    // The axis in the frame of the bone, and how far the bone is bent about it in the rest pose, since few rigs rest with straight limbs.
    private static (Vector3 Axis, float Bent) FindBend(string name, Quaternion parent, Quaternion bone, Vector3 way)
    {
        Vector3 along = bone * Vector3.Up;
        Vector3 across = along.Cross(way.Normalized());
        if (across.LengthSquared() < 0.01f)
        {
            throw new ArgumentException($"The bone '{name}' lies along the way that it bends.", nameof(way));
        }
        Vector3 axis = across.Normalized();
        return (bone.Inverse() * axis, (parent * Vector3.Up).Slide(axis).SignedAngleTo(along, axis));
    }

    private static string Write(SkeletonBone bone) => string.Create(CultureInfo.InvariantCulture,
        $"      {{ \"name\": \"{bone.Name}\", {(bone.Parent is null ? "" : $"\"parent\": \"{bone.Parent}\", ")}\"radiusMeters\": {Number(bone.RadiusMeters)}, \"lengthMeters\": {Number(bone.LengthMeters)}, "
        + $"\"restPosition\": [{Number(bone.RestPosition.X)}, {Number(bone.RestPosition.Y)}, {Number(bone.RestPosition.Z)}], "
        + $"\"restOrientation\": [{Number(bone.RestOrientation.X)}, {Number(bone.RestOrientation.Y)}, {Number(bone.RestOrientation.Z)}, {Number(bone.RestOrientation.W)}], "
        + $"\"massShare\": {Number(bone.MassShare)}, \"swingRadians\": {Number(bone.SwingRadians)}, {WriteLimits(bone)} }}");

    private static string WriteLimits(SkeletonBone bone) => bone.BendAxis is { } axis
        ? $"\"bendAxis\": [{Number(axis.X)}, {Number(axis.Y)}, {Number(axis.Z)}], \"bendLeastRadians\": {Number(bone.BendLeastRadians)}, \"bendMostRadians\": {Number(bone.BendMostRadians)}"
        : $"\"twistLeastRadians\": {Number(bone.TwistLeastRadians)}, \"twistMostRadians\": {Number(bone.TwistMostRadians)}";

    private static string Number(float value) => (MathF.Round(value, 4) + 0f).ToString("0.####", CultureInfo.InvariantCulture);
}
