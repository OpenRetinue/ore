// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


#nullable enable

using Ore.Presentation.Bodies;

namespace Ore.Godot;

/// <summary>The clips of one action and when each is shown.</summary>
internal sealed class ActionPlan(BodyClip main, BodyClip? recover, BodyClip? enter, BodyClip? hold, ActionPhases phases)
{
    public (BodyClip Clip, float At, float Rate) At(float elapsed)
    {
        ActionMoment now = phases.At(elapsed);
        return now.Part switch
        {
            ActionPart.Enter => (enter!, now.Seconds, now.Rate),
            // It repeats by itself.
            ActionPart.Hold => (hold!, 0, now.Rate),
            ActionPart.Recover => (recover!, now.Seconds, now.Rate),
            _ => (main, now.Seconds, now.Rate),
        };
    }
}
