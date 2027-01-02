// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Narrative.Scenes.Planning;
using Ore.Simulation;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Narrative.Scenes.Running;

internal enum PlayTimer
{
    Try,
    GiveUp,
}

/// <summary>Gets the people of a scene together, and sees to its end.</summary>
[NoAllocation]
internal sealed class PlaySceneRule(LevelScenes scenes)
    : Rule<PlayScene, PlayState>, IReactTo<Attached>, IReactTo<StartedRuleEnded>, IReactTo<StepsEnded>, IReactTo<SkipScene>, IReactTo<StopScene>,
        IReactTo<SceneWaits>, IReactTo<StageReady>, IReactTo<StageOpen>, IReactTo<Ended>, IReactToTimer<PlayTimer>
{
    private static readonly Refusal EndedBySomething = new("something has ended it") { Kind = new("ore:ended") };
    private static readonly Refusal SceneGone = new("that scene is gone") { Kind = new("scenes:gone") };
    private static readonly Refusal PeopleMissing = new("its people could not be found") { Kind = new("scenes:people-missing") };

    private const float SecondsBetweenTries = 0.2f;

    // How long a stage may take to get ready for a scene that does not say how long it waits.
    private const float SecondsForStage = 10;

    private readonly LevelScenes _scenes = scenes;

    protected override bool EndsWhenItThrows => true;

    protected override Lifetime? GetLifetime(PlayScene parameters) => Lifetime.UntilRemoved;

    protected override StackId? GetStack(PlayScene parameters) => LevelScenes.StackOf(parameters.Scene);

    protected override StackAnswer Meet(PresentRule present, in ArrivingRule<PlayScene> arriving) =>
        arriving.AttachedBy == present.Id || LevelScenes.IsToGoOn(present.World, arriving.AttachedBy)
            || (_scenes.GetPlan(arriving.Parameters.Scene)?.Scene.PerActivator == true && LevelScenes.WhoSetOff(present.World, present.Id) != arriving.Parameters.Activator)
            ? StackAnswer.KeepBoth
            : StackAnswer.KeepPresent(LevelScenes.IsOnAlready);

    protected override Refusal? Check(PlayScene parameters, EntityId owner, WorldView world) =>
        owner != world.Entity ? NotTheWorld()
            : _scenes.GetPlan(parameters.Scene) is not { } plan ? NoScene(parameters.Scene)
            : plan.Scene.Times is { } times && _scenes.CountOf(world, parameters.Scene) + LevelScenes.CountOfOthers(world, plan.Scene, parameters.Activator) >= times ? LevelScenes.HasHappened
            : parameters.Activator == default && _scenes.NeedsActivator(parameters.Scene, parameters.Place) ? NoActivator(parameters.Scene)
            : parameters.Origin is not null && plan.Scene.Origin is null ? NoOrigin(parameters.Scene)
            : plan.FindOrigin(parameters.Origin) is var origin && _scenes.FindWhyApart(plan, world, origin) is { } apart ? apart
            : origin is not null && _scenes.FindWhyNoGround(world, plan, parameters.Activator, origin, 0, plan.NeedsStage ? SceneStageRule.MostCheckedInAStep : plan.StandingPlaces.Count) is { } noGround ? noGround
            : plan.Scene.Waits is null ? _scenes.FindWhyTaken(plan, world) ?? _scenes.FindCast(plan, world, parameters.Activator, [], place: parameters.Place)
            : null;

    protected override string? FindFault(PlayScene parameters) =>
        parameters.Origin is { } origin && !float.IsFinite(origin.At.Length() + origin.Facing) ? "Its origin is a finite point with a finite facing." : null;

    public void React(RuleContext rule, in Attached happened)
    {
        SetState(rule, default);
        // After a load the ground of its stage may take any time. What it waits counts from then on.
        if (_scenes.GetPlan(Parameters(rule).Scene) is { } plan && !(plan.NeedsStage && Parameters(rule).IsOfSave) && (plan.Scene.Waits ?? (plan.NeedsStage ? SecondsForStage : null)) is { } seconds)
        {
            rule.StartTimer(PlayTimer.GiveUp, seconds);
        }
        Try(rule);
    }

    public void ReactToTimer(RuleContext rule, PlayTimer timer, int times)
    {
        if (State(rule).Run is null && Try(rule) is { } why && timer == PlayTimer.GiveUp)
        {
            GiveUp(rule, why);
        }
    }

    public void React(RuleContext rule, in StageReady happened)
    {
        if (happened.Play == rule.Id && State(rule).Run is null)
        {
            if (happened.Why is { } never)
            {
                GaveUp(rule, never);
                rule.Fail(never);
                return;
            }
            SetState(rule, State(rule) with { IsStageReady = true });
            if (Parameters(rule).IsOfSave)
            {
                rule.StartTimer(PlayTimer.GiveUp, _scenes.GetPlan(Parameters(rule).Scene)?.Scene.Waits ?? SecondsForStage);
                Try(rule);
            }
            else if (Try(rule) is { } why && _scenes.GetPlan(Parameters(rule).Scene)?.Scene.Waits is null)
            {
                GiveUp(rule, why);
            }
        }
    }

    // Asked again, since a full stage takes some steps to clear, and since the actors are there now.
    [IgnoreAllocation]
    public void React(RuleContext rule, in StageOpen happened)
    {
        if (happened.Play != rule.Id || State(rule).Run is not null)
        {
            return;
        }
        PlayScene play = Parameters(rule);
        List<SceneMember> cast = [];
        if (_scenes.GetPlan(play.Scene) is not { } plan)
        {
            rule.Fail(SceneGone);
        }
        else if (!TryFindCast(rule, play, plan, cast, isStageOpen: true, out Refusal? why))
        {
            rule.Fail(PeopleMissing);
        }
        else if (why is not null)
        {
            GiveUp(rule, why);
        }
        else
        {
            SetState(rule, State(rule) with { Run = AttachRun(rule, play, plan, cast) });
        }
    }

    public void React(RuleContext rule, in StartedRuleEnded happened)
    {
        if (State(rule).Run == new WeakId(happened.Rule))
        {
            rule.Fail(happened.Why ?? EndedBySomething);
        }
    }

    public void React(RuleContext rule, in SceneWaits happened)
    {
        // Several can go away in the same step.
        if (happened.Scene == rule.Id && !State(rule).IsPutAside)
        {
            PutAside(rule, happened.Place);
        }
    }

    // One that had waited goes on waiting.
    private void GiveUp(RuleContext rule, Refusal why)
    {
        if (_scenes.GetPlan(Parameters(rule).Scene)?.WaitsWhileAway == true && Parameters(rule).Place is { } place)
        {
            PutAside(rule, place);
            return;
        }
        GaveUp(rule, why);
        rule.Fail(why);
    }

    // It ends without an end of the scene, and another rule waits in its place. A parameter object, until rule parameters are structs.
    [IgnoreAllocation]
    private static void PutAside(RuleContext rule, ScenePlace place)
    {
        PlayScene play = Parameters(rule);
        SetState(rule, State(rule) with { IsPutAside = true });
        DefinitionId? activator = rule.World.Exists(play.Activator) && rule.World.TryGetName(play.Activator, out DefinitionId name) ? name : null;
        rule.Attach(new Attach(rule.Owner, new PlayAgain(play.Scene, activator, play.Origin, place)), out _);
        rule.End();
    }

    public void React(RuleContext rule, in StepsEnded happened)
    {
        if (happened.Scene != rule.Id)
        {
            return;
        }
        if (happened.Why is { } why)
        {
            rule.Fail(why);
            return;
        }
        SetState(rule, State(rule) with { IsDone = true });
        rule.End();
    }

    public void React(RuleContext rule, in SkipScene happened)
    {
        if (happened.Scene == Parameters(rule).Scene && _scenes.GetPlan(happened.Scene) is { } plan && LevelScenes.CanBeSkipped(rule.World, plan, rule.Id))
        {
            SetState(rule, State(rule) with { IsSkipped = true });
            rule.End();
        }
    }

    public void React(RuleContext rule, in StopScene happened)
    {
        PlayScene play = Parameters(rule);
        if (happened.Scene == play.Scene && (happened.Activator == default || happened.Activator == play.Activator))
        {
            rule.Fail(LevelScenes.Stopped);
        }
    }

    // Whatever ends with a rule does so only after this call, and what comes afterwards must not find anybody still held.
    public void React(RuleContext rule, in Ended happened)
    {
        PlayState state = State(rule);
        if (state.IsPutAside)
        {
            if (state.Run is { } aside && rule.World.TryResolve(aside, out EntityId set))
            {
                rule.End(set);
            }
            CloseStage(rule, state);
            return;
        }
        // One that gave up or was stopped while it waited has not begun. A skipped one is over, so what follows it is done.
        if (state.Run is null && !state.IsSkipped)
        {
            CloseStage(rule, state);
            return;
        }
        PlayScene play = Parameters(rule);
        List<SceneMember> cast = [];
        IReadOnlyList<string> held = [];
        string? places = null;
        if (state.Run is { } running && rule.World.TryResolve(running, out EntityId run))
        {
            _scenes.AddCast(rule.World, run, cast);
            if (state is { IsSkipped: true, IsDone: false } && _scenes.PlanOf(rule.World, run) is { LastMovements.Count: > 0 } moving)
            {
                held = FindHeld(rule.World, run, moving, cast);
                places = rule.World.TryGetState(run, out RunState at) ? at.Places : null;
            }
            rule.End(run);
        }
        else if (_scenes.GetPlan(play.Scene) is { } plan)
        {
            try
            {
                _scenes.FindCast(plan, rule.World, play.Activator, cast, place: play.Place);
            }
            catch (Exception error)
            {
                cast.Clear();
                PeopleNotFound(rule, play, error);
            }
        }
        // After the run has ended, or a line of it would go on as its actor is gone, and before what comes afterwards.
        bool needsActors = false;
        if (state.Stage is not null && _scenes.GetPlan(play.Scene) is { } withStage)
        {
            needsActors = held.Count > 0 && NeedsActors(withStage, ref held);
            if (!needsActors)
            {
                LeaveActorsOut(cast, withStage);
            }
        }
        if (!needsActors)
        {
            CloseStage(rule, state);
        }
        SceneEnd how = state.IsDone ? SceneEnd.Finished : state.IsSkipped ? SceneEnd.Skipped : SceneEnd.BrokenOff;
        string? why = how == SceneEnd.BrokenOff ? happened.Why?.Reason ?? "something has ended it" : null;
        if (why is not null)
        {
            BrokenOff(rule, play, why, happened.Why);
        }
        AttachEnd(rule, play, how, cast, why, held, places, needsActors ? state.Stage : null);
    }

    // The six that follow are made when something has gone wrong.
    [IgnoreAllocation]
    private static Refusal NoScene(DefinitionId scene) => new($"there is no scene '{scene}'") { IsMistake = true };

    [IgnoreAllocation]
    private static Refusal NoActivator(DefinitionId scene) =>
        new("the scene '{Subject}' needs an 'activator', and was given nobody") { Kind = LevelScenes.NoActivatorKind, Subject = scene.Value };

    [IgnoreAllocation]
    private static Refusal NoOrigin(DefinitionId scene) => new("the scene '{Subject}' has no 'origin', so it cannot be moved") { Kind = new("scenes:no-origin"), Subject = scene.Value };

    [IgnoreAllocation]
    private static void GaveUp(RuleContext rule, Refusal why) =>
        Report(rule, $"The scene '{Parameters(rule).Scene}' has given up: {why.Reason}.", why);

    [IgnoreAllocation]
    private static void BrokenOff(RuleContext rule, PlayScene play, string why, Refusal? refusal) =>
        Report(rule, $"The scene '{play.Scene}' was broken off: {why}.", refusal);

    [IgnoreAllocation]
    private static void PeopleNotFound(RuleContext rule, PlayScene play, Exception error) =>
        rule.ReportError($"The people of the scene '{play.Scene}' could not be found: {error}");

    // That somebody has died, or that the game has stopped it, is no mistake.
    private static void Report(RuleContext rule, string message, Refusal? why)
    {
        if (why is not null && (why.Kind == Refusal.Gone.Kind || why.Kind == LevelScenes.Stopped.Kind))
        {
            rule.Inform(message);
        }
        else
        {
            rule.Warn(message);
        }
    }

    private Refusal? Try(RuleContext rule)
    {
        PlayScene play = Parameters(rule);
        List<SceneMember> cast = [];
        if (_scenes.GetPlan(play.Scene) is not { } plan)
        {
            return SceneGone;
        }
        PlayState state = State(rule);
        if (plan.NeedsStage && !state.IsStageReady)
        {
            return state.Stage is null ? TryPrepare(rule, play, plan) : LevelScenes.NotReady;
        }
        if (!TryFindCast(rule, play, plan, cast, isStageOpen: false, out Refusal? why))
        {
            rule.Fail(PeopleMissing);
            return null;
        }
        if (why is not null)
        {
            rule.StartTimer(PlayTimer.Try, SecondsBetweenTries);
            return why;
        }
        rule.StopTimer(PlayTimer.GiveUp);
        if (!plan.NeedsStage)
        {
            SetState(rule, new PlayState { Run = AttachRun(rule, play, plan, cast) });
        }
        else if (state.Stage is { } its && rule.World.TryResolve(its, out EntityId stage))
        {
            rule.Request(_scenes.TellStageOpens, new StageOpens(rule.Owner, stage));
        }
        else
        {
            rule.Fail(EndedBySomething);
        }
        return null;
    }

    private bool TryFindCast(RuleContext rule, PlayScene play, ScenePlan plan, List<SceneMember> cast, bool isStageOpen, out Refusal? why)
    {
        why = null;
        try
        {
            why = _scenes.FindCast(plan, rule.World, play.Activator, cast, isStageOpen, play.Place);
            return true;
        }
        catch (Exception error)
        {
            PeopleNotFound(rule, play, error);
            return false;
        }
    }

    // A parameter object, until rule parameters are structs. The stage goes by itself once everybody is back.
    [IgnoreAllocation]
    private Refusal TryPrepare(RuleContext rule, PlayScene play, ScenePlan plan)
    {
        if (_scenes.FindWhyTaken(plan, rule.World) is { } taken)
        {
            rule.StartTimer(PlayTimer.Try, SecondsBetweenTries);
            return taken;
        }
        rule.Attach(new Attach(rule.Owner, new SceneStage(play.Scene, rule.Id, play.Activator, plan.FindOrigin(play.Origin))) { Lasts = Lasts.ByItself }, out EntityId stage)
            .IfRefused(static (rule, refusal) => rule.Fail(refusal));
        SetState(rule, State(rule) with { Stage = new WeakId(stage) });
        return LevelScenes.NotReady;
    }

    private void CloseStage(RuleContext rule, in PlayState state)
    {
        if (state.Stage is { } its && rule.World.TryResolve(its, out EntityId stage))
        {
            rule.Request(_scenes.TellStageCloses, new StageCloses(rule.Owner, stage));
        }
    }

    // Once for each scene with a stage.
    [IgnoreAllocation]
    private static void LeaveActorsOut(List<SceneMember> cast, ScenePlan plan) => cast.RemoveAll(one => plan.IsActor(one.Role));

    // Whether somebody goes to or with an actor in the end. The actors to whom nobody goes are taken from those held, since they are about to be gone. Once for a scene with a stage that is skipped.
    [IgnoreAllocation]
    private static bool NeedsActors(ScenePlan plan, ref IReadOnlyList<string> held)
    {
        IReadOnlySet<string> needed = plan.FindActorsNeeded(held);
        held = [.. held.Where(role => !plan.IsActor(role) || needed.Contains(role))];
        return needed.Count > 0;
    }

    // A parameter object, until rule parameters are structs.
    [IgnoreAllocation]
    private void AttachEnd(RuleContext rule, PlayScene play, SceneEnd how, List<SceneMember> cast, string? why, IReadOnlyList<string> held, string? places, WeakId? stage) =>
        rule.Attach(new Attach(rule.Owner, new EndScene(play.Scene, how, play.Activator, cast) { Why = why, Held = held, Places = places, Stage = stage, Origin = _scenes.GetPlan(play.Scene)?.FindOrigin(play.Origin) }), out _);

    // Whoever was let go, is away or has died has no part any more. Made once for a scene that is skipped.
    [IgnoreAllocation]
    private static string[] FindHeld(WorldView world, EntityId run, ScenePlan plan, List<SceneMember> cast) =>
        [.. cast.Where(one => one.IsHeld && !LevelScenes.IsFree(world, run, plan, one.Role) && LevelScenes.HasPart(world, run, one.Who, one.Role)).Select(static one => one.Role)];

    // A parameter object, until rule parameters are structs.
    [IgnoreAllocation]
    private static WeakId AttachRun(RuleContext rule, PlayScene play, ScenePlan plan, List<SceneMember> cast)
    {
        RunScene scene = new(play.Scene, play.Activator, cast, play.Place?.IsWithoutCamera == true ? default : LevelScenes.FindCamera(plan, rule.World, cast), plan.FindOrigin(play.Origin)) { From = play.Place };
        rule.Attach(new Attach(rule.Owner, scene) { Lasts = Lasts.WithRule }, out EntityId run)
            .IfRefused((rule, refusal) =>
            {
                SetState(rule, State(rule) with { Run = null });
                if (plan.WaitsWhileAway && play.Place is { } place)
                {
                    PutAside(rule, place);
                    return;
                }
                rule.Fail(refusal);
            });
        return new WeakId(run);
    }

    // Made when the scene is put on something that is not the world.
    [IgnoreAllocation]
    private static Refusal NotTheWorld() => new("a scene belongs to the world") { IsMistake = true };
}
