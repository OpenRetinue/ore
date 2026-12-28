// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Dialogue;

internal readonly record struct Counted(EntityId World, IReadOnlyDictionary<string, float> Changes);

/// <summary>Keeps what scripts count for themselves.</summary>
internal sealed class CountOperation(ListKind<ScriptCount> counts) : Operation<Counted, Counted>
{
    public ListKind<ScriptCount> Counts { get; } = counts;

    protected override void Describe(in Counted request, OperationScope scope)
    {
        scope.AddTarget(request.World);
        scope.AllowChange(request.World, Counts);
    }

    protected override Counted Resolve(in Counted request, OperationRolls rolls) => request;

    protected override bool CanBeReplaced(in Counted outcome) => false;

    // A talk counts what it has shown and visited, as a list that is made anew for each step that changes it.
    [IgnoreAllocation]
    protected override void Apply(in Counted request, in Counted outcome, OperationChanges changes)
    {
        List<ScriptCount> counts = [];
        changes.World.GetList(outcome.World, Counts, counts);
        foreach ((string name, float count) in outcome.Changes)
        {
            counts.RemoveAll(one => one.Name == name);
            counts.Add(new ScriptCount(name, count));
        }
        changes.SetList<ScriptCount>(outcome.World, Counts, [.. counts]);
    }

    protected override void Tell(in Counted request, in Counted outcome, OperationEvents events) => events.Tell(outcome);
}
