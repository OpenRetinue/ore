// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Narrative.Scenes.Planning;
using Ore.Simulation;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Narrative.Scenes.Running;

internal enum PlayAgainTimer
{
    Try,
    Overdue,
}

/// <summary>A scene that does not wait for its people would be refused while their region is not there, so this waits for them.</summary>
[NoAllocation]
internal sealed class PlayAgainRule(LevelScenes scenes) : Rule<PlayAgain>, IReactTo<Attached>, IReactToTimer<PlayAgainTimer>
{
    private const float SecondsBetweenTries = 0.5f;
    private const float SecondsUntilWarning = 60;

    private readonly LevelScenes _scenes = scenes;

    protected override Lifetime? GetLifetime(PlayAgain parameters) => Lifetime.UntilRemoved;

    protected override bool IsLasting(PlayAgain parameters) => true;

    public void React(RuleContext rule, in Attached happened) => rule.StartTimer(PlayAgainTimer.Try, SecondsBetweenTries, repeat: true);

    public void ReactToTimer(RuleContext rule, PlayAgainTimer timer, int times)
    {
        PlayAgain again = Parameters(rule);
        if (timer == PlayAgainTimer.Overdue)
        {
            if (rule.World.GetSecondsOfTimer(rule.Id, timer) < 1.5f * SecondsUntilWarning)
            {
                WarnOfWait(rule);
            }
            return;
        }
        EntityId activator = default;
        if (_scenes.GetPlan(again.Scene) is not { } plan)
        {
            rule.End();
        }
        else if ((again.Activator is not { } name || rule.World.TryFind(name, out activator)) && _scenes.CanFindCast(plan, rule.World, activator))
        {
            Play(rule, activator);
        }
        else
        {
            Wait(rule, plan);
        }
    }

    // Only the time counts in which its people could be there.
    private void Wait(RuleContext rule, ScenePlan plan)
    {
        (bool isElsewhere, DefinitionId? unknown) = _scenes.FindMissing(plan, rule.World, Parameters(rule).Activator);
        if (unknown is { } name)
        {
            rule.StopTimer(PlayAgainTimer.Overdue);
            if (rule.World.GetSecondsOfTimer(rule.Id, PlayAgainTimer.Try) < 1.5f * SecondsBetweenTries)
            {
                WarnOfName(rule, name);
            }
        }
        else if (isElsewhere)
        {
            rule.StopTimer(PlayAgainTimer.Overdue);
        }
        else if (rule.World.GetSecondsOfTimer(rule.Id, PlayAgainTimer.Overdue) is null)
        {
            rule.StartTimer(PlayAgainTimer.Overdue, SecondsUntilWarning, repeat: true);
        }
    }

    [IgnoreAllocation]
    private static void WarnOfWait(RuleContext rule) => rule.Warn($"The scene '{Parameters(rule).Scene}' of a save has waited {SecondsUntilWarning} s for its people.");

    [IgnoreAllocation]
    private static void WarnOfName(RuleContext rule, DefinitionId name) => rule.Warn($"The scene '{Parameters(rule).Scene}' of a save waits for '{name}', and nobody has this name.");

    // Once, when it begins.
    [IgnoreAllocation]
    private static void Play(RuleContext rule, EntityId activator) =>
        rule.Attach(new Attach(rule.Owner, new PlayScene(Parameters(rule).Scene) { Activator = activator, Origin = Parameters(rule).Origin }), out _)
            .Then(static (rule, _) => rule.End())
            .IfRefused(static (rule, why) =>
            {
                if (why.Kind == LevelScenes.IsOnAlready.Kind || why.Kind == LevelScenes.HasHappened.Kind)
                {
                    rule.End();
                }
            });
}
