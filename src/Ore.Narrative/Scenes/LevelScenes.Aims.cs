// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Diagnostics.CodeAnalysis;
using Ore.Narrative.Scenes.Planning;
using Ore.Narrative.Scenes.Running;
using Ore.Simulation;
using Ore.Simulation.Facts;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Narrative.Scenes;

/// <content>At what the people of a scene look, and to what they reach.</content>
public sealed partial class LevelScenes
{
    /// <summary>Gives at what the scene that holds somebody has them look now, and returns false if it has nothing for them, or if that is gone.</summary>
    /// <param name="world">The world.</param>
    /// <param name="who">Who looks.</param>
    /// <param name="at">At what.</param>
    /// <param name="gaze">How, as the step says.</param>
    [NoAllocation]
    public bool TryGetGaze(WorldView world, EntityId who, out CameraPlace at, [NotNullWhen(true)] out StepGaze? gaze)
    {
        gaze = TryFindAim(world, who, SceneChannel.Gaze, ReachHand.Both, out at)?.Gaze;
        return gaze is not null;
    }

    /// <summary>Gives to what the scene that holds somebody has a hand of theirs reach now, and returns false if it has nothing for that hand, or if that is gone.</summary>
    /// <param name="world">The world.</param>
    /// <param name="who">Who reaches.</param>
    /// <param name="hand">Which hand, the right or the left one.</param>
    /// <param name="at">To what.</param>
    /// <param name="reach">How, as the step says.</param>
    [NoAllocation]
    public bool TryGetReach(WorldView world, EntityId who, ReachHand hand, out CameraPlace at, [NotNullWhen(true)] out StepReach? reach)
    {
        reach = TryFindAim(world, who, SceneChannel.Reach, hand, out at)?.ReachFor;
        return reach is not null;
    }

    // Gives the step that counts for them, or null.
    [NoAllocation]
    private SceneStep? TryFindAim(WorldView world, EntityId who, SceneChannel channel, ReachHand hand, out CameraPlace at)
    {
        ArgumentNullException.ThrowIfNull(world);
        at = default;
        ReadOnlySpan<HeldClaim> claims = world.GetClaims(who, Holds);
        EntityId run = claims.IsEmpty ? default : claims[0].Rule;
        if (PlanOf(world, run) is not { } plan)
        {
            return null;
        }
        List<ShownStep> shown = SceneLists.Of(world).Shown;
        world.GetList(run, ShownSteps, shown);
        for (int index = shown.Count - 1; index >= 0; index--)
        {
            PlannedStep planned = plan.Showing[shown[index].Number];
            if (planned.Channel != channel || planned.Step.Aim is not { } aim || planned.Step.ReachFor?.Uses(hand) == false || !IsAmong(world, run, aim.Who, who))
            {
                continue;
            }
            if (planned.View is { } view && (aim.Seconds is not { } seconds || world.Tick - shown[index].Since < seconds * world.TicksPerSecond))
            {
                FactScope scope = RentScopeOf(world, run, planned.NamesInView);
                at = FindPlace(scope, view.At, shown[index].At);
                scope.Return();
            }
            return at.IsNowhere ? null : planned.Step;
        }
        return null;
    }

    [NoAllocation]
    private bool IsAmong(WorldView world, EntityId run, IReadOnlyList<string> roles, EntityId who)
    {
        for (int index = 0; index < roles.Count; index++)
        {
            if (FindInScene(world, run, roles[index]) == who)
            {
                return true;
            }
        }
        return false;
    }
}
