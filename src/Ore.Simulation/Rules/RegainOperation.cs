// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using Ore.Simulation.Actors;

namespace Ore.Simulation.Rules;

/// <summary>Gives somebody what came back of an amount in one beat. Nobody does it, and no rule is asked: they contribute to the rate.</summary>
internal sealed class RegainOperation : Operation<RegainBeat, LifeChange>
{
    protected internal override bool IsOftenRefused => true;

    protected internal override void Describe(in RegainBeat request, OperationScope scope)
    {
        scope.AddTarget(request.Of);
        scope.AllowChange(request.Of, request.Amount);
    }

    private static readonly Refusal Stopped = new("it does not come back now") { Kind = new("ore:not-regaining") };

    // Whoever heard of an earlier beat may have killed them, sent them away or paused the amount.
    protected internal override Refusal? Check(in RegainBeat request, WorldView world) =>
        request.Amount is Life life ? life.CheckThatItCanBeReached(world, request.Of)
            : Math.Sign(world.GetRegained(request.Of, request.Amount)) != Math.Sign(request.By) ? Stopped
            : null;

    protected internal override LifeChange Resolve(in RegainBeat request, OperationRolls rolls) =>
        request.Amount is Life life ? life.WorkOutHealing(rolls.World, request.Of, request.By) with { Reason = LifeChangeReason.Regaining } : default;

    protected internal override void Apply(in RegainBeat request, in LifeChange outcome, OperationChanges changes)
    {
        if (request.Amount is Life life)
        {
            life.Apply(outcome, source: default, changes);
        }
        else
        {
            changes.Change(request.Of, request.Amount, request.By);
        }
    }

    // AmountChanged is told by itself.
    protected internal override void Tell(in RegainBeat request, in LifeChange outcome, OperationEvents events)
    {
        if (request.Amount is Life)
        {
            Life.Tell(outcome, source: default, events);
        }
    }
}
