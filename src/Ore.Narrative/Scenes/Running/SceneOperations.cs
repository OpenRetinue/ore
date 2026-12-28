// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Narrative.Scenes.Running;

internal sealed class SkipOperation(LevelScenes scenes) : Operation<SkipScene, SkipScene>
{
    private static readonly Refusal NotOn = new("that scene is not on") { Kind = new("scenes:not-on") };
    private static readonly Refusal CannotSkip = new("that scene cannot be skipped") { Kind = new("scenes:cannot-skip") };

    private readonly LevelScenes _scenes = scenes;

    protected override bool IsOftenRefused => true;

    protected override void Describe(in SkipScene request, OperationScope scope)
    {
        scope.AddTarget(request.World);
    }

    protected override Refusal? Check(in SkipScene request, WorldView world) =>
        !LevelScenes.IsOn(world, request.Scene) ? NotOn
            : !_scenes.CanBeSkipped(world, request.Scene) ? CannotSkip
            : null;

    protected override SkipScene Resolve(in SkipScene request, OperationRolls rolls) => request;

    protected override bool CanBeReplaced(in SkipScene outcome) => false;

    protected override void Apply(in SkipScene request, in SkipScene outcome, OperationChanges changes)
    {
    }

    protected override void Tell(in SkipScene request, in SkipScene outcome, OperationEvents events) => events.Tell(outcome);
}

/// <summary>Keeps how often each scene has happened, also of those that the content does not have for a while.</summary>
[NoAllocation]
internal sealed class CountSceneOperation(ListKind<SceneCount> counts) : Operation<CountScene, CountScene>
{
    private readonly ListKind<SceneCount> _counts = counts;

    protected override void Describe(in CountScene request, OperationScope scope)
    {
        scope.AddTarget(request.World);
        scope.AllowChange(request.World, _counts);
    }

    protected override CountScene Resolve(in CountScene request, OperationRolls rolls) => request;

    protected override bool CanBeReplaced(in CountScene outcome) => false;

    protected override void Apply(in CountScene request, in CountScene outcome, OperationChanges changes)
    {
        List<SceneCount> counts = SceneLists.Of(changes.World).Counts;
        changes.World.GetList(outcome.World, _counts, counts);
        int before = 0;
        for (int index = counts.Count - 1; index >= 0; index--)
        {
            if (LevelScenes.IsCountOf(counts[index], outcome.Scene))
            {
                before = counts[index].Times;
                counts.RemoveAt(index);
            }
        }
        counts.Add(new SceneCount(outcome.Scene.Value, before + 1));
        changes.SetList<SceneCount>(outcome.World, _counts, System.Runtime.InteropServices.CollectionsMarshal.AsSpan(counts));
    }

    protected override void Tell(in CountScene request, in CountScene outcome, OperationEvents events) => events.Tell(outcome);
}

/// <summary>Keeps whom a <see cref="SceneStage"/> has made and sent off.</summary>
[NoAllocation]
internal sealed class SetStageEntriesOperation(ListKind<StageEntry> entries) : Operation<SetStageEntries, SetStageEntries>
{
    private readonly ListKind<StageEntry> _entries = entries;

    protected override void Describe(in SetStageEntries request, OperationScope scope)
    {
        scope.AddTarget(request.Stage);
        scope.AllowChange(request.Stage, _entries);
    }

    protected override SetStageEntries Resolve(in SetStageEntries request, OperationRolls rolls) => request;

    protected override bool CanBeReplaced(in SetStageEntries outcome) => false;

    protected override void Apply(in SetStageEntries request, in SetStageEntries outcome, OperationChanges changes) =>
        changes.SetList<StageEntry>(outcome.Stage, _entries, outcome.Entries);

    protected override void Tell(in SetStageEntries request, in SetStageEntries outcome, OperationEvents events) => events.Tell(outcome);
}
