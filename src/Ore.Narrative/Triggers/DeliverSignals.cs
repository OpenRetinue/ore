// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Triggers;

namespace Ore.Narrative.Triggers;

/// <summary>Gives all signals that wait for a thing, in their order.</summary>
/// <param name="World">The world.</param>
/// <param name="Name">The name of the thing.</param>
/// <param name="Thing">The thing, or the default if it never comes again, so that they are dropped.</param>
internal readonly record struct DeliverSignals(EntityId World, DefinitionId Name, EntityId Thing);

/// <param name="Name">The name of the thing.</param>
/// <param name="Signals">Those that waited for it.</param>
internal readonly record struct SignalsDelivered(DefinitionId Name, IReadOnlyList<Signal> Signals);

/// <summary>Takes them out of what waits as it gives them, so that no save has them twice or not at all.</summary>
internal sealed class DeliverSignalsOperation(ListKind<WaitingSignal> kept) : Operation<DeliverSignals, SignalsDelivered>
{
    private readonly ListKind<WaitingSignal> _kept = kept;

    protected override void Describe(in DeliverSignals request, OperationScope scope)
    {
        scope.AddTarget(request.World);
        scope.AllowChange(request.World, _kept);
        if (request.Thing != default)
        {
            scope.AddTarget(request.Thing);
        }
    }

    // Once for each thing that wakes and that something waits for.
    [IgnoreAllocation]
    protected override SignalsDelivered Resolve(in DeliverSignals request, OperationRolls rolls)
    {
        (WorldView world, DefinitionId name, EntityId thing) = (rolls.World, request.Name, request.Thing);
        List<WaitingSignal> waiting = [];
        world.GetList(request.World, _kept, waiting);
        return new(request.Name, [.. waiting.Where(one => one.Thing == name)
            .Select(one => new Signal(thing, one.By is { } sender && world.TryFind(sender, out EntityId by) ? by : default))]);
    }

    protected override bool CanBeReplaced(in SignalsDelivered outcome) => false;

    [IgnoreAllocation]
    protected override void Apply(in DeliverSignals request, in SignalsDelivered outcome, OperationChanges changes)
    {
        DefinitionId name = request.Name;
        List<WaitingSignal> waiting = [];
        changes.World.GetList(request.World, _kept, waiting);
        waiting.RemoveAll(one => one.Thing == name);
        changes.SetList<WaitingSignal>(request.World, _kept, [.. waiting]);
    }

    protected override void Tell(in DeliverSignals request, in SignalsDelivered outcome, OperationEvents events)
    {
        events.Tell(request.World, outcome);
        if (request.Thing == default)
        {
            return;
        }
        for (int index = 0; index < outcome.Signals.Count; index++)
        {
            events.Tell(request.Thing, outcome.Signals[index]);
        }
    }
}
