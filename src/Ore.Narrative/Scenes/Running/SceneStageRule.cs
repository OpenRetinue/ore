// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Narrative.Scenes.Planning;
using Ore.Simulation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Commands;
using Ore.Simulation.Definitions;
using Ore.Simulation.Regions;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Things;
using Ore.Simulation.Things.Moving;

namespace Ore.Narrative.Scenes.Running;

[NoAllocation]
internal sealed class SceneStageRule(LevelScenes scenes)
    : Rule<SceneStage, StageState>, IReactTo<Attached>, IReactTo<StageOpens>, IReactTo<StageCloses>, IReactTo<Ended>, IRunEachStep
{
    // To leave costs little, and to come back about ten times as much.
    internal const int MostCheckedInAStep = 8;
    private const int MostMadeInAStep = 4;
    private const int MostSentOffInAStep = 100;
    private const int MostBackInAStep = 8;

    // More than any world is wide.
    private const float EverywhereMeters = 32768;

    private readonly LevelScenes _scenes = scenes;

    public StepPhase Phase => StepPhase.Decisions;

    protected override Lifetime? GetLifetime(SceneStage parameters) => Lifetime.UntilRemoved;

    // Once for each scene with a stage.
    [IgnoreAllocation]
    public void React(RuleContext rule, in Attached happened)
    {
        if (_scenes.GetPlan(Parameters(rule).Scene) is not { } plan || !WorldRegions.AreIn(rule.World))
        {
            return;
        }
        (WorldView world, PlaceOrigin? origin) = (rule.World, Parameters(rule).Origin);
        foreach (Vector3 at in _scenes.FindStagePoints(world, plan, PlaceOf(rule), origin).Distinct())
        {
            rule.Attach(rule.Owner, new KeepsAwake { At = at }, Lasts.WithRule);
        }
    }

    public void Run(RuleContext rule)
    {
        (StagePhase phase, long since, _) = State(rule);
        SceneStage stage = Parameters(rule);
        if (phase == StagePhase.Closing)
        {
            // The party and the nearest have come back in the first.
            if (rule.Tick > since)
            {
                List<StageEntry> entries = EntriesOf(rule);
                HandOver(rule, entries);
                BringBack(rule, entries);
            }
        }
        else if (!rule.World.Exists(stage.Play) || _scenes.GetPlan(stage.Scene) is not { } plan)
        {
            Close(rule);
        }
        else if (phase == StagePhase.Preparing && IsAllReady(rule))
        {
            if (HasGround(rule, stage, plan))
            {
                MakeSome(rule, plan);
            }
        }
        else if (phase == StagePhase.Opening)
        {
            Open(rule, plan, EntriesOf(rule));
        }
        else if (phase == StagePhase.Open && plan.Scene.EmptyStage is not null)
        {
            List<EntityId> found = SceneLists.Of(rule.World).OnStage;
            List<StageEntry> entries = EntriesOf(rule);
            FindWhoGoes(rule.World, plan, _scenes.FindMiddle(rule.World, plan, stage.Origin), entries, isOn: true, null, found);
            if (found.Count > 0)
            {
                SendOff(rule, entries, found);
            }
        }
    }

    // Asked once for each scene.
    [IgnoreAllocation]
    public void React(RuleContext rule, in StageOpens happened)
    {
        if (happened.Stage != rule.Id || State(rule).Phase != StagePhase.Ready || _scenes.GetPlan(Parameters(rule).Scene) is not { } plan)
        {
            return;
        }
        List<StageEntry> entries = EntriesOf(rule);
        if (plan.Scene.EmptyStage is not null)
        {
            foreach (string role in plan.Scene.Roles.Keys.Where(role => !plan.OnlyWatches(role) && !plan.IsActor(role)))
            {
                entries.Add(new(new WeakId(_scenes.FindWho(rule.World, role, Parameters(rule).Activator, PlaceOf(rule))), StagePart.Stays));
            }
        }
        SetState(rule, new(StagePhase.Opening, rule.Tick));
        Open(rule, plan, entries);
    }

    public void React(RuleContext rule, in StageCloses happened)
    {
        if (happened.Stage == rule.Id && State(rule).Phase < StagePhase.Closing)
        {
            Close(rule);
        }
    }

    // Something else has ended it, so nobody would come back later.
    [IgnoreAllocation]
    public void React(RuleContext rule, in Ended happened)
    {
        if (State(rule).Phase != StagePhase.Done)
        {
            List<StageEntry> entries = EntriesOf(rule);
            RemoveActors(rule, entries);
            HandOver(rule, entries);
            foreach (StageEntry entry in entries.Where(static entry => entry.Part == StagePart.SentOff))
            {
                Return(rule, entry.Who);
            }
        }
    }

    // Where the scene goes on after a load, or null.
    private static ScenePlace? PlaceOf(RuleContext rule) =>
        rule.World.Exists(Parameters(rule).Play) && rule.World.GetParameters(Parameters(rule).Play) is PlayScene play ? play.Place : null;

    private List<StageEntry> EntriesOf(RuleContext rule)
    {
        List<StageEntry> entries = SceneLists.Of(rule.World).Stage;
        rule.World.GetList(rule.Id, _scenes.StageEntries, entries);
        return entries;
    }

    // Made when somebody comes or leaves.
    [IgnoreAllocation]
    private void Keep(RuleContext rule, IEnumerable<StageEntry> entries) => rule.Request(_scenes.SetStageEntries, new SetStageEntries(rule.Id, [.. entries]));

    private static bool IsAllReady(RuleContext rule)
    {
        List<EntityId> keepers = SceneLists.Of(rule.World).Attached;
        rule.World.FindRulesAttachedBy(rule.Id, keepers);
        foreach (EntityId keeper in keepers)
        {
            if (rule.World.GetParameters(keeper) is KeepsAwake && !WorldRegions.IsReadyAround(rule.World, keeper))
            {
                return false;
            }
        }
        return true;
    }

    // Whether all can stand where the scene was moved to, a few places in a step. If not, the scene is told.
    private bool HasGround(RuleContext rule, SceneStage stage, ScenePlan plan)
    {
        StageState state = State(rule);
        if (stage.Origin is not { } origin || state.Checked >= plan.StandingPlaces.Count)
        {
            return true;
        }
        if (_scenes.FindWhyNoGround(rule.World, plan, stage.Activator, origin, state.Checked, MostCheckedInAStep) is { } why)
        {
            rule.Request(_scenes.TellStageReady, new StageReady(rule.Owner, stage.Play, why));
        }
        SetState(rule, state with { Checked = state.Checked + MostCheckedInAStep });
        return false;
    }

    // A few entities in a step, once for each scene.
    [IgnoreAllocation]
    private void MakeSome(RuleContext rule, ScenePlan plan)
    {
        List<StageEntry> entries = EntriesOf(rule);
        bool hasRegions = WorldRegions.AreIn(rule.World);
        ScenePlace? place = PlaceOf(rule);
        IReadOnlyList<PlannedActor> actors = LevelScenes.FindActors(plan, place);
        foreach (PlannedActor actor in actors.Skip(entries.Count).Take(MostMadeInAStep))
        {
            // Something else got the name meanwhile, so this waits for as long as the scene does.
            if (rule.World.TryFind(actor.Name, out _))
            {
                break;
            }
            NewEntity made = _scenes.Make(rule.World, actor, place is null ? Parameters(rule).Origin : null);
            made = made with { Rules = [.. made.Rules, new Transient(), .. hasRegions && actor.At is not null ? new RuleParameters[] { new KeepsAwake() } : []] };
            EntityId who = rule.Create(made, Lasts.ByItself);
            rule.Leave(who, staysInVolumes: true, keepsBonds: true).MayBeRefused();
            entries.Add(new(new WeakId(who), StagePart.Actor));
        }
        Keep(rule, entries);
        if (entries.Count >= actors.Count)
        {
            SetState(rule, new(StagePhase.Ready, rule.Tick));
            rule.Request(_scenes.TellStageReady, new StageReady(rule.Owner, Parameters(rule).Play));
        }
    }

    // The farthest leave first if there are too many for a step. The rest leave in the step in which the scene begins.
    [IgnoreAllocation]
    private void Open(RuleContext rule, ScenePlan plan, List<StageEntry> entries)
    {
        WorldView world = rule.World;
        List<EntityId> leaving = [];
        if (plan.Scene.EmptyStage is not null)
        {
            Vector3? middle = _scenes.FindMiddle(world, plan, Parameters(rule).Origin);
            FindWhoGoes(world, plan, middle, entries, isOn: false, _scenes.FindEye(world, plan, Parameters(rule).Activator), leaving);
            if (leaving.Count > MostSentOffInAStep)
            {
                leaving.RemoveRange(0, Math.Max(MostSentOffInAStep, leaving.Count - MostSentOffInAStep));
                SendOff(rule, entries, leaving);
                return;
            }
            AddThings(world, plan, middle, entries, leaving);
        }
        SetState(rule, new(StagePhase.Open, rule.Tick));
        SendOff(rule, entries, leaving);
        foreach (StageEntry entry in entries.Where(static entry => entry.Part == StagePart.Actor))
        {
            Return(rule, entry.Who);
        }
        _scenes.BringProps(rule, plan, Parameters(rule).Activator, Parameters(rule).Origin, PlaceOf(rule));
        rule.Request(_scenes.TellStageOpen, new StageOpen(rule.Owner, Parameters(rule).Play));
    }

    // Asked once, when the scene begins, since what is away starts nothing new.
    [IgnoreAllocation]
    private static void AddThings(WorldView world, ScenePlan plan, Vector3? middle, List<StageEntry> entries, List<EntityId> leaving)
    {
        EmptyStage empty = plan.Scene.EmptyStage!;
        (Vector3 at, float within) = (middle ?? default, empty.Within ?? EverywhereMeters);
        if (empty.Things)
        {
            List<EntityId> found = [];
            world.FindItemsNear(at, within, found);
            foreach (EntityId item in found)
            {
                Add(item);
            }
            world.FindVolumes(at, within, found);
            foreach (EntityId volume in found)
            {
                // Somebody of the scene may stand on a platform.
                if (world.FindParameters<Platform>(volume) is null)
                {
                    Add(volume);
                }
            }
        }
        List<(EntityId What, Vector3 At)> underWay = [];
        Abilities.FindUnderWay(world, underWay);
        foreach ((EntityId what, Vector3 place) in underWay)
        {
            if (Vector3.Distance(place, at) <= within)
            {
                Add(what);
            }
        }

        // What somebody carries goes with them.
        void Add(EntityId what)
        {
            if (!(world.IsVolume(what) && world.GetVolume(what).Carrier != default) && !HasPart(world, plan, entries, what) && !leaving.Contains(what))
            {
                leaving.Add(what);
            }
        }
    }

    // Those without a part whom the stage has to do without, the nearest to a point first, or else to its middle.
    private void FindWhoGoes(WorldView world, ScenePlan plan, Vector3? middle, List<StageEntry> entries, bool isOn, Vector3? from, List<EntityId> found)
    {
        // Nobody's feet are nearer than their surface. The metre more is for the rounding of two distances, since IsBeyond decides.
        float radius = middle is { } at && plan.Scene.EmptyStage!.Within is { } within
            ? MathF.Min(EverywhereMeters, Vector3.Distance(from ?? at, at) + within + 1) : EverywhereMeters;
        world.FindNear(from ?? middle ?? default, radius, found);
        int count = 0;
        for (int index = 0; index < found.Count; index++)
        {
            EntityId who = found[index];
            if (!Stays(world, plan, middle, entries, isOn, who))
            {
                found[count++] = who;
            }
        }
        found.RemoveRange(count, found.Count - count);
    }

    private bool Stays(WorldView world, ScenePlan plan, Vector3? middle, List<StageEntry> entries, bool isOn, EntityId who)
    {
        EmptyStage empty = plan.Scene.EmptyStage!;
        return IsBeyond(world, empty, middle, who)
            || (!empty.Things && world.FindParameters<Blocks>(who) is not null)
            || StageEntry.Has(entries, who, StagePart.Stays)
            || HasPart(world, plan, entries, who)
            // Only what was made during the scene: a pet of before has no part.
            || (isOn && Abilities.TryGetOrigin(world, who, out AbilityOrigin origin) && StageEntry.Has(entries, origin.User, StagePart.Stays))
            || _scenes.IsInAScene(world, who, plan.Scene.Priority);
    }

    private static bool IsBeyond(WorldView world, EmptyStage empty, Vector3? middle, EntityId what) =>
        middle is { } at && world.TryGetPosition(what, out Vector3 place) && Vector3.Distance(place, at) > empty.Within;

    private static bool HasPart(WorldView world, ScenePlan plan, List<StageEntry> entries, EntityId what) => IsNamed(world, plan, what) || IsOfActor(world, entries, what);

    private static bool IsNamed(WorldView world, ScenePlan plan, EntityId what) => world.TryGetName(what, out DefinitionId name) && plan.OnStage.Contains(name);

    private static bool IsOfActor(WorldView world, List<StageEntry> entries, EntityId who) =>
        StageEntry.Has(entries, who, StagePart.Actor) || (world.FindParameters<Transient>(who) is { } passing && entries.Contains(new(passing.Of, StagePart.Actor)));

    // Whom another stage has to do without stays away for that one, or they would come back in the middle of its scene. Those are taken from the entries.
    [IgnoreAllocation]
    private void HandOver(RuleContext rule, List<StageEntry> entries, HashSet<EntityId>? needed = null)
    {
        WorldView world = rule.World;
        List<EntityId> stages = [];
        world.FindRules<SceneStage>(stages);
        foreach (EntityId other in stages)
        {
            if (other == rule.Id || !world.TryGetState(other, out StageState state) || state.Phase is not (StagePhase.Opening or StagePhase.Open)
                || _scenes.GetPlan(((SceneStage)world.GetParameters(other)).Scene) is not { Scene.EmptyStage: not null } plan)
            {
                continue;
            }
            Vector3? middle = _scenes.FindMiddle(world, plan, ((SceneStage)world.GetParameters(other)).Origin);
            List<StageEntry> its = [];
            world.GetList(other, _scenes.StageEntries, its);
            StageEntry[] taken = [.. entries.Where(entry => entry.Part == StagePart.SentOff && world.TryResolve(entry.Who, out EntityId who) && world.KeepsBonds(who) && needed?.Contains(who) != true && !IsLeftBy(world, plan, middle, its, who))];
            if (taken.Length > 0)
            {
                rule.Request(_scenes.SetStageEntries, new SetStageEntries(other, [.. its.Union(taken)]));
                entries.RemoveAll(taken.Contains);
            }
        }
    }

    // Whether a stage lets somebody or something be there. What has no place is only what an ability has still to do.
    private bool IsLeftBy(WorldView world, ScenePlan plan, Vector3? middle, List<StageEntry> entries, EntityId what)
    {
        bool isVolume = world.IsVolume(what);
        if (!isVolume && !world.IsItem(what) && !world.TryGetProjectile(what, out _) && world.TryGetPosition(what, out _))
        {
            return Stays(world, plan, middle, entries, isOn: false, what);
        }
        EmptyStage empty = plan.Scene.EmptyStage!;
        return IsBeyond(world, empty, middle, what)
            || HasPart(world, plan, entries, what)
            || (!empty.Things && (world.IsItem(what) || (isVolume && !Abilities.TryGetOrigin(world, what, out _))));
    }

    // Made when somebody leaves. Whom a journey has brought back is known already.
    [IgnoreAllocation]
    private void SendOff(RuleContext rule, List<StageEntry> entries, List<EntityId> leaving)
    {
        Keep(rule, entries.Union(leaving.Select(static who => new StageEntry(new WeakId(who), StagePart.SentOff))));
        foreach (EntityId who in leaving)
        {
            rule.Leave(who, staysInVolumes: true, keepsBonds: true).MayBeRefused();
        }
    }

    // Whoever has gone on a journey meanwhile is brought back by that.
    private static void Return(RuleContext rule, WeakId sentOff)
    {
        if (rule.World.TryResolve(sentOff, out EntityId who) && rule.World.KeepsBonds(who))
        {
            rule.Return(who).MayBeRefused();
        }
    }

    // Once for each scene.
    [IgnoreAllocation]
    private static void RemoveActors(RuleContext rule, List<StageEntry> entries)
    {
        WeakId[] actors = [.. entries.Where(static entry => entry.Part == StagePart.Actor).Select(static entry => entry.Who)];
        if (actors.Length == 0)
        {
            return;
        }
        List<EntityId> all = [];
        Transience.FindAllOf(rule.World, actors, all);
        foreach (WeakId actor in actors)
        {
            if (rule.World.TryResolve(actor, out EntityId who))
            {
                all.Add(who);
            }
        }
        foreach (EntityId one in all)
        {
            rule.Remove(one);
        }
    }

    // Once for each scene.
    [IgnoreAllocation]
    private void Close(RuleContext rule)
    {
        SceneStage stage = Parameters(rule);
        WorldView world = rule.World;
        List<StageEntry> entries = EntriesOf(rule);
        RemoveActors(rule, entries);
        // What the scene does afterwards needs them, so the other stage sends them off a step later.
        HashSet<EntityId> needed = _scenes.FindNamedAfterwards(world, stage.Scene, stage.Activator);
        needed.RemoveWhere(world.IsVolume);
        HandOver(rule, entries, needed);
        ILookup<bool, EntityId> away = entries.Where(static entry => entry.Part == StagePart.SentOff).Select(entry => world.TryResolve(entry.Who, out EntityId one) ? one : default).Where(who => who != default && world.KeepsBonds(who))
            .ToLookup(_scenes.FindWhoIsBackFirst(world, stage.Scene, stage.Activator));
        Vector3 middle = (_scenes.GetPlan(stage.Scene) is { } plan ? _scenes.FindMiddle(world, plan, stage.Origin) : null) ?? default;
        // Nobody is to enter again what they are in, so volumes come before people.
        foreach (EntityId one in away[true].OrderBy(one => !world.IsVolume(one)))
        {
            Return(rule, new WeakId(one));
        }
        foreach (EntityId one in away[true].Where(one => !world.IsVolume(one)).Take(1))
        {
            middle = world.TryGetPosition(one, out Vector3 place) ? place : middle;
        }
        // A shot flies on once those are there whom it can hit.
        StageEntry[] rest = [.. away[false].OrderBy(who => world.TryGetPosition(who, out Vector3 at) ? Vector3.Distance(at, middle) : float.PositiveInfinity)
            .Select(static who => new StageEntry(new WeakId(who), StagePart.SentOff))];
        BringBack(rule, rest);
    }

    // A few steps after a scene.
    [IgnoreAllocation]
    private void BringBack(RuleContext rule, IReadOnlyList<StageEntry> entries)
    {
        foreach (StageEntry entry in entries.Take(MostBackInAStep))
        {
            Return(rule, entry.Who);
        }
        GoOnClosing(rule, [.. entries.Skip(MostBackInAStep)]);
    }

    private void GoOnClosing(RuleContext rule, StageEntry[] rest)
    {
        SetState(rule, new(rest.Length == 0 ? StagePhase.Done : StagePhase.Closing, rule.Tick));
        if (rest.Length == 0)
        {
            rule.End();
            return;
        }
        Keep(rule, rest);
    }
}
