// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Narrative.Triggers;

/// <summary>Lets a signal wait until its thing is awake.</summary>
/// <param name="World">The world.</param>
/// <param name="Signal">The signal. Without the name of a thing it is refused.</param>
internal readonly record struct KeepSignal(EntityId World, WaitingSignal Signal);

internal sealed class KeepSignalOperation(ListKind<WaitingSignal> kept) : Operation<KeepSignal, KeepSignal>
{
    private static readonly Refusal HasNoName = new("a signal waits only for somebody with a name") { Kind = new("narrative:no-name"), IsMistake = true };

    private readonly ListKind<WaitingSignal> _kept = kept;

    protected override void Describe(in KeepSignal request, OperationScope scope)
    {
        scope.AddTarget(request.World);
        scope.AllowChange(request.World, _kept);
    }

    protected override Refusal? Check(in KeepSignal request, WorldView world) => request.Signal.Thing == default ? HasNoName : null;

    protected override KeepSignal Resolve(in KeepSignal request, OperationRolls rolls) => request;

    protected override bool CanBeReplaced(in KeepSignal outcome) => false;

    // For a thing far away, and not in each step.
    [IgnoreAllocation]
    protected override void Apply(in KeepSignal request, in KeepSignal outcome, OperationChanges changes)
    {
        List<WaitingSignal> waiting = [];
        changes.World.GetList(outcome.World, _kept, waiting);
        changes.SetList<WaitingSignal>(outcome.World, _kept, [.. waiting, outcome.Signal]);
    }

    protected override void Tell(in KeepSignal request, in KeepSignal outcome, OperationEvents events) => events.Tell(outcome.World, outcome);
}
