// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Narrative.Scenes.Planning;
using Ore.Simulation;
using Ore.Simulation.Facts;
using Ore.Simulation.Rules;

namespace Ore.Narrative.Scenes.Running;

/// <content>Goes on where a line was when a save at a waypoint was taken.</content>
internal sealed partial class SceneLineRule
{
    // Once after a load. The step that was on begins anew, but one that has begun lines goes on with those that had not ended.
    [IgnoreAllocation]
    private void GoOnFrom(RuleContext rule, SceneLine line, SavedLine saved)
    {
        if (_scenes.PlanOf(rule.World, line.Run) is not { } plan)
        {
            return;
        }
        SetState(rule, new LineState
        {
            Index = saved.Index,
            Signals = saved.Signals,
            Heard = saved.Heard,
            HasFailed = saved.HasFailed,
            Next = saved.Next,
            Open = saved.Lines.Count,
            Since = LevelScenes.TickBefore(rule.World, saved.Seconds ?? 0),
        });
        GiveAgain(rule, plan, line);
        if (saved.Seconds is null || StepOf(rule) is not { } step || (saved.Lines.Count == 0 && step.Kind != StepKind.Timeline))
        {
            Begin(rule);
            return;
        }
        foreach (SavedLine one in saved.Lines)
        {
            rule.Attach(rule.Owner, new SceneLine(line.Run, rule.Id, one.Line, null) { From = one }, Lasts.WithRule);
        }
        if (step.Kind == StepKind.Timeline)
        {
            PlayDue(rule, step);
        }
    }

    // What a round has begun ends with that, so its line begins it. The first line begins the rest.
    [IgnoreAllocation]
    private void GiveAgain(RuleContext rule, ScenePlan plan, SceneLine line)
    {
        string? round = line.Line == ScenePlan.Main ? null : line.Line;
        foreach (SavedGift gift in ((RunScene)rule.World.GetParameters(line.Run)).From?.Gifts ?? [])
        {
            if (plan.FindGiving(gift.Step) is not { } step || step.Round != round)
            {
                continue;
            }
            if (step.Kind == StepKind.Attach)
            {
                rule.Request(_scenes.TellAttaches, new StepAttaches(rule.Owner, line.Run, step.Number));
                continue;
            }
            FactScope scope = _scenes.ScopeOf(rule.World, line.Run);
            scope = _scenes.AddAbsent(rule.World, line.Run, step.Action!, scope) ?? scope;
            try
            {
                if (step.Action!.Without(name => !gift.Who.Contains(name)).Command is { } command && command.CanStart(scope))
                {
                    command.Start(rule, scope, new GiftGiver(_scenes, line.Run, step));
                }
            }
            catch (Exception error)
            {
                StepFailed(rule, step, error);
            }
        }
    }
}
