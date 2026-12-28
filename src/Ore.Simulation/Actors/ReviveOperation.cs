// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;

namespace Ore.Simulation.Actors;

/// <summary>Brings a dead actor back.</summary>
internal sealed class ReviveOperation(Life life) : Operation<Revive, LifeChange>
{
    private readonly Life _life = life;

    protected internal override void Describe(in Revive request, OperationScope scope)
    {
        if (!double.IsFinite(request.Life) || request.Life <= 0)
        {
            Throw.OutOfRange(nameof(request), request.Life, "Whoever comes back needs life.");
        }
        scope.AddTarget(request.Target);
        scope.SetSource(request.Source);
        scope.AllowChange(request.Target, _life);
    }

    protected internal override Refusal? Check(in Revive request, WorldView world) =>
        _life.CheckThatItCanComeBack(world, request.Target);

    protected internal override LifeChange Resolve(in Revive request, OperationRolls rolls) => default;

    protected internal override LifeChange Conclude(in Revive request, in LifeChange outcome, WorldView world) =>
        _life.WorkOutReviving(world, request.Target, request.Life);

    protected internal override void Apply(in Revive request, in LifeChange outcome, OperationChanges changes) =>
        _life.Apply(outcome, request.Source, changes);

    protected internal override void Tell(in Revive request, in LifeChange outcome, OperationEvents events) =>
        Life.Tell(outcome, request.Source, events);
}
