// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Actors;

/// <summary>Heals an actor that is up or down.</summary>
internal sealed class HealOperation(Life life) : Operation<Heal, HealOutcome>
{
    private readonly Life _life = life;
    private readonly HealAmount _amount = new();

    protected internal override bool IsOftenRefused => true;

    protected internal override void Describe(in Heal request, OperationScope scope)
    {
        CheckedAmount.ThrowIfNegative(request.Amount);
        scope.AddTarget(request.Target);
        scope.SetSource(request.Source);
        scope.SetMeans(request.Means);
        scope.AllowChange(request.Target, _life);
    }

    protected internal override Refusal? Check(in Heal request, WorldView world) =>
        _life.CheckThatItCanBeReached(world, request.Target);

    protected internal override HealOutcome Resolve(in Heal request, OperationRolls rolls) =>
        new(request, Ask(rolls.World, request));

    public double Ask(WorldView world, in Heal request) => world.Get(_amount, request);

    protected internal override HealOutcome Conclude(in Heal request, in HealOutcome outcome, WorldView world)
    {
        double amount = CheckedAmount.Limit(outcome.Amount);
        return new HealOutcome(request, amount) { Change = _life.WorkOutHealing(world, request.Target, amount) };
    }

    protected internal override void Apply(in Heal request, in HealOutcome outcome, OperationChanges changes) =>
        _life.Apply(outcome.Change, request.Source, changes);

    protected internal override void Tell(in Heal request, in HealOutcome outcome, OperationEvents events)
    {
        events.Tell(new Healed(outcome));
        Life.Tell(outcome.Change, request.Source, events);
    }

    private sealed class HealAmount : Value<Heal>
    {
        protected internal override void Describe(in Heal question, QuestionScope scope)
        {
            scope.AddTarget(question.Target);
            scope.SetSource(question.Source);
            scope.SetMeans(question.Means);
        }

        protected internal override double GetBase(in Heal question, WorldView world) => question.Amount;
    }
}
