// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Actors;
using Ore.Simulation.Attributes;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Growth;

internal sealed class GainExperienceOperation(GameAttributes attributes, ListKind<OwnGrowth> state) : Operation<GainExperience, ExperienceGain>
{
    internal static readonly Refusal LearnsNothing = new("they do not learn") { Kind = new("ore:learns-nothing") };

    private readonly GameAttributes _attributes = attributes;
    private readonly ListKind<OwnGrowth> _state = state;
    private readonly Amount _amount = new(attributes);

    protected internal override bool IsOftenRefused => true;

    protected internal override void Describe(in GainExperience request, OperationScope scope)
    {
        CheckedAmount.ThrowIfNegative(request.Amount);
        scope.AddTarget(request.Who);
        scope.SetSource(request.Source);
        scope.AllowChange(request.Who, _state);
    }

    protected internal override Refusal? Check(in GainExperience request, WorldView world) =>
        request.Attribute.Grows is null ? Refusal.Mistake("'{Of}' does not grow with experience", of: request.Attribute.Id)
        : _attributes.Learns(world, request.Who) ? null : LearnsNothing;

    protected internal override ExperienceGain Resolve(in GainExperience request, OperationRolls rolls) => new(request, rolls.World.Get(_amount, request));

    protected internal override ExperienceGain Conclude(in GainExperience request, in ExperienceGain outcome, WorldView world)
    {
        AttributeGrowth growth = request.Attribute.Grows!;
        (double start, double gained) = _attributes.GetExperience(world, request.Who, request.Attribute);
        double whole = growth.GetWhole(start, gained);
        double amount = Math.Min(CheckedAmount.Limit(outcome.Amount), growth.Curve.ExperienceAtLevel[^1] - whole);
        return new(request, amount) { Before = growth.GetLevel(start, gained), After = growth.GetLevel(start, gained + amount) };
    }

    protected internal override void Apply(in GainExperience request, in ExperienceGain outcome, OperationChanges changes)
    {
        if (outcome.Amount == 0)
        {
            return;
        }
        List<OwnGrowth> all = [];
        changes.World.GetList(request.Who, _state, all);
        OwnGrowth.Change(all, request.Attribute.Id, outcome.Amount, static (own, amount) => own with { Experience = own.Experience + amount });
        OwnGrowth[] values = [.. all];
        if (outcome.After > outcome.Before)
        {
            changes.SetList<OwnGrowth>(request.Who, _state, values);
        }
        else
        {
            changes.SetList<OwnGrowth>(request.Who, _state, values, request.Attribute.Id);
        }
    }

    protected internal override void Tell(in GainExperience request, in ExperienceGain outcome, OperationEvents events)
    {
        if (outcome.Amount > 0)
        {
            events.Tell(new ExperienceGained(request.Who, request.Attribute.Id, outcome.Amount, request.Source, request.IsQuiet));
        }
        if (outcome.After > outcome.Before)
        {
            events.Tell(new LevelReached(request.Who, request.Attribute.Id, outcome.Before, outcome.After, request.IsQuiet));
        }
    }

    private sealed class Amount(GameAttributes attributes) : Value<GainExperience>
    {
        private readonly GameAttributes _attributes = attributes;

        protected internal override void Describe(in GainExperience question, QuestionScope scope)
        {
            scope.AddTarget(question.Who);
            scope.SetSource(question.Source);
        }

        protected internal override double GetBase(in GainExperience question, WorldView world) =>
            question.Amount * _attributes.GetRate(world, question.Who, question.Attribute);
    }
}
