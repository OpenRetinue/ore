// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Rules;

/// <summary>An operation whose outcome is its request: nothing is drawn or worked out, and no rule replaces it. It tells the request as the event,
/// unless <see cref="Tell"/> is overridden.</summary>
/// <typeparam name="TRequest">What is asked for, and what is told.</typeparam>
public abstract class PlainOperation<TRequest> : Operation<TRequest, TRequest>
    where TRequest : struct
{
    /// <inheritdoc/>
    protected internal sealed override TRequest Resolve(in TRequest request, OperationRolls rolls) => request;

    /// <inheritdoc/>
    protected internal sealed override bool CanBeReplaced(in TRequest outcome) => false;

    /// <inheritdoc/>
    protected internal override void Tell(in TRequest request, in TRequest outcome, OperationEvents events) => events.Tell(outcome);
}
