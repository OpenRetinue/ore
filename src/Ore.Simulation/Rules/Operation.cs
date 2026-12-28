// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Rules;

/// <summary>Something that can happen in a world, such as a transfer of gold. Like a <see cref="Rule"/>, one object serves
/// every time, so it has no fields that change.</summary>
[NoAllocation]
public abstract class Operation
{
    private protected Operation()
    {
    }

    /// <summary>Whether it is normal that this is refused, as for a blow whose target has died meanwhile. The log then has it at
    /// a lower level.</summary>
    protected internal virtual bool IsOftenRefused => false;

    internal abstract OperationRequests CreateRequests(string name);
}

/// <summary>
/// A game's own operation. It lands completely before anything else does: it is checked, its outcome is worked out and
/// applied, and then everyone it concerns is told. Changes that only make sense together belong in one operation. An
/// exception in <see cref="Apply"/> or <see cref="Tell"/> stops the step, and the world cannot be used after that. Before
/// them nothing has changed, so an exception is reported and the request is refused.
/// </summary>
/// <typeparam name="TRequest">What is asked for, such as who pays whom, and how much.</typeparam>
/// <typeparam name="TOutcome">What came of it. Whoever asked gets it.</typeparam>
public abstract class Operation<TRequest, TOutcome> : Operation
    where TRequest : struct
    where TOutcome : struct
{
    /// <summary>States who takes part and what may change. It depends on the request alone.</summary>
    protected internal abstract void Describe(in TRequest request, OperationScope scope);

    /// <summary>Refuses the request, or returns null. What it happens to and what it changes exist. After this the rules are
    /// asked, through <see cref="IRefuse{TRequest}"/>.</summary>
    protected internal virtual Refusal? Check(in TRequest request, WorldView world) => null;

    /// <summary>Draws random numbers, and works out what comes of it.</summary>
    protected internal abstract TOutcome Resolve(in TRequest request, OperationRolls rolls);

    /// <summary>Whether rules are asked to replace an outcome. If nothing comes of it, nobody should use up a ward.</summary>
    protected internal virtual bool CanBeReplaced(in TOutcome outcome) => true;

    /// <summary>Derives what follows from the outcome, once rules may have replaced it through <see cref="IReplace{TOutcome}"/>,
    /// such as the life that is left.</summary>
    protected internal virtual TOutcome Conclude(in TRequest request, in TOutcome outcome, WorldView world) => outcome;

    /// <summary>Changes the state, and only what was declared. Nothing that can fail belongs here, so ask it in <see cref="Check"/> or <see cref="Resolve"/>:
    /// half a change cannot be taken back, and an exception leaves the step.</summary>
    protected internal abstract void Apply(in TRequest request, in TOutcome outcome, OperationChanges changes);

    /// <summary>Tells what happened. Whatever was changed has to take part in one of the events. Nothing that can fail belongs here, as in
    /// <see cref="Apply"/>.</summary>
    protected internal abstract void Tell(in TRequest request, in TOutcome outcome, OperationEvents events);

    /// <summary>Tells that a rule has refused the request, and not that <see cref="Check"/> has or that somebody is gone.</summary>
    internal virtual void TellRefusedByRule(in TRequest request, Refusal why, OperationEvents events)
    {
    }

    // Once for each operation, when the game is set up.
    [IgnoreAllocation]
    internal sealed override OperationRequests CreateRequests(string name) =>
        new OperationRequests<TRequest, TOutcome>(name, this);
}
