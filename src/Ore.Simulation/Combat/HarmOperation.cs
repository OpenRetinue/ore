// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Actors;
using Ore.Simulation.Rules;

namespace Ore.Simulation.Combat;

/// <summary>Harms an actor: what is contributed at the landing, then resistance, then what rules absorb, then life.</summary>
internal sealed class HarmOperation(Life life, HarmValues values) : Operation<Harm, HarmOutcome>
{
    private readonly Life _life = life;
    private readonly HarmValues _values = values;

    protected internal override bool IsOftenRefused => true;

    protected internal override void Describe(in Harm request, OperationScope scope)
    {
        CheckedAmount.Check(request.Parts);
        scope.AddTarget(request.Target);
        scope.SetSource(request.Source);
        scope.SetMeans(request.Means);
        scope.AllowChange(request.Target, _life);
    }

    protected internal override Refusal? Check(in Harm request, WorldView world) =>
        _life.CheckThatItCanBeReached(world, request.Target);

    protected internal override HarmOutcome Resolve(in Harm request, OperationRolls rolls)
    {
        HarmContext context = request.Context;
        HarmList<HarmRange> parts = request.IsPassedOn ? request.Parts : _values.Land(rolls.World, context, request.Parts);
        HarmList<DrawnHarm> drawn = BlowSteps.Draw(parts, factor: 1, rolls.Random);
        return new HarmOutcome { Context = context, Parts = _values.Resist(rolls.World, context, drawn) };
    }

    protected internal override HarmOutcome Conclude(in Harm request, in HarmOutcome outcome, WorldView world) =>
        outcome with { Change = _life.WorkOutHarm(world, request.Target, outcome.Left, outcome.LeastLife) };

    protected internal override void Apply(in Harm request, in HarmOutcome outcome, OperationChanges changes) =>
        _life.Apply(outcome.Change, request.Source, changes);

    protected internal override void Tell(in Harm request, in HarmOutcome outcome, OperationEvents events)
    {
        events.Tell(new Harmed(outcome));
        Life.Tell(outcome.Change, request.Source, events);
    }

    internal override void TellRefusedByRule(in Harm request, Refusal why, OperationEvents events) =>
        events.Tell(new HarmRefused(request.Context, why));
}
