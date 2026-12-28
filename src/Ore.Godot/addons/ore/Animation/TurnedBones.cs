// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Godot;

namespace Ore.Godot;

/// <summary>Remembers the bones that the layers of a skeleton have turned in the last frame, for those who ask outside of the modifier where a bone is drawn. A layer only names its bones.</summary>
internal sealed class TurnedBones(Skeleton3D skeleton)
{
    private readonly List<TurnedBone> _bones = [];

    public void Clear() => _bones.Clear();

    /// <summary>Names a bone that a layer is about to turn. Call it in the modifier before the first layer turns one.</summary>
    /// <param name="bone">The bone.</param>
    /// <param name="stays">See <see cref="TurnedBone.Stays"/>.</param>
    public void Add(int bone, bool stays = false)
    {
        Transform3D pose = skeleton.GetBoneGlobalPose(bone);
        _bones.Add(new() { Bone = bone, Stays = stays, Before = pose, BeforeGaze = pose, Drawn = pose });
    }

    /// <summary>Names all bones that no layer has named, after those.</summary>
    /// <param name="hasStaying">Whether one that is named stays. What it carries goes with it, and is left out.</param>
    public void AddOthers(bool hasStaying)
    {
        for (int bone = 0; bone < skeleton.GetBoneCount(); bone++)
        {
            if (!hasStaying || FindCarrier(bone)?.Stays != true)
            {
                Add(bone);
            }
        }
    }

    /// <summary>Takes the poses that the gaze and the reach begin from.</summary>
    public void KeepBeforeGaze()
    {
        foreach (ref TurnedBone one in CollectionsMarshal.AsSpan(_bones))
        {
            one.BeforeGaze = skeleton.GetBoneGlobalPose(one.Bone);
        }
    }

    /// <summary>Takes the poses that are drawn, after the last layer.</summary>
    public void KeepDrawn()
    {
        foreach (ref TurnedBone one in CollectionsMarshal.AsSpan(_bones))
        {
            one.Drawn = skeleton.GetBoneGlobalPose(one.Bone);
        }
    }

    /// <summary>Finds the turned bone that carries a bone, which can be that bone itself, or null.</summary>
    public TurnedBone? FindCarrier(int bone)
    {
        for (int above = _bones.Count == 0 ? -1 : bone; above >= 0; above = skeleton.GetBoneParent(above))
        {
            foreach (ref readonly TurnedBone one in CollectionsMarshal.AsSpan(_bones))
            {
                if (one.Bone == above)
                {
                    return one;
                }
            }
        }
        return null;
    }
}

/// <summary>A bone that a layer has turned, with its poses of the last frame in the skeleton.</summary>
internal record struct TurnedBone
{
    public int Bone { get; init; }

    /// <summary>Whether it is still where it was drawn when the clip has gone on since, as an arm that holds on to a place, and not moved on with the clip.</summary>
    public bool Stays { get; init; }

    /// <summary>Before any layer has turned a bone.</summary>
    public Transform3D Before { get; init; }

    public Transform3D BeforeGaze { get; set; }

    public Transform3D Drawn { get; set; }
}
