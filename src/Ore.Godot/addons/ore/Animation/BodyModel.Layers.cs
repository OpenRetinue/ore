// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using Godot;

namespace Ore.Godot;

public sealed partial class BodyModel
{
    private BoneLayers? _layers;
    private TurnedBones? _turned;
    private bool _wasUnseen = true;

    // What turns bones after the clips. It is made only for a body that needs it.
    private void FollowLayers(bool wasPut)
    {
        FollowBlendOut(wasPut);
        // Nobody sees the head or a hand of a body that is so small.
        if (_isStopped || _tree!.IsAtHalfRate)
        {
            _wasUnseen = true;
            EndStrafe();
            EndGaze();
            EndReach();
        }
        else
        {
            FollowStrafe();
            FollowGaze();
            FollowReach();
            _wasUnseen = false;
        }
        if (_layers is { IsEmpty: true })
        {
            _layers.QueueFree();
            _layers = null;
        }
    }

    /// <summary>Gives the modifier after which a script of the game runs, or null while the bones are limp or nobody sees what it does. After the first call there is room for one until <see cref="EndScript"/>.</summary>
    internal Node? FindScriptPlace()
    {
        if (!IsBuilt || IsRagdoll || _isStopped || _tree!.IsAtHalfRate)
        {
            return null;
        }
        BoneLayers layers = TakeLayers();
        layers.BeginScript();
        return layers;
    }

    internal void EndScript() => _layers?.EndScript();

    private BoneLayers TakeLayers()
    {
        if (_layers is null)
        {
            _turned ??= new TurnedBones(_skeleton!);
            _turned.Clear();
            _layers = new BoneLayers { Name = "Layers", Turned = _turned };
            _skeleton!.AddChild(_layers);
        }
        return _layers;
    }

    // Where a bone is drawn now, with the turns of the last frame over the clip as it is now.
    private Transform3D PoseOf(int bone)
    {
        Transform3D pose = PoseOfClip(bone);
        return FindCarrier(bone) is { } carrier ? carrier.Drawn * (carrier.Stays ? PoseOfClip(carrier.Bone) : carrier.Before).AffineInverse() * pose : pose;
    }

    // What the gaze and the reach begin from.
    private Transform3D PoseBeforeGaze(int bone)
    {
        Transform3D pose = PoseOfClip(bone);
        return FindCarrier(bone) is { } carrier ? carrier.BeforeGaze * carrier.Before.AffineInverse() * pose : pose;
    }

    // On the way out of a clip or a ragdoll it is still partly the last pose.
    private Transform3D PoseOfClip(int bone) =>
        _layers?.BlendOut is { } blendOut ? blendOut.FindGlobalPose(bone) : _limp?.FindGlobalPose(bone) ?? _skeleton!.GetBoneGlobalPose(bone);

    private TurnedBone? FindCarrier(int bone) => _layers is null ? null : _turned!.FindCarrier(bone);
}
