// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Narrative.Scenes.Planning;
using Ore.Narrative.Scenes.Running;
using Ore.Narrative.Triggers;
using Ore.Simulation;
using Ore.Simulation.Commands;
using Ore.Simulation.Facts;
using Ore.Simulation.Regions;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Things;

namespace Ore.Narrative.Scenes;

/// <summary>The scenes of a game. <see cref="PlayScene"/> or the command <c>play</c> begins one.</summary>
public sealed partial class LevelScenes
{
    /// <summary>Why a scene does not begin that is on.</summary>
    public static readonly Refusal IsOnAlready = new("that scene is on already") { Kind = new("scenes:on_already") };

    /// <summary>Why a scene does not begin that has happened as often as it can.</summary>
    public static readonly Refusal HasHappened = new("that scene has happened already") { Kind = new("scenes:has_happened") };

    internal static readonly Refusal Stopped = new("it was stopped") { Kind = new("scenes:stopped") };

    internal static readonly DefinitionId NoActivatorKind = new("scenes:no-activator");

    private readonly DefinitionCatalog<SceneDefinition> _scenes;
    private readonly DefinitionCatalog<Shot> _shots;
    private readonly DefinitionCatalog<Lighting> _lights;
    private readonly SceneOptions _options;
    private readonly GameCommands _commands;
    private readonly ListKind<SceneCount> _counts;
    private readonly Lazy<Dictionary<DefinitionId, ScenePlan>> _plans;
    private readonly NamedPlaces _places;

    internal LevelScenes(
        DefinitionCatalog<SceneDefinition> scenes, DefinitionCatalog<Shot> shots, DefinitionCatalog<Lighting> lights, SceneOptions options, GameSetup setup, Func<SceneDefinition, ScenePlan> plan, ConditionKind holds, ConditionKind camera, ListKind<SceneCount> counts, ListKind<StageEntry> stageEntries, ListKind<ShownStep> shownSteps, ListKind<SceneGift> gifts)
    {
        (_scenes, _shots, _lights, _options, Names, _commands, _counts) = (scenes, shots, lights, options, setup.Facts, setup.Commands, counts);
        (Holds, Camera) = (holds, camera);
        _places = new(options.Levels);
        _plans = new(() => scenes.All.ToDictionary(scene => scene.Id, plan));
        SkipOperation = new SkipOperation(this);
        Counts = new CountSceneOperation(counts);
        (StageEntries, SetStageEntries) = (stageEntries, new SetStageEntriesOperation(stageEntries));
        (ShownSteps, Show, ShowAgain) = (shownSteps, new ShowStepOperation(this), new ShowAgainOperation(shownSteps));
        (Gifts, KeepGift) = (gifts, new KeepGiftOperation(gifts));
    }

    /// <summary>Lets somebody skip a scene. It ends at once, and what it does afterwards is done.</summary>
    public Operation<SkipScene, SkipScene> Skip => SkipOperation;

    /// <summary>Breaks a scene off.</summary>
    public TellOperation<StopScene> Stop { get; } = new(static stop => stop.World);

    internal SkipOperation SkipOperation { get; }

    internal CountSceneOperation Counts { get; }

    internal ListKind<StageEntry> StageEntries { get; }

    internal SetStageEntriesOperation SetStageEntries { get; }

    /// <summary>What a scene at work shows, see <see cref="ShownStep"/>.</summary>
    internal ListKind<ShownStep> ShownSteps { get; }

    internal ShowStepOperation Show { get; }

    internal ShowAgainOperation ShowAgain { get; }

    /// <summary>What lasts with a scene at work, see <see cref="SceneGift"/>.</summary>
    internal ListKind<SceneGift> Gifts { get; }

    internal KeepGiftOperation KeepGift { get; }

    internal TellOperation<StepsEnded> TellStepsEnded { get; } = new(static told => told.World);

    internal TellOperation<PersonLost> TellLost { get; } = new(static told => told.World);

    internal TellOperation<SceneWaits> TellWaits { get; } = new(static told => told.World);

    internal TellOperation<StepDone> TellStepDone { get; } = new(static told => told.World);

    internal TellOperation<LineEnded> TellLineEnded { get; } = new(static told => told.World);

    internal TellOperation<StepAttaches> TellAttaches { get; } = new(static told => told.World);

    internal TellOperation<RoundBegins> TellRound { get; } = new(static told => told.World);

    internal TellOperation<CompanySetsOut> TellSetsOut { get; } = new(static told => told.World);

    internal TellOperation<FailedInRound> TellFailedInRound { get; } = new(static told => told.World);

    internal TellOperation<StepReturnsCamera> TellReturnsCamera { get; } = new(static told => told.World);

    internal TellOperation<CameraReturned> TellCameraReturned { get; } = new(static told => told.World);

    internal TellOperation<MomentSaid> TellMomentSaid { get; } = new(static told => told.World);

    internal TellOperation<MomentCame> TellMoment { get; } = new(static told => told.World);

    internal TellOperation<RoleReleased> TellReleased { get; } = new(static told => told.World);

    internal TellOperation<RoleWanted> TellWanted { get; } = new(static told => told.World);

    internal TellOperation<RoleAnswered> TellAnswered { get; } = new(static told => told.World);

    internal TellOperation<SignalCame> TellSignal { get; } = new(static told => told.World);

    internal TellOperation<DoAfterwards> TellAfterwards { get; } = new(static told => told.World);

    internal TellOperation<StageReady> TellStageReady { get; } = new(static told => told.World);

    internal TellOperation<StageOpens> TellStageOpens { get; } = new(static told => told.World);

    internal TellOperation<StageOpen> TellStageOpen { get; } = new(static told => told.World);

    internal TellOperation<StageCloses> TellStageCloses { get; } = new(static told => told.World);

    internal TellOperation<SceneEnded> TellEnded { get; } = new(static told => told.World);

    internal FactNames Names { get; }

    /// <summary>The claim on everybody whom a scene holds.</summary>
    public ConditionKind Holds { get; }

    /// <summary>The claim on the camera of a group, or of somebody without one.</summary>
    internal ConditionKind Camera { get; }

    /// <summary>Whether a scene is on, also while it waits for somebody.</summary>
    [NoAllocation]
    public static bool IsOn(WorldView world, DefinitionId scene)
    {
        ArgumentNullException.ThrowIfNull(world);
        List<EntityId> found = SceneLists.Of(world).Found;
        world.FindStack(world.Entity, StackOf(scene), found);
        return found.Count > 0;
    }

    /// <summary>How often a scene has happened. One that was broken off counts as it says.</summary>
    [NoAllocation]
    public int CountOf(WorldView world, DefinitionId scene)
    {
        ArgumentNullException.ThrowIfNull(world);
        List<SceneCount> counts = SceneLists.Of(world).Counts;
        world.GetList(world.Entity, _counts, counts);
        for (int index = 0; index < counts.Count; index++)
        {
            if (IsCountOf(counts[index], scene))
            {
                return counts[index].Times;
            }
        }
        return 0;
    }

    /// <summary>Finds all scenes that are on, also those that wait for somebody.</summary>
    public void FindRunning(WorldView world, ICollection<RunningScene> found)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(found);
        List<EntityId> plays = [];
        world.FindRules<PlayScene>(plays);
        List<EntityId> lines = [];
        world.FindRules<SceneLine>(lines);
        foreach (EntityId id in plays)
        {
            PlayScene play = (PlayScene)world.GetParameters(id);
            List<SceneMember> cast = [];
            List<RunningStep> steps = [];
            Refusal? why = null;
            if (world.TryGetState(id, out PlayState state) && state.Run is { } running && world.TryResolve(running, out EntityId run))
            {
                AddCast(world, run, cast);
                ScenePlan? plan = PlanOf(world, run);
                foreach (EntityId one in lines)
                {
                    SceneLine line = (SceneLine)world.GetParameters(one);
                    if (line.Run == run && world.TryGetState(one, out LineState at) && plan?.GetLine(line.Line) is { Count: > 0 } all)
                    {
                        PlannedStep step = all[Math.Min(at.Index, all.Count - 1)];
                        // Nothing has begun of an entry that awaits its begin.
                        if (step.Kind != StepKind.Await)
                        {
                            steps.Add(new RunningStep(plan.SourceOf(step), step.Step, at.Since) { Actors = step.Action?.Command?.Actors ?? [] });
                        }
                    }
                }
            }
            else if (GetPlan(play.Scene) is { } plan)
            {
                why = FindWhyNotReady(world, plan, state) ?? FindCast(plan, world, play.Activator, cast, place: play.Place) ?? (plan.NeedsStage ? NotReady : null);
            }
            found.Add(new RunningScene(play.Scene, why, cast.ToDictionary(static one => one.Role, static one => one.Who), steps));
        }
        List<EntityId> waiting = [];
        world.FindRules<PlayAgain>(waiting);
        foreach (EntityId id in waiting)
        {
            PlayAgain again = (PlayAgain)world.GetParameters(id);
            List<SceneMember> cast = [];
            Refusal? why = GetPlan(again.Scene) is { } plan ? FindCast(plan, world, WhoSetOff(world, id), cast, place: PlaceOf(plan, again)) : null;
            found.Add(new RunningScene(again.Scene, why ?? WaitsForPeople, cast.ToDictionary(static one => one.Role, static one => one.Who), []));
        }
    }

    private static readonly Refusal WaitsForPeople = new("it waits for its people") { Kind = new("scenes:waits") };

    // A save holds the text of the id, and an id is the same in any case.
    internal static bool IsCountOf(SceneCount count, DefinitionId scene) => string.Equals(count.Scene, scene.Value, StringComparison.OrdinalIgnoreCase);

    internal static StackId StackOf(DefinitionId scene) => Stacks.GetOrAdd(scene.Value, static name => new StackId($"narrative:scene:{name}"));

    /// <summary>Who has set off a scene that is on, or the default for nobody.</summary>
    /// <param name="world">The world.</param>
    /// <param name="play">The <see cref="PlayScene"/> or the <see cref="PlayAgain"/>.</param>
    [NoAllocation]
    internal static EntityId WhoSetOff(WorldView world, EntityId play) => world.GetParameters(play) is PlayScene scene ? scene.Activator
        : world.TryGetState(play, out PlayAgainState state) && world.TryResolve(state.Who, out EntityId same) ? same
        : ((PlayAgain)world.GetParameters(play)).Activator is { } name && world.TryFind(name, out EntityId who) ? who : default;

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, StackId> Stacks = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The kind of the refusal of a rule whose owner is away.</summary>
    internal static readonly DefinitionId AwayKind = new("ore:owner-away");

    /// <summary>The kind of the refusal of a step whose people another scene has taken after this one had let them go.</summary>
    internal static readonly DefinitionId InAnotherSceneKind = new("scenes:in-another");

    internal static readonly Refusal Threw = new("it has thrown an exception") { Kind = new("scenes:exception") };

    internal static void Report(RuleContext rule, ScenePlan plan, PlannedStep step, Refusal why)
    {
        string does = step.Action?.Command is { } command ? $", '{step.Step.Command}' ({string.Join(", ", command.Names)})" : "";
        string message = $"The scene '{plan.Scene.Id}' at {plan.SourceOf(step)}{does}: {why.Reason}.";
        if (why.Kind == AwayKind || why.Kind == InAnotherSceneKind)
        {
            rule.Inform(message);
        }
        else
        {
            rule.Warn(message);
        }
    }

    /// <summary>The line that does the round in which a step is, or the default for none.</summary>
    [NoAllocation]
    internal static EntityId FindRound(WorldView world, EntityId run, PlannedStep step)
    {
        if (step.Round is null)
        {
            return default;
        }
        List<EntityId> lines = SceneLists.Of(world).Lines;
        FindLines(world, run, lines);
        foreach (EntityId line in lines)
        {
            if (((SceneLine)world.GetParameters(line)).Line == step.Round)
            {
                return line;
            }
        }
        return default;
    }

    /// <summary>Finds the lines of a scene at work in the order of attachment: that of the scene, and those that a line has begun.</summary>
    [NoAllocation]
    internal static void FindLines(WorldView world, EntityId run, List<EntityId> found)
    {
        found.Clear();
        AddLines(world, run, found);
        for (int index = 0; index < found.Count; index++)
        {
            AddLines(world, found[index], found);
        }
        found.Sort(static (one, other) => one == other ? 0 : one.WasCreatedBefore(other) ? -1 : 1);
    }

    [NoAllocation]
    private static void AddLines(WorldView world, EntityId by, List<EntityId> found)
    {
        List<EntityId> attached = SceneLists.Of(world).Attached;
        world.FindRulesAttachedBy(by, attached);
        foreach (EntityId rule in attached)
        {
            if (world.GetParameters(rule) is SceneLine)
            {
                found.Add(rule);
            }
        }
    }

    /// <summary>What the scope of a scene at work has beside the roles: the rule that runs it.</summary>
    internal const string OwnScene = "scene of moment";

    internal bool HasCome(FactScope scope, SceneMoment moment) =>
        PlanOf(scope.World, scope[OwnScene]) is { } plan && scope.World.TryGetState(scope[OwnScene], out RunState run)
        && (run.Moments & UInt128.One << plan.NumberOfMoment(moment.Id.Value)) != 0;

    internal float ReportsWaitAfter => _options.ReportsWaitAfter;

    /// <summary>Plans all scenes while the game loads, which would hold up the step that begins the first one.</summary>
    internal IEnumerable<ContentProblem> Prepare(ContentCatalog content)
    {
        ScenePlan[] playing = [.. _plans.Value.Values.Where(static plan => plan.Timelines.Count > 0)];
        if (playing.Length > 0)
        {
            Dictionary<DefinitionId, FoundValue<SceneDefinition>> scenes = content.FindAll<SceneDefinition>().ToDictionary(static one => one.Value.Id);
            Dictionary<DefinitionId, FoundValue<TimelineDefinition>> timelines = content.FindAll<TimelineDefinition>().ToDictionary(static one => one.Value.Id);
            foreach (ScenePlan plan in playing)
            {
                plan.KeepSources((timeline, path) => TextOf(timeline is { } id ? timelines[id].Problem("", path[1..]) : scenes[plan.Scene.Id].Problem("", path[1..])));
            }
        }
        return [];

        static string TextOf(ContentProblem at) => $"{at.Path}({at.Line})";
    }

    internal ScenePlan? GetPlan(DefinitionId id) => _plans.Value.GetValueOrDefault(id);

    internal SceneDefinition? Find(DefinitionId id) => _scenes.TryGet(id, out SceneDefinition? found) ? found : null;

    /// <summary>The plan of a scene at work, or null if it is gone.</summary>
    internal ScenePlan? PlanOf(WorldView world, EntityId run) =>
        world.Exists(run) && world.GetParameters(run) is RunScene parameters ? GetPlan(parameters.Scene) : null;

    internal static EntityId ActivatorOf(WorldView world, EntityId run) => world.Exists(run) ? ((RunScene)world.GetParameters(run)).Activator : default;

    /// <summary>Whether a scene does without a role for now, see <see cref="RunState.Free"/>.</summary>
    [NoAllocation]
    internal static bool IsFree(WorldView world, EntityId run, ScenePlan plan, string role) =>
        plan.NumberOfRole(role) is >= 0 and int number && world.TryGetState(run, out RunState state) && (state.Free & UInt128.One << number) != 0;

    /// <summary>Whether a step has let the group go that the scene had under control.</summary>
    [NoAllocation]
    internal static bool IsControlBack(WorldView world, EntityId run, ScenePlan plan) => plan.Scene.TakesControl is { } role && IsFree(world, run, plan, role);

    /// <summary>Whether a scene is on and one of its plays can be skipped now.</summary>
    [NoAllocation]
    internal bool CanBeSkipped(WorldView world, DefinitionId scene)
    {
        if (GetPlan(scene) is not { } plan)
        {
            return false;
        }
        List<EntityId> found = SceneLists.Of(world).Found;
        world.FindStack(world.Entity, StackOf(scene), found);
        for (int index = 0; index < found.Count; index++)
        {
            if (world.GetParameters(found[index]) is PlayScene && CanBeSkipped(world, plan, found[index]))
            {
                return true;
            }
        }
        return false;
    }

    [NoAllocation]
    internal static bool CanBeSkipped(WorldView world, ScenePlan plan, EntityId play) =>
        plan.Scene.Skippable ?? (plan.Scene.EmptyStage is not null || (plan.Scene.TakesControl is not null
            && !(world.TryGetState(play, out PlayState state) && state.Run is { } running && world.TryResolve(running, out EntityId run) && IsControlBack(world, run, plan))));

    /// <summary>How many plays of a scene are on that others have set off, since they count only at their end.</summary>
    [NoAllocation]
    internal static int CountOfOthers(WorldView world, SceneDefinition scene, EntityId activator)
    {
        if (!scene.PerActivator)
        {
            return 0;
        }
        List<EntityId> found = SceneLists.Of(world).Found;
        world.FindStack(world.Entity, StackOf(scene.Id), found);
        int count = 0;
        for (int index = 0; index < found.Count; index++)
        {
            count += WhoSetOff(world, found[index]) != activator ? 1 : 0;
        }
        return count;
    }
}
