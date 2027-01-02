// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Runtime.InteropServices;
using Ore.Narrative.Scenes.Planning;
using Ore.Simulation;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Narrative.Scenes.Running;

/// <summary>A step begins that changes only what is seen.</summary>
/// <param name="Run">The scene at work.</param>
/// <param name="Number">The number of the step among <see cref="ScenePlan.Showing"/>.</param>
internal readonly record struct ShowStep(EntityId Run, int Number);

/// <summary>A step that a scene at work shows. In each channel the last counts, and those before it from which it is still on its way: where that began follows from them, also after a load. A gaze counts until the next one of the same person, and a reach until that of the same hand.</summary>
/// <param name="Number">As <see cref="ShowStep.Number"/>.</param>
/// <param name="Since">The tick in which it began.</param>
/// <param name="At">What it shows, if that place was found then.</param>
/// <param name="From">From where, if that place was found then.</param>
/// <param name="Began">The tick in which the sound or the script of a step with one began, and otherwise that of the step.</param>
internal readonly record struct ShownStep(int Number, long Since, Vector3? At, Vector3? From, long Began);

/// <summary>A scene that goes on after the load of a save at a waypoint shows what it showed.</summary>
internal readonly record struct ShowAgain(EntityId Run, ShownStep[] Shown);

[NoAllocation]
internal sealed class ShowAgainOperation(ListKind<ShownStep> shown) : PlainOperation<ShowAgain>
{
    private readonly ListKind<ShownStep> _shown = shown;

    protected override void Describe(in ShowAgain request, OperationScope scope)
    {
        scope.AddTarget(request.Run);
        scope.AllowChange(request.Run, _shown);
    }

    protected override void Apply(in ShowAgain request, in ShowAgain outcome, OperationChanges changes) => changes.SetList<ShownStep>(outcome.Run, _shown, outcome.Shown);
}

internal sealed class ShowStepOperation(LevelScenes scenes) : PlainOperation<ShowStep>
{
    private readonly LevelScenes _scenes = scenes;

    protected override void Describe(in ShowStep request, OperationScope scope)
    {
        scope.AddTarget(request.Run);
        scope.AllowChange(request.Run, _scenes.ShownSteps);
    }

    protected override void Apply(in ShowStep request, in ShowStep outcome, OperationChanges changes)
    {
        WorldView world = changes.World;
        if (_scenes.PlanOf(world, outcome.Run) is not { } plan)
        {
            return;
        }
        List<ShownStep> shown = SceneLists.Of(world).Shown;
        world.GetList(outcome.Run, _scenes.ShownSteps, shown);
        PlannedStep next = plan.Showing[outcome.Number];
        // Whoever has arrived is where their step says, wherever they came from.
        long began = next.Step.Script is null ? FindBegin(world, plan, shown, next) : ForgetSteps(world, plan, shown, next);
        bool isCovered = next.Step.SecondsOfWay is not > 0 || next.Step.Flight?.Start is not null || (next.Step.Audio is { Sound: not null } && began == world.Tick);
        for (int index = shown.Count - 1; index >= 0; index--)
        {
            PlannedStep before = plan.Showing[shown[index].Number];
            // A script is told of the steps before, also after a load.
            if (next.Step.Script is not null || !next.Replaces(before))
            {
                continue;
            }
            if (isCovered || HasEachLevelLater(world, plan, shown, index))
            {
                shown.RemoveAt(index);
                continue;
            }
            // A level covers only its own kinds of sounds.
            isCovered = before.Step.AudioLevel is null && IsOver(world, before, shown[index]);
        }
        shown.Add(_scenes.FindShown(world, outcome.Run, next) with { Began = began });
        changes.SetList<ShownStep>(outcome.Run, _scenes.ShownSteps, CollectionsMarshal.AsSpan(shown));
    }

    private static bool IsOver(WorldView world, PlannedStep step, ShownStep shown) =>
        step.Step.SecondsOfWay is not { } seconds || world.Tick - shown.Since >= seconds * world.TicksPerSecond;

    // Whether each kind of sounds of a level has come to the level of a later step.
    private static bool HasEachLevelLater(WorldView world, ScenePlan plan, List<ShownStep> shown, int index)
    {
        if (plan.Showing[shown[index].Number].Step.AudioLevel is not { } level)
        {
            return false;
        }
        for (int kind = 0; kind < level.Of.Count; kind++)
        {
            if (!HasLevelLater(world, plan, shown, index, level.Of[kind]))
            {
                return false;
            }
        }
        return true;
    }

    private static bool HasLevelLater(WorldView world, ScenePlan plan, List<ShownStep> shown, int index, string kind)
    {
        for (int later = index + 1; later < shown.Count; later++)
        {
            PlannedStep step = plan.Showing[shown[later].Number];
            for (int its = 0; its < step.Step.AudioLevel?.Of.Count; its++)
            {
                if (step.Step.AudioLevel.Of[its] == kind && IsOver(world, step, shown[later]))
                {
                    return true;
                }
            }
        }
        return false;
    }

    // Forgets the steps of a script that is over, or else the oldest beyond those that are kept, and gives when the script began.
    private static long ForgetSteps(WorldView world, ScenePlan plan, List<ShownStep> shown, PlannedStep next)
    {
        long? began = null;
        int left = 0;
        for (int index = shown.Count - 1; index >= 0; index--)
        {
            if (!next.Replaces(plan.Showing[shown[index].Number]))
            {
                continue;
            }
            if (began is null)
            {
                StepScript last = plan.Showing[shown[index].Number].Step.Script!;
                bool isOver = last.Weight == 0 && world.Tick - shown[index].Since >= last.Seconds * world.TicksPerSecond;
                (began, left) = isOver ? (world.Tick, 0) : (shown[index].Began, StepScript.MostStepsKept - 1);
            }
            if (--left < 0)
            {
                shown.RemoveAt(index);
            }
        }
        return began ?? world.Tick;
    }

    // When the sound of a step began, or now for one that begins with it and for any other step.
    private static long FindBegin(WorldView world, ScenePlan plan, List<ShownStep> shown, PlannedStep next)
    {
        for (int index = shown.Count - 1; index >= 0 && next.Step.Audio is { } audio; index--)
        {
            if (plan.Showing[shown[index].Number] is not { Step.Audio: { } before } step || !next.Replaces(step))
            {
                continue;
            }
            if (before.Sound is not null)
            {
                return audio.Sound is null || audio.GoesOnFrom(before) ? shown[index].Began : world.Tick;
            }
            if (world.Tick - shown[index].Since >= before.Seconds * world.TicksPerSecond)
            {
                break;
            }
        }
        return world.Tick;
    }
}
