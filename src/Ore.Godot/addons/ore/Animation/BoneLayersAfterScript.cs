// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using Godot;

namespace Ore.Godot;

/// <summary>Turns the gaze and the reach of a <see cref="BoneLayers"/> after a script of the game, so that eyes and hands go on from what that gives.</summary>
internal sealed partial class BoneLayersAfterScript(BoneLayers layers) : SkeletonModifier3D
{
    public override void _ProcessModificationWithDelta(double delta)
    {
        // One that is freed still runs in that frame.
        if (layers.AfterScript == this)
        {
            layers.TurnToTargets((float)delta);
        }
    }
}
