// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Narrative.Scenes;
using Ore.Presentation.Bodies;
using Ore.Simulation;
using Ore.Simulation.State;

namespace Ore.Presentation.Scenes;

/// <summary>Lets the people of a scene hold their hands where its <see cref="SceneStep.ReachFor"/> says. Give it as the first source, so that a scene decides over all others.</summary>
/// <param name="scenes">The scenes of the game.</param>
public sealed class SceneReach(LevelScenes scenes) : IReachSource
{
    /// <inheritdoc />
    public ReachTarget? Find(WorldView world, EntityId who, BodySide hand)
    {
        ArgumentNullException.ThrowIfNull(world);
        return scenes.TryGetReach(world, who, hand == BodySide.Left ? ReachHand.Left : ReachHand.Right, out CameraPlace at, out StepReach? reach) && SceneTargets.Find(world, at, out SecondTarget? second) is { } target
            ? new ReachTarget(target) { Distance = reach.Distance, TurnsPalm = reach.TurnsPalm, Second = second } : null;
    }
}
