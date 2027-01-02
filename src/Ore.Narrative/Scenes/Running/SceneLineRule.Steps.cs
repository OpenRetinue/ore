// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Narrative.Scenes.Planning;
using Ore.Simulation;
using Ore.Simulation.Commands;
using Ore.Simulation.Facts;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Narrative.Scenes.Running;

/// <content>Begins each kind of step.</content>
internal sealed partial class SceneLineRule
{
    // A parameter object, until rule parameters are structs.
    [IgnoreAllocation]
    private static SceneLine NewLine(RuleContext rule, string line) => new(Parameters(rule).Run, rule.Id, line, State(rule).Heard ?? State(rule).Signals);

    // Made when something has gone wrong.
    [IgnoreAllocation]
    private static InvalidOperationException NothingBegins(PlannedStep step) => new($"Nothing begins a step of the kind {step.Kind}.");

    private void Begin(RuleContext rule, bool isPutOff = false)
    {
        if (_scenes.PlanOf(rule.World, Parameters(rule).Run) is not { } plan)
        {
            return;
        }
        if (rule.RequestsLeft < RequestsToKeep && !isPutOff)
        {
            rule.StartTimer(LineTimer.Begin, 1f / rule.World.TicksPerSecond);
            return;
        }
        IReadOnlyList<PlannedStep> line = plan.GetLine(Parameters(rule).Line);
        LineState state = State(rule);
        while (state.Index < line.Count && line[state.Index] is { Kind: StepKind.Branch or StepKind.Jump } turn)
        {
            state = state with { Index = turn.Kind == StepKind.Branch && Holds(rule, turn) ? state.Index + 1 : turn.Target };
        }
        SetState(rule, state with { Since = rule.Tick });
        if (state.Index >= line.Count)
        {
            if (state.HasFailed)
            {
                rule.Fail(LastStepFailed);
            }
            else
            {
                rule.End();
            }
        }
        else
        {
            Begin(rule, plan, line[state.Index], isPutOff);
        }
    }

    private void Begin(RuleContext rule, ScenePlan plan, PlannedStep step, bool isPutOff)
    {
        if (WaitsFor(rule, step, hasAllLanded: isPutOff))
        {
            return;
        }
        if (step.EndsAt is { } moment && rule.World.TryGetState(Parameters(rule).Run, out RunState run) && (run.Moments & UInt128.One << moment) != 0)
        {
            GoOn(rule);
            return;
        }
        switch (step.Kind)
        {
            case StepKind.Action:
                Act(rule, step);
                break;
            case StepKind.Attach when step.Step.To == ScenePlan.Controlled && LevelScenes.IsControlBack(rule.World, Parameters(rule).Run, plan):
                Report(rule, ControlIsBack);
                GoOn(rule);
                break;
            case StepKind.Attach when step.EndsAt is not null:
                AttachUntilMoment(rule, step);
                break;
            case StepKind.Attach:
                rule.Request(_scenes.TellAttaches, new StepAttaches(rule.Owner, Parameters(rule).Run, step.Number));
                TellDone(rule);
                break;
            case StepKind.Wait:
                rule.StartTimer(LineTimer.Wait, step.Step.Wait!.Value);
                break;
            case StepKind.Show when step.IsForCamera && IsCameraBack(rule):
                Report(rule, CameraIsBack);
                GoOn(rule);
                break;
            case StepKind.CameraReturns:
                rule.Request(
                    _scenes.TellReturnsCamera,
                    new StepReturnsCamera(rule.Owner, Parameters(rule).Run, step.Step.CameraReturns is { Seconds: > 0 } flight ? flight : null));
                TellDone(rule);
                break;
            case StepKind.Show:
                rule.Request(_scenes.Show, new ShowStep(Parameters(rule).Run, step.Number));
                if (step.Step.SecondsUntilNext > 0)
                {
                    rule.StartTimer(LineTimer.Wait, step.Step.SecondsUntilNext);
                    break;
                }
                GoOn(rule);
                break;
            case StepKind.Until when Holds(rule, step):
            case StepKind.Signal when UseSignal(rule, step):
                GoOn(rule);
                break;
            case StepKind.Until:
                rule.StartTimer(LineTimer.Look, SecondsBetweenLooks, repeat: true);
                StartLimit(rule);
                break;
            case StepKind.Moment:
                rule.Request(_scenes.TellMomentSaid, new MomentSaid(rule.Owner, Parameters(rule).Run, step.Number));
                TellDone(rule);
                break;
            case StepKind.Release when step.Step.Release == plan.Scene.TakesControl && LevelScenes.IsControlBack(rule.World, Parameters(rule).Run, plan):
                GoOn(rule);
                break;
            case StepKind.Release:
                rule.Request(_scenes.TellReleased, new RoleReleased(rule.Owner, Parameters(rule).Run, step.Number));
                TellDone(rule);
                break;
            case StepKind.Hold:
                AskToHold(rule, step);
                rule.StartTimer(LineTimer.Look, SecondsBetweenLooks, repeat: true);
                StartLimit(rule);
                break;
            case StepKind.Signal or StepKind.UntilMoment:
                StartLimit(rule);
                break;
            case StepKind.All or StepKind.First:
                if (step.Company is not null)
                {
                    rule.Request(_scenes.TellSetsOut, new CompanySetsOut(rule.Owner, Parameters(rule).Run, Parameters(rule).Line, State(rule).Index));
                }
                SetState(rule, State(rule) with { Open = step.Lines.Count, HasFirst = false });
                for (int index = 0; index < step.Lines.Count; index++)
                {
                    rule.Attach(rule.Owner, NewLine(rule, step.Lines[index]), Lasts.WithRule);
                }
                break;
            case StepKind.Await:
                AwaitBegin(rule, step);
                break;
            case StepKind.Timeline:
                PlayDue(rule, step);
                break;
            case StepKind.Repeat when !Holds(rule, step):
                GoOn(rule);
                break;
            case StepKind.Repeat:
                if (plan.Rounds[step.Number] != default)
                {
                    rule.Request(_scenes.TellRound, new RoundBegins(rule.Owner, Parameters(rule).Run, step.Number));
                }
                SetState(rule, State(rule) with { Open = 1, HasFirst = false });
                rule.Attach(rule.Owner, NewLine(rule, step.Lines[0]), Lasts.WithRule);
                break;
            default:
                throw NothingBegins(step);
        }
    }

    // It is an order of this line, unlike other rules that a step attaches, which the scene keeps until its end.
    [IgnoreAllocation]
    private void AttachUntilMoment(RuleContext rule, PlannedStep step)
    {
        EntityId run = Parameters(rule).Run;
        string to = step.Step.To!;
        if (IsLeftOut(rule, step) || step.Action!.FindWhoGets(rule, _scenes.ScopeOf(rule.World, run)) is not { } who)
        {
            GoOn(rule);
            return;
        }
        EntityId part = LevelScenes.FindParts(rule.World, run, who).Find(one => one.Role == to).Part;
        rule.Attach(new Attach(who, step.Step.Attach!) { Lasts = Lasts.WithRule, BoundTo = part == default ? null : [part] }, out EntityId order).IfRefused(_failToStart);
        SetState(rule, State(rule) with { Order = new WeakId(order) });
        StartLimit(rule);
    }

    private void Act(RuleContext rule, PlannedStep step)
    {
        FactScope scope = _scenes.ScopeOf(rule.World, Parameters(rule).Run);
        bool isForAbsent = IsLeftOut(rule, step);
        if (isForAbsent && !DoesWithoutMissing(rule, step))
        {
            GoOn(rule);
            return;
        }
        SetState(rule, State(rule) with { IsForAbsent = isForAbsent });
        if ((step.KeptArguments.Count == 0 && !DoesWithoutSome(rule, step) ? step.Action : PlanAgain(rule, step)) is not { } action)
        {
            Fail(rule, PlaceUnknown);
            return;
        }
        if (TryStart(rule, step, action, scope, this) is not { } isStarted)
        {
            Fail(rule, LevelScenes.Threw);
        }
        else if (!isStarted)
        {
            if (!isForAbsent && step.Action!.Applies(scope) && step.Action.Command?.CanStart(scope) == false)
            {
                Fail(rule, NamedGone);
            }
            else
            {
                GoOn(rule);
            }
        }
        else if (State(rule).Order is null)
        {
            TellDone(rule);
        }
    }

    // Made for the points and for those who are there, once for such a step.
    [IgnoreAllocation]
    private PlannedAction? PlanAgain(RuleContext rule, PlannedStep step)
    {
        (WorldView world, EntityId id) = (rule.World, Parameters(rule).Run);
        PlannedAction? action = world.TryGetState(id, out RunState run) ? ScenePlan.WithKeptPlaces(step, run.Places) : null;
        return DoesWithoutSome(rule, step) ? action?.Without(who => _scenes.IsMissing(world, id, who)) : action;
    }

    // Whether several get an order together, and one of them is missing.
    private bool DoesWithoutSome(RuleContext rule, PlannedStep step)
    {
        if (step.Action?.Command is not { Actors.Count: > 0 } command)
        {
            return false;
        }
        for (int index = 0; index < command.Several.Count; index++)
        {
            if (_scenes.IsMissing(rule.World, Parameters(rule).Run, command.Several[index]))
            {
                return true;
            }
        }
        return false;
    }

    private void AskToHold(RuleContext rule, PlannedStep step)
    {
        if (!WaitsFor(rule, step, hasAllLanded: true))
        {
            rule.Request(_scenes.TellWanted, new RoleWanted(rule.Owner, Parameters(rule).Run, rule.Id, State(rule).Index, step.Number));
        }
    }

    // Whether the scene holds everybody to whom the step gives an order.
    private bool IsHeld(RuleContext rule, PlannedStep step, FactScope scope)
    {
        IReadOnlyList<string> actors = step.Action?.Command?.Actors ?? [];
        for (int index = 0; index < actors.Count; index++)
        {
            if (!LevelScenes.IsHeldBy(rule.World, FindNamed(rule.World, scope, actors[index]), _scenes.Holds, Parameters(rule).Run))
            {
                return false;
            }
        }
        return true;
    }

    // Whether another scene has taken somebody to whom the step gives an order, and whom this one had let go.
    private bool IsInAnotherScene(RuleContext rule)
    {
        IReadOnlyList<string> actors = StepOf(rule)?.Action?.Command?.Actors ?? [];
        FactScope scope = _scenes.ScopeOf(rule.World, Parameters(rule).Run);
        for (int index = 0; index < actors.Count; index++)
        {
            EntityId who = FindNamed(rule.World, scope, actors[index]);
            if (!rule.World.GetClaims(who, _scenes.Holds).IsEmpty && !LevelScenes.IsHeldBy(rule.World, who, _scenes.Holds, Parameters(rule).Run))
            {
                return true;
            }
        }
        return false;
    }

    private static EntityId FindNamed(WorldView world, FactScope scope, string name) =>
        scope.Has(name) ? scope[name] : world.TryFind(new DefinitionId(name), out EntityId thing) ? thing : default;

    // It comes back once all that the step has asked for has landed, with what others do about it.
    private void TellDone(RuleContext rule) =>
        rule.Request(_scenes.TellStepDone, new StepDone(rule.Owner, rule.Id, State(rule).Index));

    // A call that throws loses all that it asked for, and then nothing would ever lead on from here. Returns null for that.
    private bool? TryStart(RuleContext rule, PlannedStep step, PlannedAction action, FactScope scope, IActionGiver giver)
    {
        try
        {
            if (_scenes.AddAbsent(rule.World, Parameters(rule).Run, action, scope) is { } wider)
            {
                // Conditions read only those who take part, as anywhere else in a scene.
                if (!action.Applies(scope))
                {
                    return false;
                }
                scope = wider;
            }
            LetGoWhoLeaves(rule, step, scope);
            return action.Start(rule, scope, LevelScenes.ActivatorOf(rule.World, Parameters(rule).Run), giver,
                step.CountsAt is { } second ? GetTicksUntil(rule, step, second) / (float)rule.World.TicksPerSecond : null);
        }
        catch (Exception error)
        {
            StepFailed(rule, step, error);
            return null;
        }
    }

    // The scene goes on without those whom its own command takes out of the world, with every role that they have.
    [IgnoreAllocation]
    private void LetGoWhoLeaves(RuleContext rule, PlannedStep step, FactScope scope)
    {
        EntityId run = Parameters(rule).Run;
        if (step.Action!.Command is not { Leaving.Count: > 0 } command || !step.Action.Applies(scope) || !command.CanStart(scope) || _scenes.PlanOf(rule.World, run) is not { } plan)
        {
            return;
        }
        List<SceneMember> cast = [];
        _scenes.AddCast(rule.World, run, cast);
        foreach (string name in command.Leaving)
        {
            EntityId who = FindNamed(rule.World, scope, name);
            foreach (SceneMember member in cast.Where(one => one.Who == who))
            {
                rule.Request(_scenes.TellReleased, new RoleReleased(rule.Owner, run, plan.NumberOfRole(member.Role)));
            }
        }
    }

    // Whether it is about somebody who may be missing, and is.
    private bool IsLeftOut(RuleContext rule, PlannedStep step)
    {
        (WorldView world, EntityId run) = (rule.World, Parameters(rule).Run);
        if (step.Action?.Command?.Names is not { } names)
        {
            return step.Kind == StepKind.Attach && _scenes.IsMissing(world, run, step.Step.To!);
        }
        IReadOnlyList<string> several = step.Action.Command.Several;
        int missing = 0;
        for (int index = 0; index < names.Count; index++)
        {
            if (_scenes.IsMissing(world, run, names[index]))
            {
                if (index < names.Count - several.Count)
                {
                    return true;
                }
                missing++;
            }
        }
        return missing > 0 && missing == several.Count;
    }

    // Whether a step that is about somebody missing is done all the same, since it gives no order and finds them where they are.
    // Asked once when such a step begins.
    [IgnoreAllocation]
    private bool DoesWithoutMissing(RuleContext rule, PlannedStep step)
    {
        if (step.Action?.Command is not { Actors.Count: 0 } command)
        {
            return false;
        }
        (WorldView world, EntityId run) = (rule.World, Parameters(rule).Run);
        return command.Names.Except(command.Several).All(CanReach) && (command.Several.Count == 0 || command.Several.Any(CanReach));

        bool CanReach(string name) => !_scenes.IsMissing(world, run, name) || _scenes.CanReach(world, run, name, out _);
    }

    private static bool IsCameraBack(RuleContext rule) => rule.World.TryGetState(Parameters(rule).Run, out RunState run) && run.IsCameraBack;

    private static bool UseSignal(RuleContext rule, PlannedStep step)
    {
        LineState state = State(rule);
        if (!rule.World.TryGetState(Parameters(rule).Run, out RunState run)
            || SignalCounts.Get(run.Signals, step.Number) <= SignalCounts.Get(state.Signals, step.Number))
        {
            return false;
        }
        SetState(rule, state with { Signals = SignalCounts.Add(state.Signals, step.Number) });
        return true;
    }

    private bool Holds(RuleContext rule, PlannedStep step)
    {
        using FactScope scope = _scenes.RentScopeOf(rule.World, Parameters(rule).Run);
        try
        {
            for (int index = 0; index < step.ConditionRoles.Count; index++)
            {
                if (!scope.Has(step.ConditionRoles[index]))
                {
                    return false;
                }
            }
            return step.Condition?.Holds(scope) != false && (step.Chance is null || rule.Random.Chance(step.Chance.Evaluate(scope)));
        }
        catch (Exception error)
        {
            ConditionFailed(rule, step, error);
            return false;
        }
    }

    private void StartLimit(RuleContext rule)
    {
        PlannedStep? step = StepOf(rule);
        if (step?.Limit is { } seconds)
        {
            rule.StartTimer(LineTimer.Limit, seconds);
        }
        else if (step?.Step.NoReport != true && float.IsFinite(_scenes.ReportsWaitAfter))
        {
            rule.StartTimer(LineTimer.Report, _scenes.ReportsWaitAfter);
        }
    }
}
