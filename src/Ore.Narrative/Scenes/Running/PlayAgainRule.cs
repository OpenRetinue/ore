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

    /// <summary>It does not wait any longer for somebody without whom it can go on.</summary>
    WithoutThem,
}

/// <summary>A scene that does not wait for its people would be refused while their region is not there, so this waits for them.</summary>
[NoAllocation]
internal sealed class PlayAgainRule(LevelScenes scenes) : Rule<PlayAgain>, IReactTo<Attached>, IReactToTimer<PlayAgainTimer>
{
    private const float SecondsBetweenTries = 0.5f;
    private const float SecondsUntilWarning = 60;
    private const float MostSecondsForOthers = 10;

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
        ScenePlan plan = _scenes.GetPlan(again.Scene)!;
        // The content was another when the save was taken.
        if (plan.Scene.AfterLoad == SceneAfterLoad.Ends)
        {
            rule.End();
            return;
        }
        // After a change of its steps nobody knows where it was.
        ScenePlace? place = again.Place?.Plan == plan.Fingerprint && plan.Scene.AfterLoad == SceneAfterLoad.GoesOn ? again.Place : null;
        if (_scenes.FindGone(plan, rule.World, again.Activator, place) is { } gone)
        {
            GiveUp(rule, gone);
        }
        else if ((again.Activator is not { } name || rule.World.TryFind(name, out activator) || !_scenes.NeedsActivator(again.Scene, place)) && _scenes.CanFindCast(plan, rule.World, activator, place)
            && (timer == PlayAgainTimer.WithoutThem || !WaitsForOthers(rule, plan, place)))
        {
            Play(rule, activator, place);
        }
        else
        {
            Wait(rule, plan, place);
        }
    }

    // Whoever had a part and is not needed may come a little later than the rest. The scene waits a while for them, and for as long as it takes if nobody is there yet whom it held.
    private bool WaitsForOthers(RuleContext rule, ScenePlan plan, ScenePlace? place)
    {
        if (place is null || !_scenes.IsSomebodyToCome(plan, rule.World, Parameters(rule).Activator, place, out bool isAnybodyThere))
        {
            return false;
        }
        if (!isAnybodyThere)
        {
            rule.StopTimer(PlayAgainTimer.WithoutThem);
        }
        else if (rule.World.GetSecondsOfTimer(rule.Id, PlayAgainTimer.WithoutThem) is null)
        {
            rule.StartTimer(PlayAgainTimer.WithoutThem, MostSecondsForOthers);
        }
        return true;
    }

    // It would wait for good, also in each later save.
    [IgnoreAllocation]
    private static void GiveUp(RuleContext rule, DefinitionId gone)
    {
        rule.Inform($"The scene '{Parameters(rule).Scene}' of a save does not go on, since '{gone}' is dead or gone.");
        rule.End();
    }

    // Only the time counts in which its people could be there.
    private void Wait(RuleContext rule, ScenePlan plan, ScenePlace? place)
    {
        (bool isElsewhere, DefinitionId? unknown) = _scenes.FindMissing(plan, rule.World, Parameters(rule).Activator, place);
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
    private static void Play(RuleContext rule, EntityId activator, ScenePlace? place) =>
        rule.Attach(new Attach(rule.Owner, new PlayScene(Parameters(rule).Scene) { Activator = activator, Origin = Parameters(rule).Origin, Place = place, IsOfSave = true }), out _)
            .Then(static (rule, _) => rule.End())
            .IfRefused(static (rule, why) =>
            {
                if (why.Kind == LevelScenes.IsOnAlready.Kind || why.Kind == LevelScenes.HasHappened.Kind)
                {
                    rule.End();
                }
            });
}
