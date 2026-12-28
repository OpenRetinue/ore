// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using Godot;

namespace Ore.Godot;

/// <summary>An animation tree that can advance in every second frame only, by the time of both. Half of all such trees do so in each frame.</summary>
internal sealed partial class HalfRateTree : AnimationTree
{
    private static int _made;

    private readonly ulong _turn = (ulong)(_made++ & 1);
    private double _due;

    public HalfRateTree()
    {
        CallbackModeProcess = AnimationCallbackModeProcess.Manual;
    }

    public bool IsAtHalfRate { get; set; }

    public override void _Process(double delta)
    {
        _due += delta;
        if (IsAtHalfRate && (Engine.GetProcessFrames() & 1) != _turn)
        {
            return;
        }
        Advance(_due);
        _due = 0;
    }
}
