// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Simulation.Actors;
using Ore.Simulation.Items;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Combat;

/// <summary>Lands a blow: two rounds of questions, how it ends, its amounts, resistance, block, what rules absorb, and then life.
/// </summary>
internal sealed class StrikeOperation(Life life, HarmValues values, BlowSteps steps, Value<Mass>? mass) : Operation<Strike, HarmOutcome>
{
    private readonly Life _life = life;
    private readonly HarmValues _values = values;
    private readonly BlowSteps _steps = steps;
    private readonly Value<Mass>? _mass = mass;
    private readonly AnswersAvoidedValue _answers = new();

    protected internal override bool IsOftenRefused => true;

    protected internal override void Describe(in Strike request, OperationScope scope)
    {
        CheckedAmount.Check(request.Blow);
        scope.AddTarget(request.Target);
        scope.SetSource(request.Source);
        scope.SetMeans(request.Means);
        scope.AllowChange(request.Target, _life);
    }

    protected internal override Refusal? Check(in Strike request, WorldView world) =>
        (world.Has(request.Target, _life) ? _life.CheckThatItLives(world, request.Target) : null)
            ?? Life.CheckThatItIsThere(world, request.Target)
            ?? (world.CanTarget(request.Source, request.Target) ? null : Refusal.NotTargetable)
            ?? (request.HasLeft ? null : _life.CheckThatItCanAct(world, request.Source) ?? CheckWeapon(world, request));

    // It may have been put away in the middle of a swing.
    private static Refusal? CheckWeapon(WorldView world, in Strike request) =>
        world.IsItem(request.Means) && !(world.TryGetWearer(request.Means, out EntityId wearer) && wearer == request.Source)
            ? Refusal.With("the weapon is not in use", kind: ItemRefusals.NotInUse, about: request.Means)
            : null;

    protected internal override HarmOutcome Resolve(in Strike request, OperationRolls rolls)
    {
        HarmContext context = request.Context;
        BlowNumbers dealt = request.HasLeft
            ? request.Blow
            : _values.Release(
                rolls.World, context with { Target = default, IsInHand = false }, request.Blow);
        BlowNumbers numbers = _values.Land(rolls.World, context, dealt).Scale(request.Share);

        BlowResult result = _steps.DrawResult(request, numbers, rolls);
        bool isAnswered = !result.Lands && !context.IsReaction && rolls.World.Get(_answers, new AnswersAvoided(context, result.End)) > 0;
        if (isAnswered)
        {
            result = result with { IsCritical = rolls.Random.Chance(numbers.CriticalChance) };
        }
        result = result with { CriticalFactor = result.IsCritical ? result.CriticalFactor ?? numbers.CriticalFactor : null };
        HarmList<DrawnHarm> drawn = _steps.DrawAmounts(request, numbers, result, rolls);
        HarmList<HarmPart> resisted = _values.Resist(rolls.World, context, drawn);
        HarmOutcome outcome = new()
        {
            Context = context,
            Result = result,
            IsAnswered = isAnswered,
            Parts = result.Lands || isAnswered ? _steps.Mitigate(request, resisted, _values.Kinds, rolls.World) : resisted,
            Push = request.Push,
        };
        return outcome.Hits ? _steps.BlockPart(request, outcome, rolls) : outcome;
    }

    protected internal override bool CanBeReplaced(in HarmOutcome outcome) => outcome.Hits;

    protected internal override HarmOutcome Conclude(in Strike request, in HarmOutcome outcome, WorldView world) =>
        outcome with
        {
            Change = world.Has(request.Target, _life)
                ? _life.WorkOutHarm(world, request.Target, outcome.Left, outcome.LeastLife)
                : default,
            PushVelocity = outcome.Hits ? GetVelocity(world, request.Target, outcome.Push) : default,
        };

    private Vector3 GetVelocity(WorldView world, EntityId target, Vector3 push)
    {
        if (_mass is null || push == Vector3.Zero || world.IsVolume(target))
        {
            return default;
        }
        double mass = world.Get(_mass, new Mass(target));
        return mass > 0 ? push / (float)mass : throw NoMass(target, mass);
    }

    // Text only for the exception that it throws.
    [IgnoreAllocation]
    private static InvalidOperationException NoMass(EntityId target, double mass) => new($"{target} cannot have a mass of {mass} kg.");

    protected internal override void Apply(in Strike request, in HarmOutcome outcome, OperationChanges changes)
    {
        _life.Apply(outcome.Change, request.Source, changes);
        if (outcome.Change.Dies && outcome.Push != Vector3.Zero)
        {
            changes.NoteDeathPush(request.Target, outcome.Push);
        }
    }

    protected internal override void Tell(in Strike request, in HarmOutcome outcome, OperationEvents events)
    {
        events.Tell(new Attacked(outcome));
        if (outcome.Hits)
        {
            events.Tell(new Struck(outcome));
        }
        else if (outcome.IsAnswered)
        {
            events.Tell(new BlowAvoided(outcome));
        }
        Life.Tell(outcome.Change, request.Source, events);
    }

    private sealed class AnswersAvoidedValue : Value<AnswersAvoided>
    {
        // The source also of a shot, whose reactions are not all carried by it.
        protected internal override void Describe(in AnswersAvoided question, QuestionScope scope)
        {
            scope.AddTarget(question.Context.Target);
            scope.SetSource(question.Context.Source);
            scope.SetMeans(question.Context.Means);
        }

        protected internal override double GetBase(in AnswersAvoided question, WorldView world) => 0;
    }
}
