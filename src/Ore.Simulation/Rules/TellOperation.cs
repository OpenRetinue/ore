// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <summary>Changes nothing and tells an event, so that the rules of somebody else hear of it.</summary>
/// <param name="getTarget">Finds whom the event happens to.</param>
/// <param name="getOther">Finds whom it happens to as well, or null if it is one alone. The event is refused if either does not exist.</param>
/// <param name="getSource">Finds who does it, or null if nobody does. They may be gone.</param>
public sealed class TellOperation<TEvent>(Func<TEvent, EntityId> getTarget, Func<TEvent, EntityId>? getOther = null, Func<TEvent, EntityId>? getSource = null)
    : Operation<TEvent, TEvent>
    where TEvent : struct
{
    private readonly Func<TEvent, EntityId> _getTarget = getTarget ?? throw new ArgumentNullException(nameof(getTarget));
    private readonly Func<TEvent, EntityId>? _getOther = getOther;
    private readonly Func<TEvent, EntityId>? _getSource = getSource;

    /// <inheritdoc/>
    protected internal override void Describe(in TEvent request, OperationScope scope)
    {
        scope.AddTarget(_getTarget(request));
        if (_getOther is not null)
        {
            scope.AddTarget(_getOther(request));
        }

        if (_getSource is not null)
        {
            scope.SetSource(_getSource(request));
        }
    }

    /// <inheritdoc/>
    protected internal override TEvent Resolve(in TEvent request, OperationRolls rolls) => request;

    /// <inheritdoc/>
    protected internal override bool CanBeReplaced(in TEvent outcome) => false;

    /// <inheritdoc/>
    protected internal override void Apply(in TEvent request, in TEvent outcome, OperationChanges changes)
    {
    }

    /// <inheritdoc/>
    protected internal override void Tell(in TEvent request, in TEvent outcome, OperationEvents events) => events.Tell(outcome);
}
