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
    /// <summary>The first try, for each scene at another time.</summary>
    Begin,

    Try,
    Overdue,

    /// <summary>It does not wait any longer for somebody without whom it can go on.</summary>
    WithoutThem,
}

/// <summary>A scene would be refused while the region of its people is not there, so this waits for them.</summary>
[NoAllocation]
internal sealed class PlayAgainRule(LevelScenes scenes) : Rule<PlayAgain, PlayAgainState>, IReactTo<Attached>, IReactTo<StopScene>, IReactTo<Ended>, IReactToTimer<PlayAgainTimer>
{
    private const float SecondsBetweenTries = 0.5f;
    private const float SecondsUntilWarning = 60;
    private const float MostSecondsForOthers = 10;

    private readonly LevelScenes _scenes = scenes;

    protected override Lifetime? GetLifetime(PlayAgain parameters) => Lifetime.UntilRemoved;

    // A save takes down the others as it does those that are on.
    protected override bool IsLasting(PlayAgain parameters) => parameters.IsOfSave;

    protected override PlayAgainState GetLasting(WorldView world, EntityId rule, in PlayAgainState state) => default;

    // It is on already, so nobody else plays it meanwhile.
    protected override StackId? GetStack(PlayAgain parameters) => LevelScenes.StackOf(parameters.Scene);

    // Many can begin to wait in the same step, such as at a load, and are not to try in the same steps.
    public void React(RuleContext rule, in Attached happened)
    {
        // The scene that is put aside has not ended yet.
        if (rule.World.GetAttachedBy(rule.Id) is var by && rule.World.Exists(by) && rule.World.GetParameters(by) is PlayScene play)
        {
            SetState(rule, new PlayAgainState(new WeakId(play.Activator)));
        }
        uint steps = (uint)Math.Max(1, (int)(SecondsBetweenTries * rule.World.TicksPerSecond));
        rule.StartTimer(PlayAgainTimer.Begin, SecondsBetweenTries + (uint)rule.Id.GetHashCode() % steps / (float)rule.World.TicksPerSecond);
    }

    public void React(RuleContext rule, in StopScene happened)
    {
        if (happened.Scene == Parameters(rule).Scene && (happened.Activator == default || happened.Activator == LevelScenes.WhoSetOff(rule.World, rule.Id)))
        {
            rule.Fail(LevelScenes.Stopped);
        }
    }

    // One that had begun is broken off.
    public void React(RuleContext rule, in Ended happened)
    {
        if (happened.Why is { } why && Parameters(rule).Place is { } place && _scenes.GetPlan(Parameters(rule).Scene) is { } plan)
        {
            BreakOff(rule, plan, place, why);
        }
    }

    [IgnoreAllocation]
    private void BreakOff(RuleContext rule, ScenePlan plan, ScenePlace place, Refusal why)
    {
        PlayAgain again = Parameters(rule);
        rule.Inform($"The scene '{again.Scene}' was broken off while it waited: {why.Reason}.");
        EntityId activator = LevelScenes.WhoSetOff(rule.World, rule.Id);
        rule.Attach(new Attach(rule.Owner, new EndScene(again.Scene, SceneEnd.BrokenOff, activator, _scenes.FindAllOf(plan, rule.World, activator, place)) { Why = why.Reason, Origin = plan.FindOrigin(again.Origin) }), out _);
    }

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
        if (timer == PlayAgainTimer.Begin)
        {
            rule.StartTimer(PlayAgainTimer.Try, SecondsBetweenTries, repeat: true);
        }
        ScenePlan plan = _scenes.GetPlan(again.Scene)!;
        // The content was another when the save was taken.
        if (again.IsOfSave && plan.Scene.AfterLoad == SceneAfterLoad.Ends)
        {
            rule.End();
            return;
        }
        ScenePlace? place = LevelScenes.PlaceOf(plan, again);
        if (!again.IsOfSave && place is not null)
        {
            bool isAnybodyMissing = _scenes.IsAnybodyMissing(plan, rule.World, rule.Id, place, out string? lost);
            if (lost is not null)
            {
                rule.Fail(RunSceneRule.Lost(lost));
                return;
            }
            if (isAnybodyMissing)
            {
                return;
            }
        }
        EntityId activator = LevelScenes.WhoSetOff(rule.World, rule.Id);
        if (_scenes.FindGone(plan, rule.World, again.Activator, place) is { } gone)
        {
            GiveUp(rule, gone);
        }
        else if ((again.Activator is null || activator != default || !_scenes.NeedsActivator(again.Scene, place)) && _scenes.CanFindCast(plan, rule.World, activator, place)
            && (timer == PlayAgainTimer.WithoutThem || !WaitsForOthers(rule, plan, place)))
        {
            Play(rule, activator, plan, place);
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
        // While it waits in its own world, all whom it needs are there by now.
        if (!isAnybodyThere && Parameters(rule).IsOfSave)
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
        if (!Parameters(rule).IsOfSave)
        {
            return;
        }
        (bool isElsewhere, DefinitionId? unknown) = _scenes.FindMissing(plan, rule.World, Parameters(rule).Activator, place);
        if (unknown is { } name)
        {
            rule.StopTimer(PlayAgainTimer.Overdue);
            if (rule.World.GetSecondsOfTimer(rule.Id, PlayAgainTimer.Try) < 0.5f * SecondsBetweenTries)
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
    private void Play(RuleContext rule, EntityId activator, ScenePlan plan, ScenePlace? place)
    {
        PlayAgain again = Parameters(rule);
        place = again.IsOfSave || place is null ? place : _scenes.LeaveWhoStayed(plan, rule.World, place, activator, rule.Id);
        rule.Attach(new Attach(rule.Owner, new PlayScene(again.Scene) { Activator = activator, Origin = again.Origin, Place = place, IsOfSave = again.IsOfSave }), out _)
            .Then(static (rule, _) => rule.End())
            .IfRefused(static (rule, why) =>
            {
                if (why.Kind == LevelScenes.IsOnAlready.Kind || why.Kind == LevelScenes.HasHappened.Kind)
                {
                    rule.End();
                }
            });
    }
}
