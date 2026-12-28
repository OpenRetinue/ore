// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;

namespace Ore.Simulation.Actors;

/// <summary>Sets the life of an actor that is up or down.</summary>
internal sealed class SetLifeOperation(Life life) : Operation<SetLife, LifeChange>
{
    private readonly Life _life = life;

    protected internal override void Describe(in SetLife request, OperationScope scope)
    {
        if (!double.IsFinite(request.Amount))
        {
            Throw.OutOfRange(nameof(request), request.Amount, "Life is a finite number.");
        }
        scope.AddTarget(request.Target);
        scope.SetSource(request.Source);
        scope.AllowChange(request.Target, _life);
    }

    protected internal override Refusal? Check(in SetLife request, WorldView world) =>
        _life.CheckThatItLives(world, request.Target) ?? _life.CheckThatItStands(world, request.Target, request.Amount);

    protected internal override LifeChange Resolve(in SetLife request, OperationRolls rolls) => default;

    protected internal override LifeChange Conclude(in SetLife request, in LifeChange outcome, WorldView world) =>
        _life.WorkOutSetting(world, request.Target, request.Amount, request.Wakes);

    protected internal override void Apply(in SetLife request, in LifeChange outcome, OperationChanges changes) =>
        _life.Apply(outcome, request.Source, changes);

    protected internal override void Tell(in SetLife request, in LifeChange outcome, OperationEvents events) =>
        Life.Tell(outcome, request.Source, events);
}
