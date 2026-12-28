// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using System;
using Godot;

namespace Ore.Godot;

/// <summary>Finds and measures the parts of a model.</summary>
internal static class ModelMeasures
{
    // In metres. A bone whose rest is higher than this over the ground is not the root.
    private const float LeastHipsHeight = 0.05f;

    /// <summary>Finds the first node of a kind below another, or null.</summary>
    public static T? FindFirst<T>(this Node root)
        where T : Node
    {
        foreach (Node child in root.GetChildren())
        {
            if ((child as T ?? child.FindFirst<T>()) is { } found)
            {
                return found;
            }
        }
        return null;
    }

    /// <summary>How much longer the legs of a model are than those of the skeleton that its clips were made for.</summary>
    public static float MeasureMotionScale(Skeleton3D model, Skeleton3D clips)
    {
        // The hips are the first bone over the ground, since a parent comes before its children.
        for (int bone = 0; bone < clips.GetBoneCount(); bone++)
        {
            float height = clips.GetBoneGlobalRest(bone).Origin.Y;
            if (height > LeastHipsHeight)
            {
                return model.FindBone(clips.GetBoneName(bone)) is >= 0 and int own && model.GetBoneGlobalRest(own).Origin.Y is > 0 and float legs ? legs / height : 1;
            }
        }
        return 1;
    }

    /// <summary>Measures from the bottom of the lowest mesh to the top of the highest, and along the way that the model faces, where it is not moved or turned.</summary>
    public static (float Height, float Length) Measure(Node3D model)
    {
        Transform3D toModel = model.GlobalTransform.AffineInverse();
        float low = float.PositiveInfinity, high = float.NegativeInfinity, back = float.PositiveInfinity, front = float.NegativeInfinity;
        foreach (Node found in model.FindChildren("*", nameof(MeshInstance3D), true, false))
        {
            MeshInstance3D mesh = (MeshInstance3D)found;
            Aabb box = toModel * mesh.GlobalTransform * mesh.GetAabb();
            low = MathF.Min(low, box.Position.Y);
            high = MathF.Max(high, box.End.Y);
            back = MathF.Min(back, box.Position.Z);
            front = MathF.Max(front, box.End.Z);
        }
        return (high > low ? high - low : 1, MathF.Max(0, front - back));
    }
}
