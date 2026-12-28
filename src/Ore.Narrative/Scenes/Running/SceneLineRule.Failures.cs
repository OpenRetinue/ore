// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Narrative.Scenes.Planning;
using Ore.Simulation;
using Ore.Simulation.Commands;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;

namespace Ore.Narrative.Scenes.Running;

/// <content>What follows when a step fails or is refused.</content>
internal sealed partial class SceneLineRule
{
    // Those that make something are called when something has gone wrong.
    [IgnoreAllocation]
    private void StepFailed(RuleContext rule, PlannedStep step, Exception error) => ReportFault(rule, step, $"Step {step.Place} has failed: {error}");

    [IgnoreAllocation]
    private void ConditionFailed(RuleContext rule, PlannedStep step, Exception error) => ReportFault(rule, step, $"A condition has failed: {error}");

    // The scene knows what has failed in an earlier round.
    private void ReportFault(RuleContext rule, PlannedStep step, string fault)
    {
        if (step.Round is null)
        {
            rule.ReportError(fault);
        }
        else
        {
            rule.Request(_scenes.TellFailedInRound, new FailedInRound(rule.Owner, Parameters(rule).Run, step.Place, null, fault));
        }
    }

    [IgnoreAllocation]
    private static Refusal WaitsLong(PlannedStep step, float seconds)
    {
        string what = step.Step.UntilMoment is { } moment ? $" for the moment '{moment}'"
            : step.Step.Signal is { } signal ? $" for the signal of '{signal}'"
            : step.Step.Until is { } until ? $" until '{until}'"
            : step.Step.Hold is { } role ? $" to hold '{role}'"
            : "";
        return new($"it has waited {seconds} s{what}, and has no limit");
    }

    [IgnoreAllocation]
    private static Refusal StepHasFailed(Refusal why) => new($"a step has failed: {why.Reason}") { Kind = new("scenes:step-failed") };

    // Also for a walk that others have stopped.
    private void FailToStart(RuleContext rule, Refusal why)
    {
        if (State(rule).IsForAbsent)
        {
            GoOn(rule);
            return;
        }
        if (StepOf(rule)?.Step is { RetryAfter: { } seconds } step && State(rule).Retried < step.Retries)
        {
            SetState(rule, State(rule) with { Retried = State(rule).Retried + 1, Order = null });
            rule.StopTimer(LineTimer.Limit);
            rule.StartTimer(LineTimer.Retry, seconds);
            return;
        }
        Fail(rule, why);
    }

    private void Fail(RuleContext rule, Refusal why)
    {
        why = why.Kind == EndedBySomething.Kind && IsInAnotherScene(rule) ? InAnotherScene : why;
        Report(rule, why);
        if (StepOf(rule)?.Step.IfFails == SceneFailure.End)
        {
            rule.Request(
                _scenes.TellStepsEnded, new StepsEnded(rule.Owner, rule.World.GetAttachedBy(Parameters(rule).Run), StepHasFailed(why)));
            return;
        }
        if (why.Kind == WalkFailure.NoWay.Kind && StepOf(rule) is { Put: not null } step && PutOf(rule, step) is { } put && _scenes.ScopeOf(rule.World, Parameters(rule).Run) is var scope
            && IsHeld(rule, step, scope) && TryStart(rule, step, put, scope, _putGiver) == true)
        {
            TellDone(rule);
            return;
        }
        SetState(rule, State(rule) with { HasFailed = true });
        Advance(rule);
    }

    // Made when somebody has found no way.
    [IgnoreAllocation]
    private static PlannedAction? PutOf(RuleContext rule, PlannedStep step) =>
        ScenePlan.PutOf(step, rule.World.TryGetState(Parameters(rule).Run, out RunState run) ? run.Places : null);

    private void Report(RuleContext rule, Refusal why)
    {
        if (_scenes.PlanOf(rule.World, Parameters(rule).Run) is not { } plan || StepOf(rule) is not { } step)
        {
            return;
        }
        if (step.Round is null)
        {
            LevelScenes.Report(rule, plan, step, why);
        }
        else
        {
            rule.Request(_scenes.TellFailedInRound, new FailedInRound(rule.Owner, Parameters(rule).Run, step.Place, why, null));
        }
    }
}
