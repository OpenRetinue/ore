// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using Godot;

namespace Ore.Godot;

/// <summary>Lays limp bones over what the clips give a skeleton. It is there only while they show something, since a skeleton with a modifier is worked out in each frame.</summary>
internal sealed partial class LimpLayer(LimpBones bones) : SkeletonModifier3D
{
    public static LimpLayer AddTo(Skeleton3D skeleton, LimpBones bones)
    {
        LimpLayer layer = new(bones) { Name = "Limp" };
        skeleton.AddChild(layer);
        // Modifiers run in the order of the children, and a gaze turns what this one gives.
        skeleton.MoveChild(layer, 0);
        return layer;
    }

    public override void _ProcessModificationWithDelta(double delta)
    {
        // One that is freed still runs in that frame.
        if (bones.IsLayer(this))
        {
            bones.DrawOver((float)delta);
        }
    }
}
