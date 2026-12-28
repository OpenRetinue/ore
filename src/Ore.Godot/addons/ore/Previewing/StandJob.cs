// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable
namespace Ore.Godot;

/// <summary>Loads all that the scene needs and stands still before its beginning.</summary>
internal sealed class StandJob(ScenePreview preview, PreviewArguments arguments, PlayedScene scene) : PreviewJob(preview, arguments, scene)
{
    // One that stands there already would begin.
    public override void Begin()
    {
        Preview.Cover?.IsShown = true;
        if (!Scene.IsStanding)
        {
            Scene.StandWhenReady();
        }
    }

    public override void Update(double secondsOfFrame)
    {
        if (Scene.IsStanding)
        {
            Preview.Finish();
        }
    }
}
