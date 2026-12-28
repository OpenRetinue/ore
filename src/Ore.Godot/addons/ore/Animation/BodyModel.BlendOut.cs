// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using System;

namespace Ore.Godot;

public sealed partial class BodyModel
{
    private PoseBlendOut? _blendOut;

    // From the pose that is shown now, over whatever the tree shows from now on.
    private void BeginBlendOut(float seconds)
    {
        if (seconds <= 0 || _isStopped || _isNew || !IsSeen)
        {
            return;
        }
        _blendOut ??= new PoseBlendOut(_skeleton!);
        _blendOut.Begin(seconds);
        TakeLayers().BlendOut = _blendOut;
    }

    // The clip that begins on the way out is there at once, and the pose that is shown blends out over it. If the clip faded in too, whatever was before it would show between the two.
    private bool PassBlendOut(float fade, bool isStance)
    {
        if (_layers?.BlendOut is not { IsOver: false } running)
        {
            return false;
        }
        running.Begin(isStance ? MathF.Max(fade, running.SecondsLeft) : MathF.Min(fade, BodyTree.LongestFade));
        return true;
    }

    private void FollowBlendOut(bool wasPut)
    {
        if (_layers?.BlendOut is not { } running)
        {
            return;
        }
        if (running.IsOver || _isStopped || wasPut)
        {
            EndBlendOut();
        }
        else if (IsWalking)
        {
            running.Hurry(BodyTree.LongestFade);
        }
    }

    // A ragdoll goes on from the pose that is shown.
    private void LeaveBlendOut()
    {
        _layers?.BlendOut?.Show();
        EndBlendOut();
    }

    private void EndBlendOut()
    {
        if (_layers?.BlendOut is { } running)
        {
            running.End();
            _layers.BlendOut = null;
        }
    }
}
