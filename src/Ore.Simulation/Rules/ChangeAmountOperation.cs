// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Actors;

namespace Ore.Simulation.Rules;

internal sealed class ChangeAmountOperation : Operation<ChangeAmount, double>
{
    private readonly Change _change = new();

    protected internal override void Describe(in ChangeAmount request, OperationScope scope)
    {
        scope.AddTarget(request.Who);
        scope.SetSource(request.Source);
        scope.SetMeans(request.Means);
        scope.AllowChange(request.Who, request.Amount);
    }

    protected internal override Refusal? Check(in ChangeAmount request, WorldView world) =>
        request.Amount is Life ? Refusal.Mistake("life is healed or harmed")
            : !world.Has(request.Who, request.Amount) ? Refusal.Mistake("they have no '{Subject}'", subject: request.Amount)
            : null;

    protected internal override double Resolve(in ChangeAmount request, OperationRolls rolls) => Ask(rolls.World, request);

    public double Ask(WorldView world, in ChangeAmount request) => world.Get(_change, request);

    protected internal override void Apply(in ChangeAmount request, in double outcome, OperationChanges changes) =>
        changes.Change(request.Who, request.Amount, outcome);

    // AmountChanged is told by itself.
    protected internal override void Tell(in ChangeAmount request, in double outcome, OperationEvents events)
    {
    }

    private sealed class Change : Value<ChangeAmount>
    {
        protected internal override void Describe(in ChangeAmount question, QuestionScope scope)
        {
            scope.AddTarget(question.Who);
            scope.SetSource(question.Source);
            scope.SetMeans(question.Means);
        }

        protected internal override double GetBase(in ChangeAmount question, WorldView world) => question.By;
    }
}
