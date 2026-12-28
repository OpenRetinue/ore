// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Narrative.Scenes;
using Ore.Presentation.Bodies;
using Ore.Simulation;
using Ore.Simulation.State;

namespace Ore.Presentation.Scenes;

/// <summary>Lets the people of a scene look where its <see cref="SceneStep.Gaze"/> says. Give it as the first source, so that a scene decides over all others.</summary>
/// <param name="scenes">The scenes of the game.</param>
public sealed class SceneGaze(LevelScenes scenes) : IGazeSource
{
    /// <inheritdoc />
    public GazeTarget? Find(WorldView world, EntityId who)
    {
        ArgumentNullException.ThrowIfNull(world);
        return scenes.TryGetGaze(world, who, out CameraPlace at, out StepGaze? gaze) && SceneTargets.Find(world, at, out SecondTarget? second) is { } target ? new GazeTarget(target) { Chest = gaze.Chest, Second = second } : null;
    }
}
