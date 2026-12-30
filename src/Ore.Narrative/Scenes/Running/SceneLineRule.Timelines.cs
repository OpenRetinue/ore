// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Globalization;
using Ore.Narrative.Scenes.Planning;
using Ore.Simulation;
using Ore.Simulation.Commands;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Narrative.Scenes.Running;

/// <content>Plays timelines.</content>
internal sealed partial class SceneLineRule
{
    // Does what is due by now, and sets the timer for what comes next. The time counts from the first step, so that nothing adds up.
    private void PlayDue(RuleContext rule, PlannedStep step)
    {
        LineState state = State(rule);
        for (int next = state.Next; next < step.Due.Count; next++)
        {
            Due due = step.Due[next];
            long left = state.Since + (long)Math.Round((double)due.Second * rule.World.TicksPerSecond) + (due.Kind == DueKind.End ? due.Number : 0) - rule.Tick;
            if (left > 0 || rule.RequestsLeft < RequestsToKeep)
            {
                rule.StartTimer(LineTimer.Due, (float)(Math.Max(left, 1) / (double)rule.World.TicksPerSecond));
                return;
            }
            SetState(rule, State(rule) with { Next = next + 1 });
            switch (due.Kind)
            {
                case DueKind.Moment:
                    rule.Request(_scenes.TellMomentSaid, new MomentSaid(rule.Owner, Parameters(rule).Run, due.Number));
                    break;
                case DueKind.Entry:
                    SetState(rule, State(rule) with { Open = State(rule).Open + 1 });
                    rule.Attach(rule.Owner, NewLine(rule, step.Lines[due.Number]), Lasts.WithRule);
                    break;
                case DueKind.End when State(rule).Open == 0:
                    GoOn(rule);
                    break;
                case DueKind.End:
                    rule.EndAttached<SceneLine>();
                    break;
            }
        }
    }

    // Looks again after half of the time that is left to spare, so that it asks a few times only and still notices whoever comes nearer or goes away.
    [IgnoreAllocation]
    private void AwaitBegin(RuleContext rule, PlannedStep step)
    {
        (int ticksPerSecond, PreparedCommand? command) = (rule.World.TicksPerSecond, step.Awaited);
        long left = GetTicksUntil(rule, step, step.CountsAt!.Value);
        float seconds = 0;
        try
        {
            if (command?.TryGetSecondsToEffect(_scenes.ScopeOf(rule.World, Parameters(rule).Run), out seconds) != true)
            {
                seconds = command?.LeastSecondsToEffect ?? 0;
            }
        }
        catch (Exception error)
        {
            StepFailed(rule, step, error);
            Fail(rule, LevelScenes.Threw);
            return;
        }
        bool isUnknown = float.IsInfinity(seconds);
        long spare = left - (long)Math.Round((isUnknown ? command!.LeastSecondsToEffect ?? 0 : seconds) * (double)ticksPerSecond);
        if (spare > 0)
        {
            long until = Math.Max(1, isUnknown ? Math.Min(spare / 2, (long)(SecondsBetweenLooks * ticksPerSecond)) : spare / 2);
            rule.StartTimer(LineTimer.Due, (float)(until / (double)ticksPerSecond));
            return;
        }
        if (isUnknown)
        {
            Report(rule, new Refusal("it does not count at its 'effectTime', since they are not in reach") { Kind = new("scenes:late") });
        }
        else if (spare < -1)
        {
            Report(rule, new Refusal(string.Create(CultureInfo.InvariantCulture, $"it counts {-spare / (double)ticksPerSecond:0.##} s after its 'effectTime', since it takes {seconds:0.##} s until then")) { Kind = new("scenes:late") });
        }
        GoOn(rule);
    }

    // A walk ends as they arrive.
    private void TellIfLate(RuleContext rule, PlannedStep step)
    {
        if (step is { CountsAt: { } second, Movement.Kind: MovementKind.Walk } && !State(rule).IsForAbsent && GetTicksUntil(rule, step, second) is < -1 and var late)
        {
            Report(rule, ArrivesLate(-late / (double)rule.World.TicksPerSecond));
        }
    }

    // Made when somebody is late.
    [IgnoreAllocation]
    private static Refusal ArrivesLate(double seconds) =>
        new(string.Create(CultureInfo.InvariantCulture, $"they are {seconds:0.##} s late for its 'effectTime'")) { Kind = new("scenes:late") };

    // The timeline of an entry is the line that has begun this one, or the line before that for one of several.
    private static long GetTicksUntil(RuleContext rule, PlannedStep step, float second)
    {
        EntityId parent = Parameters(rule).Parent;
        parent = step.IsOfOne && rule.World.Exists(parent) && rule.World.GetParameters(parent) is SceneLine entry ? entry.Parent : parent;
        return (rule.World.TryGetState(parent, out LineState timeline) ? timeline.Since : rule.Tick) + (long)Math.Round((double)second * rule.World.TicksPerSecond) - rule.Tick;
    }

    // After the end it goes on once the last of its lines has ended.
    private void EntryEnded(RuleContext rule, PlannedStep step)
    {
        SetState(rule, State(rule) with { Open = State(rule).Open - 1 });
        if (State(rule).Open == 0 && State(rule).Next == step.Due.Count)
        {
            GoOn(rule);
        }
    }
}
