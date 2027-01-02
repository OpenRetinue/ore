// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Narrative.Scenes.Planning;
using Ore.Simulation;
using Ore.Simulation.Facts;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Triggers;

namespace Ore.Narrative.Scenes.Running;

internal enum RunTimer
{
    Look,
}

/// <summary>Holds the people of a scene, and whoever is under its control.</summary>
[NoAllocation]
internal sealed class RunSceneRule(LevelScenes scenes)
    : Rule<RunScene, RunState>, IReactTo<Attached>, IReactTo<LineEnded>, IReactTo<PersonLost>, IReactTo<ClaimLost>, IReactTo<StepAttaches>,
        IReactTo<StepReturnsCamera>, IReactTo<RoundBegins>, IReactTo<CompanySetsOut>, IReactTo<FailedInRound>, IReactTo<MomentSaid>, IReactTo<RoleReleased>, IReactTo<RoleWanted>, IReactInRole<Signal, AsPlace>, IReactToTimer<RunTimer>
{
    // Whoever joins a group, gets up or comes back is under control after this time at most.
    private const float SecondsBetweenLooks = 0.1f;

    // As far as for the command "put".
    private const float MetersFromPlace = 3;

    private readonly LevelScenes _scenes = scenes;

    protected override bool EndsWhenItThrows => true;

    protected override Lifetime? GetLifetime(RunScene parameters) => Lifetime.UntilRemoved;

    // The claims are made when the rule is attached, with one for each person that is held.
    [IgnoreAllocation]
    protected override IEnumerable<Claim> GetClaims(RunScene parameters, EntityId owner)
    {
        int priority = _scenes.GetPlan(parameters.Scene)?.Scene.Priority ?? 0;
        IEnumerable<Claim> people = parameters.Cast.Where(static one => one.IsHeld).Select(static one => one.Who).Distinct()
            .Select(who => _scenes.Holds.On(who, priority));
        return parameters.Camera == default ? people : people.Append(_scenes.Camera.On(parameters.Camera, priority));
    }

    // A scene begins once: each person gets a part and the first line, as parameter objects, until rule parameters are structs.
    [IgnoreAllocation]
    public void React(RuleContext rule, in Attached happened)
    {
        RunScene run = Parameters(rule);
        ScenePlan? plan = _scenes.GetPlan(run.Scene);
        if (run.From is { } from)
        {
            SetState(rule, new RunState { Signals = from.Signals, Moments = from.Moments, Free = from.Free, Places = from.Places, IsCameraBack = from.IsCameraBack, Failures = from.Failures });
        }
        else
        {
            UInt128 free = 0;
            foreach (string role in plan?.HeldLater ?? [])
            {
                free |= UInt128.One << plan!.NumberOfRole(role);
            }
            SetState(rule, new RunState { Free = free });
        }
        foreach (SceneMember member in run.Cast)
        {
            // Off the stage they have a role, but no part.
            if (rule.World.IsAway(member.Who))
            {
                continue;
            }
            rule.Attach(new Attach(member.Who, new InScene(rule.Id, member.Role)) { Lasts = Lasts.WithRule }, out _);
        }
        if (plan?.Scene.TakesControl is { } control && run.From?.IsFree(plan, control) != true)
        {
            TakeControl(rule, plan);
            rule.StartTimer(RunTimer.Look, SecondsBetweenLooks, repeat: true);
        }
        if (plan is null || run.From is not { } place)
        {
            BeginSteps(rule);
            return;
        }
        if (place.Shown.Count > 0)
        {
            rule.Request(_scenes.ShowAgain, new ShowAgain(rule.Id, LevelScenes.ShownOf(rule.World, place)));
        }
        PutWhereTheyStood(rule, _scenes.FindWhereTheyStood(rule.World, plan, place, run.Cast));
    }

    [IgnoreAllocation]
    private static void BeginSteps(RuleContext rule) =>
        rule.Attach(rule.Owner, new SceneLine(rule.Id, rule.Id, ScenePlan.Main, null) { From = Parameters(rule).From?.Main }, Lasts.WithRule);

    // All at once, since one may stand where another has to. If somebody has no room there, the others still come to their places. Nobody walks before that, as it would end the walk.
    [IgnoreAllocation]
    private static void PutWhereTheyStood(RuleContext rule, List<BodyPlacement> places)
    {
        if (places.Count == 0)
        {
            BeginSteps(rule);
            return;
        }
        rule.PutBodies(places, MetersFromPlace).Then(static (rule, _) => BeginSteps(rule)).IfRefused((rule, _) =>
        {
            foreach (BodyPlacement one in places)
            {
                rule.PutBodies([one], MetersFromPlace).MayBeRefused();
            }
            BeginSteps(rule);
        });
    }

    public void ReactToTimer(RuleContext rule, RunTimer timer, int times)
    {
        if (_scenes.PlanOf(rule.World, rule.Id) is { } plan)
        {
            TakeControl(rule, plan);
        }
    }

    public void React(RuleContext rule, in LineEnded happened)
    {
        if (happened.Parent == rule.Id)
        {
            rule.Request(_scenes.TellStepsEnded, new StepsEnded(rule.Owner, rule.World.GetAttachedBy(rule.Id), null));
        }
    }

    // Made when somebody that the scene cannot do without is lost.
    [IgnoreAllocation]
    internal static Refusal Lost(string role) => new($"'{role}' is lost") { Kind = Refusal.Gone.Kind };

    public void React(RuleContext rule, in PersonLost happened)
    {
        if (happened.Run != rule.Id)
        {
            return;
        }
        if (happened.Role is { } role
            && !(_scenes.GetPlan(Parameters(rule).Scene) is { } plan && (plan.Scene.Roles.GetValueOrDefault(role)?.Optional == true || plan.OnlyWatches(role)
                || LevelScenes.IsFree(rule.World, rule.Id, plan, role))))
        {
            rule.Request(_scenes.TellStepsEnded, new StepsEnded(rule.Owner, rule.World.GetAttachedBy(rule.Id), Lost(role)));
        }
        else if (LevelScenes.FindParts(rule.World, rule.Id, happened.Who).Count == 0)
        {
            rule.Release(_scenes.Holds, happened.Who);
        }
    }

    // Nobody is told if a stronger scene has the camera meanwhile.
    public void React(RuleContext rule, in StepReturnsCamera happened)
    {
        if (happened.Run != rule.Id)
        {
            return;
        }
        SetState(rule, State(rule) with { IsCameraBack = true });
        RunScene run = Parameters(rule);
        if (rule.World.Exists(run.Camera) && LevelScenes.IsHeldBy(rule.World, run.Camera, _scenes.Camera, rule.Id))
        {
            rule.Release(_scenes.Camera, run.Camera);
            rule.Request(_scenes.TellCameraReturned, new CameraReturned(rule.Owner, run.Scene, run.Camera, happened.Flight));
        }
    }

    public void React(RuleContext rule, in RoundBegins happened)
    {
        if (happened.Run == rule.Id && _scenes.PlanOf(rule.World, rule.Id) is { } plan)
        {
            (UInt128 moments, ulong gifts) = plan.Rounds[happened.Number];
            SetState(rule, State(rule) with { Moments = State(rule).Moments & ~moments, Gifts = State(rule).Gifts & ~gifts });
        }
    }

    // They keep the places that they have to each other now, also if one of them tries again later. A text, made as they set out.
    [IgnoreAllocation]
    public void React(RuleContext rule, in CompanySetsOut happened)
    {
        if (happened.Run != rule.Id || _scenes.PlanOf(rule.World, rule.Id)?.GetLine(happened.Line)[happened.Index].Company is not { } company)
        {
            return;
        }
        (WorldView world, EntityId run, string? places) = (rule.World, rule.Id, State(rule).Places);
        EntityId[] who = [.. company.Who.Select(role => _scenes.IsMissing(world, run, role) ? default : _scenes.FindInScene(world, run, role))];
        if (_scenes.FindGoal(world, run, company, who, places) is not { } goal)
        {
            return;
        }
        foreach ((int number, Vector3? point) in company.Places.Zip(PlacesTogether.Keep(world, who, goal)))
        {
            places = point is { } own ? KeptPoints.Set(places, number, own) : places;
        }
        SetState(rule, State(rule) with { Places = places });
    }

    public void React(RuleContext rule, in FailedInRound happened)
    {
        if (happened.Run == rule.Id && _scenes.PlanOf(rule.World, rule.Id) is { } plan)
        {
            ReportOnce(rule, plan, happened.Place, happened.Why, happened.Fault);
        }
    }

    // Made when a step that repeats has failed. A fault is an error, and the rest a warning.
    [IgnoreAllocation]
    private static void ReportOnce(RuleContext rule, ScenePlan plan, string place, Refusal? why, string? fault)
    {
        string failure = $"{place} {(why is null ? "fault" : why.Kind)}";
        string[] before = State(rule).Failures?.Split('\n') ?? [];
        if (before.Contains(failure))
        {
            return;
        }
        SetState(rule, State(rule) with { Failures = string.Join('\n', [.. before, failure]) });
        if (why is null)
        {
            rule.ReportError(fault!);
        }
        else
        {
            LevelScenes.Report(rule, plan, plan.Steps.Where(step => step.Place == place).MaxBy(static step => step.Action is not null)!, why);
        }
    }

    // They keep a part, so that conditions and the camera still find them, but a new one: what the scene has attached to them was bound to the old.
    [IgnoreAllocation]
    public void React(RuleContext rule, in RoleReleased happened)
    {
        if (happened.Run != rule.Id || _scenes.PlanOf(rule.World, rule.Id) is not { } plan)
        {
            return;
        }
        string role = plan.RoleAt(happened.Role);
        SetState(rule, State(rule) with { Free = State(rule).Free | UInt128.One << happened.Role });
        List<SceneMember> cast = [];
        _scenes.AddCast(rule.World, rule.Id, cast);
        if (role == plan.Scene.TakesControl)
        {
            LetGroupGo(rule, plan, cast);
        }
        if (LevelScenes.FindMember(cast, role) is not { } member)
        {
            return;
        }
        List<(EntityId Part, string? Role)> parts = LevelScenes.FindParts(rule.World, rule.Id, member.Who);
        if (!IsHeldStill(rule, plan, cast, parts))
        {
            rule.Release(_scenes.Holds, member.Who);
        }
        foreach ((EntityId part, _) in parts.Where(one => one.Role == role))
        {
            rule.End(part);
            rule.Attach(new Attach(member.Who, new InScene(rule.Id, role)) { Lasts = Lasts.WithRule }, out _).MayBeRefused();
        }
    }

    // Whoever has a role of their own stays in the scene with that.
    [IgnoreAllocation]
    private void LetGroupGo(RuleContext rule, ScenePlan plan, List<SceneMember> cast)
    {
        rule.StopTimer(RunTimer.Look);
        List<EntityId> found = [];
        rule.World.FindRulesAttachedBy(rule.Id, found);
        foreach (EntityId part in found)
        {
            if (rule.World.GetParameters(part) is not InScene { Role: null })
            {
                continue;
            }
            EntityId who = rule.World.GetOwner(part);
            rule.End(part);
            if (!IsHeldStill(rule, plan, cast, LevelScenes.FindParts(rule.World, rule.Id, who)))
            {
                rule.Release(_scenes.Holds, who);
            }
        }
    }

    [IgnoreAllocation]
    private static bool IsHeldStill(RuleContext rule, ScenePlan plan, List<SceneMember> cast, List<(EntityId Part, string? Role)> parts)
    {
        UInt128 free = State(rule).Free;
        return parts.Exists(one => one.Role is { } role ? !IsFree(role) && LevelScenes.FindMember(cast, role) is { IsHeld: true } : !IsFree(plan.Scene.TakesControl!));

        bool IsFree(string role) => (free & UInt128.One << plan.NumberOfRole(role)) != 0;
    }

    // Made when a step holds somebody, and again at each try while they are not free.
    [IgnoreAllocation]
    public void React(RuleContext rule, in RoleWanted happened)
    {
        if (happened.Run != rule.Id || _scenes.PlanOf(rule.World, rule.Id) is not { } plan)
        {
            return;
        }
        (EntityId line, int index, int number) = (happened.Line, happened.Index, happened.Role);
        string role = plan.RoleAt(number);
        EntityId who;
        Refusal? why;
        try
        {
            (who, why) = _scenes.FindToHold(rule.World, rule.Id, plan, role);
        }
        catch (Exception error)
        {
            rule.ReportError($"Whoever is '{role}' in the scene '{plan.Scene.Id}' could not be found: {error}");
            Answer(rule, LevelScenes.Threw);
            return;
        }
        if (why is not null)
        {
            Answer(rule, why);
            return;
        }
        rule.Claim(_scenes.Holds.On(who, plan.Scene.Priority)).Then((rule, _) =>
        {
            SetState(rule, State(rule) with { Free = State(rule).Free & ~(UInt128.One << number) });
            if (!LevelScenes.HasPart(rule.World, rule.Id, who, role))
            {
                rule.Attach(new Attach(who, new InScene(rule.Id, role)) { Lasts = Lasts.WithRule }, out EntityId _);
            }
            Answer(rule, null);
        }).IfRefused(Answer);

        void Answer(RuleContext rule, Refusal? why) => rule.Request(_scenes.TellAnswered, new RoleAnswered(rule.Owner, line, index, why));
    }

    // Only the lines that wait for it are told.
    public void React(RuleContext rule, in MomentSaid happened)
    {
        UInt128 moment = UInt128.One << happened.Number;
        if (happened.Run != rule.Id || _scenes.PlanOf(rule.World, rule.Id) is not { } plan || (State(rule).Moments & moment) != 0)
        {
            return;
        }
        SetState(rule, State(rule) with { Moments = State(rule).Moments | moment });
        if (plan.Kept.Count > 0)
        {
            KeepPlaces(rule, plan, happened.Number);
        }
        List<EntityId> lines = SceneLists.Of(rule.World).Lines;
        LevelScenes.FindLines(rule.World, rule.Id, lines);
        foreach (EntityId line in lines)
        {
            SceneLine at = (SceneLine)rule.World.GetParameters(line);
            if (rule.World.TryGetState(line, out LineState state) && plan.GetLine(at.Line) is { } steps
                && state.Index < steps.Count && steps[state.Index].EndsAt == happened.Number)
            {
                rule.Request(_scenes.TellMoment, new MomentCame(rule.Owner, line, happened.Number));
            }
        }
    }

    // A text, made for a moment at which somebody's place is kept.
    [IgnoreAllocation]
    private void KeepPlaces(RuleContext rule, ScenePlan plan, int moment)
    {
        for (int index = 0; index < plan.Kept.Count; index++)
        {
            if (plan.Kept[index].Moment == moment && _scenes.FindPosition(rule.World, rule.Id, plan.Kept[index].Of) is { } point)
            {
                SetState(rule, State(rule) with { Places = KeptPoints.Set(State(rule).Places, index, point) });
            }
        }
    }

    public void React(RuleContext rule, in ClaimLost happened)
    {
        // Without the camera it goes on unseen.
        if (happened.Kind != _scenes.Holds)
        {
            return;
        }
        foreach ((EntityId part, _) in LevelScenes.FindParts(rule.World, rule.Id, happened.Target))
        {
            rule.End(part);
        }
    }

    // What a step gives to somebody is attached as a parameter object, until rule parameters are structs, with lists of the parts that are found.
    [IgnoreAllocation]
    public void React(RuleContext rule, in StepAttaches happened)
    {
        if (happened.Run != rule.Id || _scenes.PlanOf(rule.World, rule.Id) is not { } plan)
        {
            return;
        }
        PlannedStep step = plan.Attaching[happened.Number];
        string to = step.Step.To!;
        List<SceneMember> cast = [];
        _scenes.AddCast(rule.World, rule.Id, cast);
        if (to == ScenePlan.Controlled)
        {
            SetState(rule, State(rule) with { Gifts = State(rule).Gifts | 1ul << step.Number });
            foreach (EntityId who in FindGroup(rule, plan))
            {
                foreach ((EntityId part, _) in LevelScenes.FindParts(rule.World, rule.Id, who).Where(static one => one.Role is null))
                {
                    Give(rule, plan, step, who, part);
                }
            }
        }
        else if (_scenes.IsMissing(rule.World, rule.Id, to))
        {
            if (_scenes.CanReach(rule.World, rule.Id, to, out EntityId absent) && (absent != default ? absent : FindWhoGets(rule, step)) is { } found)
            {
                Give(rule, plan, step, found, default, isAbsent: true);
            }
        }
        else if (LevelScenes.FindMember(cast, to) is { } member)
        {
            foreach ((EntityId part, _) in LevelScenes.FindParts(rule.World, rule.Id, member.Who).Where(one => one.Role == to))
            {
                Give(rule, plan, step, member.Who, part);
            }
        }
        else if (!plan.Scene.Roles.ContainsKey(to) && FindWhoGets(rule, step) is { } thing)
        {
            Give(rule, plan, step, thing, default);
        }
    }

    public void ReactInRole(RuleContext rule, in Signal happened, AsPlace role)
    {
        if (_scenes.PlanOf(rule.World, rule.Id) is { } plan && rule.World.TryGetName(happened.Thing, out DefinitionId name))
        {
            for (int index = 0; index < plan.Signals.Count; index++)
            {
                if (plan.Signals[index] == name)
                {
                    SetState(rule, State(rule) with { Signals = SignalCounts.Add(State(rule).Signals, index) });
                    TellLines(rule);
                }
            }
        }
    }

    // One after the other, since what the first does may end the others.
    private void TellLines(RuleContext rule)
    {
        List<EntityId> lines = SceneLists.Of(rule.World).Lines;
        LevelScenes.FindLines(rule.World, rule.Id, lines);
        foreach (EntityId line in lines)
        {
            rule.Request(_scenes.TellSignal, new SignalCame(rule.Owner, line));
        }
    }

    // Whoever is down, away or in a stronger scene stays out of it until a later look.
    [NoAllocation]
    private void TakeControl(RuleContext rule, ScenePlan plan)
    {
        List<EntityId> group = FindGroup(rule, plan);
        for (int at = 0; at < group.Count; at++)
        {
            EntityId who = group[at];
            if (!LevelScenes.HasPart(rule.World, rule.Id, who, null) && !rule.World.IsAway(who))
            {
                TakeIn(rule, plan, who);
            }
        }
    }

    // Made for somebody who is not under the scene yet, with a part and a claim, and again at each look while a stronger scene holds them. Not made once all are in.
    [IgnoreAllocation]
    private void TakeIn(RuleContext rule, ScenePlan plan, EntityId who)
    {
        if (rule.World.Check(new Attach(who, new InScene(rule.Id, null))) is not null)
        {
            return;
        }
        rule.Claim(_scenes.Holds.On(who, plan.Scene.Priority)).MayBeRefused().Then((rule, _) =>
        {
            // The group was let go in the same step.
            if (LevelScenes.IsControlBack(rule.World, rule.Id, plan))
            {
                if (LevelScenes.FindParts(rule.World, rule.Id, who).Count == 0)
                {
                    rule.Release(_scenes.Holds, who);
                }
                return;
            }
            rule.Attach(new Attach(who, new InScene(rule.Id, null)) { Lasts = Lasts.WithRule }, out EntityId part).MayBeRefused();
            ulong gifts = State(rule).Gifts;
            foreach (PlannedStep step in plan.Attaching.Where(step => (gifts & 1ul << step.Number) != 0))
            {
                Give(rule, plan, step, who, part);
            }
        });
    }

    [NoAllocation]
    private static List<EntityId> FindGroup(RuleContext rule, ScenePlan plan)
    {
        EntityId who = LevelScenes.FindMember(Parameters(rule).Cast, plan.Scene.TakesControl)?.Who ?? default;
        List<EntityId> members = SceneLists.Of(rule.World).Group;
        members.Clear();
        if (rule.World.TryGetGroup(who, out EntityId group))
        {
            rule.World.FindMembers(group, members);
        }
        else if (rule.World.Exists(who))
        {
            members.Add(who);
        }
        return members;
    }

    private EntityId? FindWhoGets(RuleContext rule, PlannedStep step)
    {
        using FactScope scope = _scenes.RentScopeOf(rule.World, rule.Id);
        return step.Action!.FindWhoGets(rule, scope);
    }

    // A parameter object, until rule parameters are structs. What a round gives ends with it, and nobody gets it once that is over.
    [IgnoreAllocation]
    private void Give(RuleContext rule, ScenePlan plan, PlannedStep step, EntityId who, EntityId part, bool isAbsent = false)
    {
        EntityId round = LevelScenes.FindRound(rule.World, rule.Id, step);
        if (step.Round is not null && round == default)
        {
            return;
        }
        EntityId[] boundTo = [.. new[] { part, round }.Where(static one => one != default)];
        rule.Attach(new Attach(who, step.Step.Attach!) { Lasts = Lasts.WithRule, BoundTo = boundTo.Length == 0 ? null : boundTo }, out _)
            .Then((rule, given) => rule.Request(_scenes.KeepGift, new KeepGift(rule.Id, step.Place, given.Use)))
            .IfRefused((rule, why) =>
            {
                if (isAbsent)
                {
                    return;
                }
                if (step.Round is null)
                {
                    LevelScenes.Report(rule, plan, step, why);
                }
                else
                {
                    ReportOnce(rule, plan, step.Place, why, null);
                }
            });
    }
}

[NoAllocation]
internal sealed class InSceneRule(LevelScenes scenes) : Rule<InScene>, IReactTo<Left>, IReactTo<Ended>
{
    private readonly LevelScenes _scenes = scenes;

    protected override Lifetime? GetLifetime(InScene parameters) => Lifetime.UntilDown;

    // What the scene has given them and where its steps are is still as it was. It ends once they are told.
    public void React(RuleContext rule, in Left happened)
    {
        InScene part = Parameters(rule);
        if (part.Role is { } role && _scenes.WaitsWithout(rule.World, part.Run, role) && _scenes.TakePlaceToWait(rule.World, part.Run, role) is { } place)
        {
            rule.Request(_scenes.TellWaits, new SceneWaits(rule.World.Entity, rule.World.GetAttachedBy(part.Run), place));
        }
    }

    public void React(RuleContext rule, in Ended happened) =>
        rule.Request(_scenes.TellLost, new PersonLost(rule.World.Entity, Parameters(rule).Run, rule.Owner, Parameters(rule).Role));
}
