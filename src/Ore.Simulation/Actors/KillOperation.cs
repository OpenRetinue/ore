// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;

namespace Ore.Simulation.Actors;

/// <summary>Kills an actor that is up or down.</summary>
internal sealed class KillOperation(Life life) : Operation<Kill, LifeChange>
{
    private readonly Life _life = life;

    protected internal override bool IsOftenRefused => true;

    protected internal override void Describe(in Kill request, OperationScope scope)
    {
        scope.AddTarget(request.Target);
        scope.SetSource(request.Source);
        scope.AllowChange(request.Target, _life);
    }

    protected internal override Refusal? Check(in Kill request, WorldView world) =>
        _life.CheckThatItLives(world, request.Target);

    protected internal override LifeChange Resolve(in Kill request, OperationRolls rolls) => default;

    protected internal override LifeChange Conclude(in Kill request, in LifeChange outcome, WorldView world) =>
        _life.WorkOutKilling(world, request.Target);

    protected internal override void Apply(in Kill request, in LifeChange outcome, OperationChanges changes) =>
        _life.Apply(outcome, request.Source, changes);

    protected internal override void Tell(in Kill request, in LifeChange outcome, OperationEvents events) =>
        Life.Tell(outcome, request.Source, events);
}
