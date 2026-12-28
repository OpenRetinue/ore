// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Narrative.Scenes.Planning;
using Ore.Narrative.Scenes.Running;
using Ore.Simulation;
using Ore.Simulation.Facts;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Narrative.Scenes;

/// <content>The scripts of a game that scenes have on their people.</content>
public sealed partial class LevelScenes
{
    /// <summary>What the scenes of the content tell scripts, one for each step, so that a game can check the names and the parameters as it starts.</summary>
    public IReadOnlyCollection<StepScript> Scripts => [.. _plans.Value.Values.SelectMany(static plan => plan.Showing).Select(static step => step.Step.Script).OfType<StepScript>()];

    /// <summary>Finds what the scenes at work have told scripts, as long as they hold those on whom these are. The steps of one script stand in the order in which they began, and of each it gives
    /// at most the last <see cref="StepScript.MostStepsKept"/>.</summary>
    /// <param name="world">The world.</param>
    /// <param name="found">Gets them in place of what it has.</param>
    public void FindScripts(WorldView world, List<SceneScript> found)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(found);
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
                if (plan.Showing[one.Number].Step.Script is { } script && FindInScene(world, run, script.Who) is var who && world.Exists(who)
                    && world.GetClaims(who, Holds) is [{ Rule: var holder }, ..] && holder == run)
                {
                    found.Add(new(run, who, script, one.Number, one.Since, one.Began));
                }
            }
        }
    }

    /// <summary>Finds one of the places of a script as it is now, which is nowhere if it is gone or the step does not name it.</summary>
    /// <param name="world">The world.</param>
    /// <param name="script">The step that names it.</param>
    /// <param name="place">Its name there.</param>
    public CameraPlace FindPlace(WorldView world, in SceneScript script, string place)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (PlanOf(world, script.Scene) is not { } plan)
        {
            return default;
        }
        PlannedStep planned = plan.Showing[script.Step];
        for (int index = 0; index < planned.Places.Count; index++)
        {
            PlannedPlace one = planned.Places[index];
            if (one.Name == place)
            {
                string? kept = one.Kept is not null && world.TryGetState(script.Scene, out RunState state) ? state.Places : null;
                FactScope scope = RentScopeOf(world, script.Scene, planned.NamesInView);
                CameraPlace found = FindPlace(scope, one.Place, one.Kept is null ? null : FindPoint(scope, one.Place, one.Kept, kept));
                scope.Return();
                return found;
            }
        }
        return default;
    }
}
