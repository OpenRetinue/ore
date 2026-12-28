// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Narrative.Scenes.Planning;
using Ore.Narrative.Scenes.Running;
using Ore.Simulation;
using Ore.Simulation.Facts;
using Ore.Simulation.State;

namespace Ore.Narrative.Scenes;

/// <content>The lamps that scenes have in the world.</content>
public sealed partial class LevelScenes
{
    /// <summary>Whether a scene of the content has a lamp.</summary>
    /// <param name="castingShadows">Whether only one that casts shadows counts.</param>
    public bool HasLamps(bool castingShadows) =>
        _plans.Value.Values.Any(plan => plan.Showing.Any(step => step.Step.Lamp is { } lamp && (lamp.CastsShadows || !castingShadows)));

    /// <summary>Finds the lamps of all scenes at work. Of those of one scene with one name the last is what counts now, and before it are those from which it still goes there.</summary>
    /// <param name="world">The world.</param>
    /// <param name="found">Gets them in place of what it has.</param>
    public void FindLamps(WorldView world, List<SceneLamp> found)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(found);
        FindShown(world, SceneChannel.Lamp, found, static (all, run, step, at, shown) => all.Add(new(run, step.Lamp!, at, shown.Since)));
    }

    // Adds what each step of a channel shows, in all scenes at work and in the order in which they began, with the place that it names.
    private void FindShown<T>(WorldView world, SceneChannel channel, List<T> found, Action<List<T>, EntityId, SceneStep, CameraPlace, ShownStep> add)
    {
        found.Clear();
        using RentedList<EntityId> runs = new();
        using RentedList<ShownStep> shown = new();
        world.FindRules<RunScene>(runs.List);
        foreach (EntityId run in runs.List)
        {
            if (PlanOf(world, run) is not { } plan)
            {
                continue;
            }
            world.GetList(run, ShownSteps, shown.List);
            foreach (ShownStep one in shown.List)
            {
                PlannedStep planned = plan.Showing[one.Number];
                if (planned.Channel == channel)
                {
                    FactScope scope = RentScopeOf(world, run, planned.NamesInView);
                    add(found, run, planned.Step, FindPlace(scope, planned.View?.At, one.At), one);
                    scope.Return();
                }
            }
        }
    }
}
