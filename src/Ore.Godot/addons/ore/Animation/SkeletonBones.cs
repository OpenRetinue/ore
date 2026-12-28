// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using Godot;

namespace Ore.Godot;

internal static class SkeletonBones
{
    /// <summary>Whether a bone hangs on another one, also over some between them.</summary>
    public static bool IsBelow(this Skeleton3D skeleton, int bone, int above)
    {
        for (int parent = skeleton.GetBoneParent(bone); parent >= 0; parent = skeleton.GetBoneParent(parent))
        {
            if (parent == above)
            {
                return true;
            }
        }
        return false;
    }
}
