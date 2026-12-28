// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using Ore.Presentation.Bodies;

namespace Ore.Godot;

public sealed partial class BodyModel
{
    // How much of the cycle was over at the last look, or null if the feet were not going then.
    private float? _cycle;

    /// <summary>Counts how often a foot has come down since the last call, by the clip of the gait that is shown most.</summary>
    internal int TakeSteps()
    {
        if (_clips is null || _tree is null || !_tree.IsActive || !IsWalking || Mode != BodyMode.Moving || IsRagdoll)
        {
            _cycle = null;
            return 0;
        }
        float? before = _cycle;
        float now = _tree.Cycle;
        _cycle = now;
        (ClipSpeed clip, float seconds) = _clips.Ways[(int)(_way?.Side ?? GaitSide.Forward)] ?? _clips.Going[Pace.Share < 0.5f ? Pace.Slower : Pace.Faster];
        return before is not { } last ? 0
            : Pace.CyclesPerSecond < 0 ? clip.CountSteps(seconds, now, last)
            : clip.CountSteps(seconds, last, now);
    }
}
