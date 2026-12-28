// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using Godot;

namespace Ore.Godot;

/// <summary>Lets a skeleton turn some bones after its clips. It is there only while one of its layers turns something, and it is one for all, so that their order does not follow from which began first.</summary>
internal sealed partial class BoneLayers : SkeletonModifier3D
{
    /// <summary>Gets the bones that the layers turn in each frame.</summary>
    public TurnedBones? Turned { get; init; }

    public PoseBlendOut? BlendOut { get; set; }

    public BodyStrafe? Strafe { get; set; }

    public BodyGaze? Gaze { get; set; }

    public BodyReach? Reach { get; set; }

    /// <summary>Gets what turns the gaze and the reach after a script of the game, or null if there is none and this does it itself.</summary>
    public BoneLayersAfterScript? AfterScript { get; private set; }

    public bool IsEmpty => BlendOut is null && Strafe is null && Gaze is null && Reach is null && AfterScript is null;

    /// <summary>Makes room for a script of the game, whose modifier goes next to this one.</summary>
    public void BeginScript()
    {
        if (AfterScript is null)
        {
            AfterScript = new BoneLayersAfterScript(this) { Name = "LayersAfterScript" };
            AddSibling(AfterScript);
        }
    }

    public void EndScript()
    {
        AfterScript?.QueueFree();
        AfterScript = null;
    }

    public override void _ProcessModificationWithDelta(double delta)
    {
        BlendOut?.Step((float)delta);
        Turned!.Clear();
        Strafe?.AddTo(Turned);
        Gaze?.AddTo(Turned);
        Reach?.AddTo(Turned);
        if (AfterScript is not null)
        {
            // Nobody knows which bones a script turns.
            Turned.AddOthers(hasStaying: Reach is not null);
        }
        Strafe?.Turn((float)delta);
        if (AfterScript is null)
        {
            TurnToTargets((float)delta);
        }
    }

    /// <summary>Turns the gaze and the reach, and takes what is drawn.</summary>
    public void TurnToTargets(float seconds)
    {
        if (Strafe is not null || AfterScript is not null)
        {
            Turned!.KeepBeforeGaze();
        }
        // A chest that turns takes the shoulders along.
        Gaze?.Turn(seconds);
        Reach?.Turn(seconds);
        Turned!.KeepDrawn();
    }
}
