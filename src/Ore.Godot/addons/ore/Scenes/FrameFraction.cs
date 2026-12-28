// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using System;
using Godot;
using Ore.Presentation.Scenes;
using Ore.Simulation;

namespace Ore.Godot;

/// <summary>How far a frame is on its way from the step before the last to the last one. While the world stands still that of Godot runs on, and this one stays at the end. Keep one where
/// you ask it in each frame, such as for <see cref="ScenesView.FindShots"/>.</summary>
public record struct FrameFraction
{
    private long _tick;
    private float _fraction;

    /// <summary>Gives it for this frame, from 0 to 1.</summary>
    public float Follow(WorldView world)
    {
        float now = (float)Engine.GetPhysicsInterpolationFraction();
        _fraction = world.Tick == _tick ? Math.Max(_fraction, now) : now;
        _tick = world.Tick;
        return _fraction;
    }
}
