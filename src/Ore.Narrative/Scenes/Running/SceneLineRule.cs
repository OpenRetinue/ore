// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Narrative.Scenes.Planning;
using Ore.Simulation;
using Ore.Simulation.Commands;
using Ore.Simulation.Facts;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Narrative.Scenes.Running;

internal enum LineTimer
{
    /// <summary>It goes on with the same step, after many that took no time, or with the next round of one that repeats.</summary>
    Begin,

    /// <summary>Something is due in a timeline.</summary>
    Due,

    Wait,
    Look,
    Limit,
    Retry,
    Report,
}

/// <summary>Goes through a line of steps, and waits for each.</summary>
[NoAllocation]
internal sealed partial class SceneLineRule
    : Rule<SceneLine, LineState>, IReactTo<Attached>, IReactTo<StartedRuleEnded>, IReactTo<StartedRuleDone>, IReactTo<StepDone>, IReactTo<LineEnded>, IReactTo<SignalCame>, IReactTo<MomentCame>, IReactTo<RoleAnswered>, IReactTo<Ended>,
        IReactToTimer<LineTimer>, IActionGiver
{
    private static readonly Refusal EndedBySomething = new("something has ended it") { Kind = new("ore:ended") };
    private static readonly Refusal NamedGone = new("somebody or something that it names is gone") { Kind = new("ore:gone") };
    private static readonly Refusal PlaceUnknown = new("somebody was not there at the moment that a place of it names, or the moment has not come") { Kind = new("ore:gone") };
    private static readonly Refusal OwnerAway = new("whoever does it is away") { Kind = LevelScenes.AwayKind };
    private static readonly Refusal InAnotherScene = new("whoever does it is in another scene") { Kind = LevelScenes.InAnotherSceneKind };
    private static readonly Refusal ReplacedByOrder = new("another order took its place") { Kind = new("ore:replaced") };

    // Steps that take no time lead to each other, also in other lines. This many requests are left for the end of the scene and what follows from it.
    private const int RequestsToKeep = 16;
    private const float SecondsBetweenLooks = 0.1f;

    private static readonly Refusal ControlIsBack = new("a step before has given the control back") { Kind = new("scenes:given-back") };
    private static readonly Refusal CameraIsBack = new("a step before has given the camera back") { Kind = new("scenes:given-back") };
    private static readonly Refusal Late = new("it took too long") { Kind = new("scenes:late") };
    private static readonly Refusal LastStepFailed = new("its last step has failed") { Kind = new("scenes:step-failed") };

    private readonly LevelScenes _scenes;
    private readonly Action<RuleContext, Refusal> _failToStart;
    // A step that has failed does not fail again when its way out is refused.
    private readonly ReportingGiver _putGiver;

    // The delegate for a refused start is made once, since the rule is used for every line.
    [IgnoreAllocation]
    public SceneLineRule(LevelScenes scenes)
    {
        _scenes = scenes;
        _failToStart = FailToStart;
        _putGiver = new ReportingGiver(Report);
    }

    protected override bool EndsWhenItThrows => true;

    protected override Lifetime? GetLifetime(SceneLine parameters) => Lifetime.UntilRemoved;

    public void React(RuleContext rule, in Attached happened)
    {
        SceneLine line = Parameters(rule);
        SetState(rule, new LineState { Signals = line.Signals });
        // Another line of a "first" may have been done before this one was there.
        if (rule.World.TryGetState(line.Parent, out LineState parent) && parent.HasFirst)
        {
            rule.End();
            return;
        }
        if (line.From is { } place)
        {
            GoOnFrom(rule, line, place);
            return;
        }
        Begin(rule);
    }

    public void React(RuleContext rule, in StartedRuleEnded happened)
    {
        LineState state = State(rule);
        if (state.Order != new WeakId(happened.Rule) || StepOf(rule) is not { } step || _scenes.LacksSomebody(rule.World, Parameters(rule).Run))
        {
            return;
        }
        // The scene is about to be put aside. If it is not, the step begins anew.
        if (happened.Reason == EndReason.OwnerLeft && _scenes.FindAwaited(rule.World, Parameters(rule).Run, step, hasBegun: true) is not null)
        {
            rule.StartTimer(LineTimer.Begin, 1f / rule.World.TicksPerSecond);
            return;
        }
        if (state.IsLate)
        {
            Fail(rule, Late);
        }
        else if (state.IsMet || happened.Reason == EndReason.Finished || IsLeftOut(rule, step) || (happened.Why?.Kind == WalkFailure.Put.Kind && IsPutByScene(rule, step))
            || (happened.Reason == EndReason.Replaced && IsReplacedByLaterEntry(rule, step)))
        {
            if (!state.IsMet)
            {
                TellIfLate(rule, step);
            }
            GoOn(rule);
        }
        else
        {
            Refusal why = happened.Reason switch
            {
                EndReason.Replaced => ReplacedByOrder,
                EndReason.OwnerLeft => OwnerAway,
                _ => happened.Why ?? EndedBySomething,
            };
            if (why.Kind == WalkFailure.Stuck.Kind)
            {
                FailToStart(rule, why);
            }
            else
            {
                Fail(rule, why);
            }
        }
    }

    public void React(RuleContext rule, in StartedRuleDone happened)
    {
        if (State(rule).Order == new WeakId(happened.Rule) && StepOf(rule) is not null && !_scenes.LacksSomebody(rule.World, Parameters(rule).Run))
        {
            GoOn(rule);
        }
    }

    public void React(RuleContext rule, in StepDone happened)
    {
        // A step that was refused and tries again later is not done.
        if (happened.Line == rule.Id && happened.Index == State(rule).Index && rule.World.GetSecondsOfTimer(rule.Id, LineTimer.Retry) is null)
        {
            GoOn(rule);
        }
    }

    public void React(RuleContext rule, in LineEnded happened)
    {
        if (happened.Parent != rule.Id || StepOf(rule) is not { } step)
        {
            return;
        }
        if (step.Kind == StepKind.Repeat)
        {
            string? heard = rule.World.TryGetState(Parameters(rule).Run, out RunState run) ? run.Signals : null;
            SetState(rule, State(rule) with { Open = 0, Heard = heard });
            rule.StartTimer(LineTimer.Begin, 1f / rule.World.TicksPerSecond);
            return;
        }
        if (step.Kind == StepKind.Timeline)
        {
            EntryEnded(rule, step);
            return;
        }
        LineState state = State(rule) with { Open = State(rule).Open - 1 };
        bool isFirst = step.Kind == StepKind.First && happened.IsDone && !state.HasFirst;
        SetState(rule, state with { HasFirst = state.HasFirst || isFirst });
        if (state.Open == 0)
        {
            SetState(rule, State(rule) with { HasFailed = step.Kind == StepKind.First && !State(rule).HasFirst });
            Advance(rule);
        }
        else if (isFirst)
        {
            rule.EndAttached<SceneLine>();
        }
    }

    public void React(RuleContext rule, in SignalCame happened)
    {
        if (happened.Line == rule.Id && StepOf(rule) is { Kind: StepKind.Signal } step && UseSignal(rule, step))
        {
            GoOn(rule);
        }
    }

    // What the step has started ends first, as at its limit, so that nobody still walks when the next step begins.
    public void React(RuleContext rule, in MomentCame happened)
    {
        if (happened.Line != rule.Id || StepOf(rule)?.EndsAt != happened.Number)
        {
            return;
        }
        if (State(rule).Order is { } order && rule.World.TryResolve(order, out EntityId started))
        {
            SetState(rule, State(rule) with { IsMet = true });
            rule.End(started);
        }
        else
        {
            GoOn(rule);
        }
    }

    public void React(RuleContext rule, in RoleAnswered happened)
    {
        if (happened.Line != rule.Id || happened.Index != State(rule).Index || StepOf(rule) is not { } step)
        {
            return;
        }
        if (happened.Why is not { } why)
        {
            GoOn(rule);
        }
        else if (State(rule).IsLate || why.Kind == LevelScenes.Threw.Kind || (step.Limit is null && !step.Step.NoLimit))
        {
            Fail(rule, why);
        }
    }

    // Whatever ends with a rule does so only after this call, and nobody may still walk when the next step begins.
    public void React(RuleContext rule, in Ended happened)
    {
        if (State(rule).Order is { } order && rule.World.TryResolve(order, out EntityId started))
        {
            if (StepOf(rule) is { } step)
            {
                TellIfLate(rule, step);
            }
            rule.End(started);
        }
        rule.EndAttached<SceneLine>();
        EntityId run = Parameters(rule).Run;
        // Whoever began it would take it for done, and a round would begin it again and again.
        if (happened.Why is { } why && why.Kind == Refusal.Failed.Kind && rule.World.Exists(run))
        {
            rule.Request(_scenes.TellStepsEnded, new StepsEnded(rule.Owner, rule.World.GetAttachedBy(run), why));
            return;
        }
        rule.Request(_scenes.TellLineEnded, new LineEnded(rule.Owner, Parameters(rule).Parent, happened.Reason == EndReason.Finished));
    }

    public void ReactToTimer(RuleContext rule, LineTimer timer, int times)
    {
        if (timer == LineTimer.Begin)
        {
            Begin(rule, isPutOff: true);
            return;
        }
        if (StepOf(rule) is not { } step)
        {
            return;
        }
        switch (timer)
        {
            case LineTimer.Due when step.Kind == StepKind.Await:
                AwaitBegin(rule, step);
                break;
            case LineTimer.Due:
                PlayDue(rule, step);
                break;
            case LineTimer.Wait:
                GoOn(rule);
                break;
            case LineTimer.Look when step.Kind == StepKind.Hold:
                AskToHold(rule, step);
                break;
            case LineTimer.Look when Holds(rule, step):
                GoOn(rule);
                break;
            // The answer to a last try says what is in the way.
            case LineTimer.Limit when step.Kind == StepKind.Hold:
                SetState(rule, State(rule) with { IsLate = true });
                AskToHold(rule, step);
                break;
            case LineTimer.Limit when State(rule).Order is { } order && rule.World.TryResolve(order, out EntityId late):
                SetState(rule, State(rule) with { IsLate = true });
                rule.End(late);
                break;
            case LineTimer.Limit:
                Fail(rule, Late);
                break;
            case LineTimer.Report:
                Report(rule, WaitsLong(step, _scenes.ReportsWaitAfter));
                break;
            case LineTimer.Retry:
                Begin(rule, isPutOff: true);
                break;
        }
    }

    void ICommandGiver.Follow<TOutcome>(Request<TOutcome> request) => request.IfRefused(_failToStart);

    // Whoever is away is not waited for, so what takes time is left out like an order.
    void ICommandGiver.FollowRule(RuleContext rule, in Attach attach)
    {
        if (State(rule).IsForAbsent)
        {
            return;
        }
        rule.Attach(attach with { Lasts = Lasts.WithRule }, out EntityId order).IfRefused(_failToStart);
        SetState(rule, State(rule) with { Order = new WeakId(order) });
        StartLimit(rule);
    }

    Attach ICommandGiver.MakeLasting(RuleContext rule, in Attach attach) => LevelScenes.BindToScene(rule.World, Parameters(rule).Run, StepOf(rule), attach);

    void ICommandGiver.HearOfLasting(RuleContext rule, EntityId lasting)
    {
        if (StepOf(rule) is { } step)
        {
            rule.Request(_scenes.KeepGift, new KeepGift(Parameters(rule).Run, step.Place, lasting));
        }
    }

    void IActionGiver.Report(RuleContext rule, Refusal why) => Report(rule, why);

    void ICommandGiver.ReportOne(RuleContext rule, Refusal why)
    {
        EntityId run = Parameters(rule).Run;
        if (why.Subject is string role && _scenes.PlanOf(rule.World, run)?.IsOptional(role) == true && _scenes.IsMissing(rule.World, run, role))
        {
            return;
        }
        Report(rule, why);
    }

    // Whether another line puts them somewhere in this step, such as for a cut, and so has ended what this one does.
    private bool IsPutByScene(RuleContext rule, PlannedStep step) =>
        HasLineThatBeginsNow(rule, step, isPut: true);

    // Whoever writes a timeline sees both entries, so the second is meant to take the place of the first.
    private bool IsReplacedByLaterEntry(RuleContext rule, PlannedStep step) =>
        State(rule).Since < rule.Tick && HasLineThatBeginsNow(rule, step, isPut: false);

    // Whether another line begins a step in this tick for somebody whom this one commands too: one that puts them somewhere, or one of another entry.
    private bool HasLineThatBeginsNow(RuleContext rule, PlannedStep step, bool isPut)
    {
        EntityId run = Parameters(rule).Run;
        if (_scenes.PlanOf(rule.World, run) is not { } plan || step.Action?.Command is not { } command)
        {
            return false;
        }
        List<EntityId> lines = SceneLists.Of(rule.World).Lines;
        LevelScenes.FindLines(rule.World, run, lines);
        foreach (EntityId line in lines)
        {
            if (rule.World.TryGetState(line, out LineState state) && state.Since == rule.Tick && plan.GetLine(((SceneLine)rule.World.GetParameters(line)).Line) is { } steps && state.Index < steps.Count
                && steps[state.Index] is { Action.Command: { } other } begun && AreNamed(command.Actors, other.Actors) && (isPut ? begun.Movement?.Kind == MovementKind.AtOnce : IsInAnotherEntry(rule, plan, line)))
            {
                return true;
            }
        }
        return false;
    }

    // Whether a line and this one are in two entries of the same timeline, also if one of them is in a timeline within it.
    private static bool IsInAnotherEntry(RuleContext rule, ScenePlan plan, EntityId line)
    {
        EntityId entry = rule.Id;
        while (rule.World.Exists(entry) && rule.World.GetParameters(entry) is SceneLine { Parent: var parent })
        {
            if (rule.World.TryGetState(parent, out LineState state) && rule.World.GetParameters(parent) is SceneLine above && plan.GetLine(above.Line) is { } steps && state.Index < steps.Count
                && steps[state.Index].Kind == StepKind.Timeline && FindBelow(rule.World, line, parent) is { } other)
            {
                return other != entry;
            }
            entry = parent;
        }
        return false;
    }

    // The line that another one has begun and in which a line is, or null.
    private static EntityId? FindBelow(WorldView world, EntityId line, EntityId above)
    {
        while (world.Exists(line) && world.GetParameters(line) is SceneLine { Parent: var parent })
        {
            if (parent == above)
            {
                return line;
            }
            line = parent;
        }
        return null;
    }

    private static bool AreNamed(IReadOnlyList<string> who, IReadOnlyList<string> among)
    {
        for (int index = 0; index < who.Count; index++)
        {
            for (int other = 0; other < among.Count; other++)
            {
                if (who[index] == among[other])
                {
                    return true;
                }
            }
        }
        return false;
    }

    // Whether the scene is put aside instead of doing a step, since somebody is away whom it is about.
    private bool WaitsFor(RuleContext rule, PlannedStep step, bool hasAllLanded)
    {
        EntityId run = Parameters(rule).Run;
        if (_scenes.FindAwaited(rule.World, run, step, hasBegun: false) is not { } role)
        {
            return false;
        }
        // The place would lack what this call and those before it have asked for, such as the next line of an "all".
        if (!hasAllLanded)
        {
            rule.StartTimer(LineTimer.Begin, 1f / rule.World.TicksPerSecond);
            return true;
        }
        if (_scenes.TakePlaceToWait(rule.World, run, role) is not { } place)
        {
            return false;
        }
        rule.Request(_scenes.TellWaits, new SceneWaits(rule.Owner, rule.World.GetAttachedBy(run), place));
        return true;
    }

    private void GoOn(RuleContext rule)
    {
        SetState(rule, State(rule) with { HasFailed = false });
        Advance(rule);
    }

    private void Advance(RuleContext rule)
    {
        rule.StopTimer(LineTimer.Begin);
        rule.StopTimer(LineTimer.Due);
        rule.StopTimer(LineTimer.Look);
        rule.StopTimer(LineTimer.Limit);
        rule.StopTimer(LineTimer.Retry);
        rule.StopTimer(LineTimer.Report);
        SetState(rule, State(rule) with { Index = State(rule).Index + 1, Order = null, IsLate = false, IsMet = false, IsForAbsent = false, Open = 0, HasFirst = false, Retried = 0, Heard = null, Next = 0 });
        Begin(rule);
    }

    private PlannedStep? StepOf(RuleContext rule) =>
        _scenes.PlanOf(rule.World, Parameters(rule).Run)?.GetLine(Parameters(rule).Line) is { } line && State(rule).Index < line.Count
            ? line[State(rule).Index]
            : null;
}
