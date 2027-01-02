// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Globalization;
using System.Numerics;
using System.Text.Json;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Simulation;
using Ore.Simulation.Commands;
using Ore.Simulation.Definitions;
using Ore.Simulation.Facts;
using Ore.Simulation.Staging;
using Ore.Simulation.Things;

namespace Ore.Narrative.Scenes.Planning;

internal enum StepKind
{
    Action,
    Attach,
    Wait,

    /// <summary>Changes only what is seen, see <see cref="PlannedStep.Channel"/>.</summary>
    Show,
    CameraReturns,
    Until,
    Signal,
    Moment,
    UntilMoment,
    Release,
    Hold,
    All,
    First,
    Timeline,

    /// <summary>Waits until a command has to be given to count in time.</summary>
    Await,

    /// <summary>Goes on with the next step if the condition holds, and otherwise elsewhere.</summary>
    Branch,
    Jump,
    Repeat,
}

/// <summary>What a step changes that only shows. A step counts until the next one in the same channel.</summary>
internal enum SceneChannel
{
    Camera,
    Fade,
    Light,
    Gaze,
    Reach,
    Lamp,
    Audio,
    AudioLevel,
    Script,
}

/// <summary>A step in a line. Branches lie one after the other in it.</summary>
internal sealed record PlannedStep(StepKind Kind, string Place, SceneStep Step)
{
    private const string InRound = ".repeat";

    // Nearly every scene has a step at the same place, so all of them share its name.
    public string Place { get; } = string.Intern(Place);

    /// <summary>The line that does the round in which it is, or null for a step that does not repeat.</summary>
    public string? Round { get; } = Place.LastIndexOf(InRound + "[", StringComparison.Ordinal) is >= 0 and int at ? string.Intern(Place[..(at + InRound.Length)]) : null;

    /// <summary>Whether it holds somebody, attaches something to them or names them in its command, other than to send them away.</summary>
    [NoAllocation]
    public bool IsAbout(string role) => Step.Hold == role || Step.To == role || (Action?.Command is { } command && IsAmong(command.Names, role) && !IsAmong(command.Leaving, role));

    /// <summary>Whether it is left out while nobody has a role, since it reads or changes a fact of theirs.</summary>
    [NoAllocation]
    public bool IsLeftOutWithout(string role) => Action is { } action && IsAmong(action.Roles, role) && !(action.Command is { } command && IsAmong(command.Leaving, role));

    private static bool IsAmong(IReadOnlyList<string> names, string name)
    {
        for (int index = 0; index < names.Count; index++)
        {
            if (names[index] == name)
            {
                return true;
            }
        }
        return false;
    }

    private const string InEntry = ".timeline.entries[";

    /// <summary>Whether it is in an entry of a timeline.</summary>
    public bool IsInTimeline { get; } = Place.Contains(InEntry, StringComparison.Ordinal);

    /// <summary>Whether it is in a round of a step that repeats, also deeper inside.</summary>
    public bool IsIn(PlannedStep repeat) => Place.StartsWith(repeat.Place + InRound + "[", StringComparison.Ordinal);

    /// <summary>What it changes that only shows, or null for another step.</summary>
    public SceneChannel? Channel { get; } = Kind != StepKind.Show ? null : Step.Look is not null ? SceneChannel.Camera : Step.Fade is not null ? SceneChannel.Fade : Step.Light is not null ? SceneChannel.Light : Step.Gaze is not null ? SceneChannel.Gaze : Step.ReachFor is not null ? SceneChannel.Reach : Step.Lamp is not null ? SceneChannel.Lamp : Step.Audio is not null ? SceneChannel.Audio : Step.AudioLevel is not null ? SceneChannel.AudioLevel : SceneChannel.Script;

    /// <summary>Whether only whoever has the camera of the scene sees what it changes.</summary>
    public bool IsForCamera => Channel is SceneChannel.Camera or SceneChannel.Fade or SceneChannel.Light;

    /// <summary>Whether it takes the place of an earlier step in its channel. A gaze or a reach does so only for all people and hands of that one, a lamp or a sound only for that of its name, a script only for that of its name on the same person, and a level of sounds only for all kinds of that one.</summary>
    public bool Replaces(PlannedStep before)
    {
        for (int index = 0; index < before.Step.Aim?.Who.Count; index++)
        {
            if (Step.Aim?.Who.Contains(before.Step.Aim.Who[index]) != true)
            {
                return false;
            }
        }
        if (before.Step.AudioLevel is { } level && Step.AudioLevel is { } next && !level.Of.All(next.Of.Contains))
        {
            return false;
        }
        return Channel == before.Channel && Step.Lamp?.Name == before.Step.Lamp?.Name && Step.Audio?.Name == before.Step.Audio?.Name && Step.Script?.Name == before.Step.Script?.Name && Step.Script?.Who == before.Step.Script?.Who
            && (before.Step.ReachFor is not { } reach
                || ((Step.ReachFor!.Uses(ReachHand.Right) || !reach.Uses(ReachHand.Right)) && (Step.ReachFor.Uses(ReachHand.Left) || !reach.Uses(ReachHand.Left))));
    }

    public PlannedAction? Action { get; init; }

    public Condition? Condition { get; init; }

    /// <summary>How likely a branch goes on with the next step if its condition holds, or null for always.</summary>
    public Formula? Chance { get; init; }

    /// <summary>The roles that its condition and its chance read.</summary>
    public IReadOnlyList<string> ConditionRoles { get; init; } = [];

    /// <summary>The lines that it starts.</summary>
    public IReadOnlyList<string> Lines { get; init; } = [];

    /// <summary>What is due in the timeline that it plays, in the order of the time.</summary>
    public IReadOnlyList<Due> Due { get; init; } = [];

    /// <summary>The second of the timeline at which its command counts, or null for one that says nothing of it.</summary>
    public float? CountsAt { get; init; }

    /// <summary>The number of what it attaches, of what it shows, of the signal that it waits for, of the moment that it says, of the step that repeats, or of the role that it lets go or holds.</summary>
    public int Number { get; init; }

    /// <summary>Where a jump goes, and a branch if its condition does not hold.</summary>
    public int Target { get; init; }

    /// <summary>What the camera shows, or for a gaze, a reach or a lamp where it goes. Null for another step or if there is a fault.</summary>
    public PlannedView? View { get; init; }

    /// <summary>Where its flight begins, or null for where the camera is.</summary>
    public PlannedView? ViewAtStart { get; init; }

    /// <summary>What its flight passes.</summary>
    public IReadOnlyList<PlannedView> ViewsOnTheWay { get; init; } = [];

    /// <summary>The places of a script.</summary>
    public IReadOnlyList<PlannedPlace> Places { get; init; } = [];

    /// <summary>The roles and things in what the camera shows and from where, or in a gaze, a reach, a lamp or a script.</summary>
    public IReadOnlyList<string> NamesInView { get; init; } = [];

    /// <summary>What is wrong with a place of the camera, of a gaze, of a reach, of a lamp or of a script, or null.</summary>
    public string? FaultOfView { get; init; }

    /// <summary>The arguments of its command, or the places of the camera, of a gaze, of a reach or of a lamp, that are where somebody was at a moment, with the numbers under which the scene keeps those places.</summary>
    public IReadOnlyList<(string Argument, int Kept)> KeptArguments { get; init; } = [];

    /// <summary>The number of the kept place that an argument is, or null.</summary>
    public int? KeptAs(string? argument) => KeptArguments.Where(one => one.Argument == argument).Select(static one => (int?)one.Kept).FirstOrDefault();

    /// <summary>The command for which it waits, or null for one with a place that a moment keeps, which is given at its <c>effectTime</c>.</summary>
    public PreparedCommand? Awaited { get; init; }

    /// <summary>Whom its command moves, or null for nobody.</summary>
    public CommandMovement? Movement { get; init; }

    /// <summary>What puts whoever failed to walk to their goal, or null.</summary>
    public PlannedAction? Put { get; init; }

    /// <summary>Whether it is the part of one of several who do the same, in a line of its own.</summary>
    public bool IsOfOne { get; init; }

    /// <summary>Those who set out together with it, or null.</summary>
    public PlannedCompany? Company { get; init; }

    /// <summary>The number of the moment that ends it, or null for none.</summary>
    public int? EndsAt { get; init; }

    public float? Limit => Step.NoLimit ? null
        : Step.Within ?? (Kind == StepKind.Hold ? Waits : Action is null ? DefaultLimit : EndsAt is null ? Action.Command?.Limit : null);

    /// <summary>For how many seconds the scene waits for its people.</summary>
    public float? Waits { get; init; }

    private const float DefaultLimit = 30;
}

/// <summary>A place of a script.</summary>
/// <param name="Name">What the script calls it.</param>
/// <param name="Place">Where it is.</param>
/// <param name="Kept">The number of the kept place that it is, or null.</param>
internal sealed record PlannedPlace(string Name, WrittenPlace Place, int? Kept);

/// <summary>A step in which several go to one place and keep their places to each other.</summary>
/// <param name="Who">Their roles.</param>
/// <param name="Places">The numbers under which the scene keeps the place to which each of them goes.</param>
/// <param name="Goal">Where the first goes.</param>
/// <param name="KeptGoal">The number of the kept place that it is, or null.</param>
internal sealed record PlannedCompany(IReadOnlyList<string> Who, IReadOnlyList<int> Places, WrittenPlace Goal, int? KeptGoal);

/// <summary>Somebody whom a scene makes for a role.</summary>
/// <param name="Name">The role, which is their name in the world.</param>
/// <param name="What">What they are, or null for a prop that stands for what somebody wears.</param>
/// <param name="At">Where they stand at the beginning, or null for a prop.</param>
/// <param name="Facing">How they face there.</param>
internal sealed record PlannedActor(DefinitionId Name, EntityDefinition? What, WrittenPlace? At, float Facing);

/// <summary>A point of a scene at which somebody has to stand.</summary>
/// <param name="Who">Their role.</param>
/// <param name="At">The point.</param>
/// <param name="What">What an actor of the scene is, or null for somebody who is there without it.</param>
/// <param name="Step">The step that takes them there, or null for where an actor begins.</param>
internal sealed record StandingPlace(string Who, WrittenPlace At, EntityDefinition? What, PlannedStep? Step);

/// <summary>A scene, laid out for running.</summary>
internal sealed class ScenePlan
{
    public const string Main = "steps";

    /// <summary>In <c>to</c>: everybody whom <see cref="SceneDefinition.TakesControl"/> holds.</summary>
    public const string Controlled = "controlled";

    private readonly Dictionary<string, IReadOnlyList<PlannedStep>> _lines = new(StringComparer.Ordinal);
    private readonly List<DefinitionId> _signals = [];
    private readonly List<string> _moments = [];
    private readonly List<string> _roles;
    private readonly Dictionary<string, DefinitionId> _ids;
    private readonly List<PlannedStep> _attaching = [];
    private readonly List<PlannedStep> _showing = [];
    private readonly List<PlannedStep> _repeating = [];
    private readonly List<PlannedTimeline> _timelines = [];
    private readonly List<KeptPlace> _kept = [];
    private readonly LastMovements _movements = new();
    private readonly FactNames _names;
    private readonly GameCommands _commands;
    private readonly DefinitionCatalog<Shot> _shots;
    private readonly Lazy<ulong> _fingerprint;
    private IReadOnlyDictionary<string, string> _sources = new Dictionary<string, string>();
    private readonly Levels _levels;

    public ScenePlan(SceneDefinition scene, FactNames names, GameCommands commands, Levels levels, DefinitionCatalog<Shot> shots)
    {
        Scene = scene;
        _roles = [.. scene.Roles.Keys];
        _ids = _roles.ToDictionary(static role => role, static role => DefinitionId.TryCreate(role, out DefinitionId id) ? id : default);
        (_names, _commands, _levels, _shots) = (names, commands, levels, shots);
        List<PlannedStep> main = [];
        AddAll(scene.Steps, Main, main, null);
        _lines.Add(Main, main);
        Rounds = [.. _repeating.Select(repeat => (
            Steps.Where(step => step.IsIn(repeat)).SelectMany(MomentsSaidBy).Aggregate(UInt128.Zero, static (all, moment) => all | UInt128.One << moment),
            _attaching.Where(step => step.IsIn(repeat)).Aggregate(0ul, static (all, step) => all | 1ul << step.Number)))];
        LastMovements = [.. _movements.Find().Select(movement => movement with { Put = PlanPut(movement.Step) })];
        Afterwards = [.. scene.Afterwards.Select(action => new PlannedAction(action, names, commands, levels, Controlled))];
        AsksForMoments = Steps.Any(static step => step.ConditionRoles.Contains(LevelScenes.OwnScene) || step.Action?.Roles.Contains(LevelScenes.OwnScene) == true);
        HeldBySteps = [.. scene.Roles.Keys.Where(role => Steps.Any(step => step.Step.Hold == role))];
        HeldLater = [.. HeldBySteps.Where(role => !scene.Roles[role].Held)];
        Actors = [.. scene.Roles.Where(static role => role.Value.IsMade).Select(role => new PlannedActor(new(role.Key), role.Value.What?.Definition, IsProp(role.Key) ? null : WrittenPlace.FromPoint(role.Value.At!.Value), role.Value.Facing))];
        Middle = scene.EmptyStage?.At is { } middle ? WrittenPlace.FromPoint(middle) : null;
        StagePlaces = [.. Actors.Select(static actor => actor.At).Append(Middle).OfType<WrittenPlace>()];
        StandingPlaces = scene.Origin is null ? [] : [
            .. Actors.Where(static actor => actor.At is not null).Select(static actor => new StandingPlace(actor.Name.Value, actor.At!, actor.What, null)),
            .. from step in Steps
               where step.Movement is not null
               let goal = GoalOf(step.Step, step.Movement)
               where goal?.Form == PlaceForms.Point
               from who in step.Step.GetWho(step.Movement!.Who)
               select new StandingPlace(who, goal, scene.Roles.GetValueOrDefault(who)?.What?.Definition, step)];
        PropsAtStart = [.. scene.Roles.Where(role => IsProp(role.Key) && (role.Value.On is not null || role.Value.At is not null)).Select(role => (role.Key, Plan(NewBring(role.Key, role.Value))))];
        OnStage = scene.EmptyStage is null ? new HashSet<DefinitionId>() : new HashSet<DefinitionId>(scene.Roles.Keys.Where(role => !OnlyWatches(role)).Concat(Steps.SelectMany(NamesIn))
            .Select(static name => DefinitionId.TryCreate(name, out DefinitionId id) ? id : default).Where(static id => id != default));
        RequiredRoles = [.. scene.Roles.Where(role => !role.Value.Optional && !OnlyWatches(role.Key)).Select(role => role.Key)];
        _fingerprint = new(FindFingerprint);
    }

    public SceneDefinition Scene { get; }

    /// <summary>The same for as long as the numbers of its steps, roles, signals and moments mean the same, so that a place in it that a save keeps still holds. Another wait or goal changes nothing.</summary>
    public ulong Fingerprint => _fingerprint.Value;

    /// <summary>Whether it waits while somebody it needs is away.</summary>
    public bool WaitsWhileAway => Scene.WhileAway == SceneWhileAway.Waits;

    /// <summary>The roles without whom the scene is broken off, or waits.</summary>
    public IReadOnlyList<string> RequiredRoles { get; }

    /// <summary>Whom the scene makes for its roles.</summary>
    public IReadOnlyList<PlannedActor> Actors { get; }

    /// <summary>The middle of the empty stage, or null for everywhere or if there is none.</summary>
    public WrittenPlace? Middle { get; }

    /// <summary>The places that have to be there before the scene can begin.</summary>
    public IReadOnlyList<WrittenPlace> StagePlaces { get; }

    /// <summary>Where people have to stand, to see whether the scene can be played where it is moved to. Empty for one without an <see cref="SceneDefinition.Origin"/>.</summary>
    public IReadOnlyList<StandingPlace> StandingPlaces { get; }

    /// <summary>What <see cref="FactScope.Origin"/> is for the places of the scene, or null if it is played where it was written.</summary>
    /// <param name="to">That of <see cref="PlayScene.Origin"/>.</param>
    public PlaceOrigin? FindOrigin(PlaceOrigin? to) => to is { } there ? Scene.Origin?.MovedTo(there) : null;

    /// <summary>What puts the props where they are at the beginning, by their roles.</summary>
    public IReadOnlyList<(string Role, PlannedAction Bring)> PropsAtStart { get; }

    /// <summary>Whether something has to be prepared before the first step.</summary>
    public bool NeedsStage => Actors.Count > 0 || Scene.EmptyStage is not null;

    /// <summary>With an empty stage: the roles and things that stay on it, since a step names them.</summary>
    public IReadOnlySet<DefinitionId> OnStage { get; }

    /// <summary>Whether the scene makes whoever has a role.</summary>
    public bool IsActor(string role) => Scene.Roles.TryGetValue(role, out SceneRole? settings) && settings.IsMade;

    /// <summary>Whether a role is a prop, which the scene makes, and which has no body.</summary>
    public bool IsProp(string role) => Scene.Roles.TryGetValue(role, out SceneRole? settings) && (settings.StandsFor is not null || (settings.What is { } what && StagedProps.CanBeProp(what.Definition)));

    /// <summary>Whether a condition or a chance in it reads what the scene itself knows, see <see cref="LevelScenes.OwnScene"/>.</summary>
    public bool AsksForMoments { get; }

    /// <summary>The roles that a step holds. Whoever has one then can be somebody else than at the start, or the same one made anew.</summary>
    public IReadOnlyList<string> HeldBySteps { get; }

    /// <summary>Those of them that are free until then, and may be missing before.</summary>
    public IReadOnlyList<string> HeldLater { get; }

    /// <summary>Whether the scene does without a role, and false for what is no role of it.</summary>
    public bool IsOptional(string role) => Scene.Roles.TryGetValue(role, out SceneRole? settings) && settings.Optional;

    /// <summary>A role as the name of a thing of a level.</summary>
    public DefinitionId IdOf(string role) => _ids[role];

    /// <summary>The number of a role, or -1 if there is none.</summary>
    public int NumberOfRole(string role) => _roles.IndexOf(role);

    /// <summary>The number of a moment that a step says, however its case is written, as for every id in a condition.</summary>
    public int NumberOfMoment(string moment)
    {
        for (int index = 0; index < _moments.Count; index++)
        {
            if (string.Equals(_moments[index], moment, StringComparison.OrdinalIgnoreCase))
            {
                return index;
            }
        }
        throw new ArgumentException($"No step says the moment '{moment}'.", nameof(moment));
    }

    public string RoleAt(int number) => _roles[number];

    public IReadOnlyList<PlannedAction> Afterwards { get; }

    /// <summary>Where those are at the end whom timelines move, for a scene that is skipped, in the order in which they are put there.</summary>
    public IReadOnlyList<LastMovement> LastMovements { get; }

    /// <summary>The actors to whom or with whom somebody else goes in <see cref="LastMovements"/>, also by way of another actor.</summary>
    /// <param name="held">The roles that the scene held.</param>
    public IReadOnlySet<string> FindActorsNeeded(IReadOnlyList<string> held)
    {
        HashSet<string> needed = [];
        // Whoever goes to somebody comes after them.
        foreach (LastMovement movement in LastMovements.Reverse())
        {
            if (movement.Who.Any(who => held.Contains(who) && (!IsActor(who) || needed.Contains(who))))
            {
                needed.UnionWith(movement.Goal.Names.Concat(movement.Who).Where(IsActor));
            }
        }
        return needed;
    }

    /// <summary>Puts those where their last movement leads whom the scene held.</summary>
    /// <param name="movement">One of <see cref="LastMovements"/>.</param>
    /// <param name="held">The roles that it held.</param>
    /// <param name="places">The places that the scene has kept. For a moment that has not come it is where that person is now.</param>
    public static IEnumerable<PlannedAction> PutAfter(LastMovement movement, IReadOnlyList<string> held, string? places)
    {
        (string Who, Vector3? Point)[] all = [.. movement.Who.Select((who, index) => (who, PointOf(places, movement.Places?[index]))).Where(one => held.Contains(one.who))];
        return all.All(static one => one.Point is not null) ? all.Select(one => PutAt(movement.Put!.Without(who => who != one.Who), one.Point))
            : [PutAt(movement.Put!.Without(who => !all.Any(one => one.Who == who)), PointOf(places, movement.Kept))];
    }

    /// <summary>What puts whoever failed to walk to their goal.</summary>
    public static PlannedAction? PutOf(PlannedStep step, string? places) =>
        step is { IsOfOne: true, Put: { } put } ? PutAt(put, PointOf(places, step.KeptAs(step.Movement!.To))) : step.Put;

    /// <summary>What brings a prop where it was when a save was taken.</summary>
    /// <param name="prop">The role of the prop.</param>
    /// <param name="to">The place, as a scene writes it.</param>
    /// <param name="scale">How large it is, as a share of its size.</param>
    public PlannedAction BringBack(string prop, string to, float scale) => Plan(new GameAction
    {
        Command = "bring",
        To = to,
        Arguments = new() { ["who"] = JsonSerializer.SerializeToElement(prop), ["scale"] = JsonSerializer.SerializeToElement(scale) },
    });

    /// <summary>Finds the step at a place that attaches a rule or gives a command, or null.</summary>
    public PlannedStep? FindGiving(string place) => _attaching.Find(step => step.Place == place) ?? Steps.FirstOrDefault(step => step.Place == place && step.Kind == StepKind.Action);

    private ulong FindFingerprint()
    {
        ulong hash = StableHash.Of("");
        foreach (string text in _roles.Concat(_signals.Select(static signal => signal.Value)).Concat(_moments))
        {
            Add(text);
        }
        foreach (KeptPlace kept in _kept)
        {
            Add($"{kept.Step} {kept.Of} {kept.Moment}");
        }
        foreach ((string name, IReadOnlyList<PlannedStep> line) in _lines)
        {
            Add(name);
            foreach (PlannedStep step in line)
            {
                Add(string.Create(CultureInfo.InvariantCulture, $"{step.Kind} {step.Place} {step.Step.Command} {step.Number} {step.Target}"));
                foreach (Due due in step.Due)
                {
                    Add(string.Create(CultureInfo.InvariantCulture, $"{due.Kind} {due.Number}"));
                }
            }
        }
        return hash;

        void Add(string text) => hash = StableHash.Add(StableHash.Add(hash, text), "\n");
    }

    private static PlannedAction PutAt(PlannedAction put, Vector3? point) => point is { } at ? put.WithPoint("at", at) : put;

    private static Vector3? PointOf(string? places, int? kept) => kept is { } number && KeptPoints.TryGet(places, number, out Vector3 point) ? point : null;

    public IReadOnlyList<DefinitionId> Signals => _signals;

    public IReadOnlyList<string> Moments => _moments;

    /// <summary>The steps that attach a rule.</summary>
    public IReadOnlyList<PlannedStep> Attaching => _attaching;

    /// <summary>What each step that repeats takes back before a round: the moments that are said in it, and what was given in it to everybody under control, as in
    /// <see cref="RunState"/>.</summary>
    public IReadOnlyList<(UInt128 Moments, ulong Gifts)> Rounds { get; }

    /// <summary>The steps that change only what is seen.</summary>
    public IReadOnlyList<PlannedStep> Showing => _showing;

    /// <summary>Where people are at moments, for steps that need it later.</summary>
    public IReadOnlyList<KeptPlace> Kept => _kept;

    /// <summary>The action of a step with the points where people were in it, or null if one of the moments has not come or somebody was not there.</summary>
    /// <param name="step">The step.</param>
    /// <param name="places">The places that the scene has kept.</param>
    public static PlannedAction? WithKeptPlaces(PlannedStep step, string? places)
    {
        PlannedAction action = step.Action!;
        foreach ((string argument, int kept) in step.KeptArguments)
        {
            if (PointOf(places, kept) is not { } point)
            {
                return null;
            }
            action = action.WithPoint(argument, point);
        }
        return action;
    }

    /// <summary>The timelines that it plays, also those in others.</summary>
    public IReadOnlyList<PlannedTimeline> Timelines => _timelines;

    /// <summary>Where a step was written, for whoever reads the log.</summary>
    public string SourceOf(PlannedStep step) => _sources.GetValueOrDefault(step.Place, step.Place);

    /// <summary>Finds the timeline with a name in which a place of the scene is, and the path from there, or null for a place that is written in the scene.</summary>
    /// <param name="place">The place, without <c>$.</c> before it.</param>
    public (PlannedTimeline Timeline, string Path)? FindTimelineOf(string place) =>
        _timelines.Where(one => one.Id is not null && place.StartsWith(one.Place + ".", StringComparison.Ordinal)).MaxBy(static one => one.Place.Length) is { } found
            ? (found, "$" + place[found.Place.Length..])
            : null;

    /// <summary>Keeps the file and the line of each step in a timeline, since the text of the content is let go once the game is built.</summary>
    /// <param name="find">Finds them for a timeline, or null for the scene, and a path in it.</param>
    public void KeepSources(Func<DefinitionId?, string, string> find) => _sources = Steps.Where(static step => step.IsInTimeline).Select(static step => step.Place).Distinct()
        .ToDictionary(static place => place, place => FindTimelineOf(place) is { } found ? find(found.Timeline.Id, found.Path) : find(null, "$." + place), StringComparer.Ordinal);

    private static IEnumerable<int> MomentsSaidBy(PlannedStep step) => step.Kind == StepKind.Moment ? [step.Number]
        : step.Due.Where(static due => due.Kind == DueKind.Moment).Select(static due => due.Number);

    public IEnumerable<PlannedStep> Steps => _lines.Values.SelectMany(static line => line);

    /// <summary>Whether a role is there only for the camera of its group, so that the scene goes on without whoever has it. With an empty stage it is so of every role that no step names.</summary>
    public bool OnlyWatches(string role) => (Scene.EmptyStage is not null || (role == Scene.TakesCamera && role != Scene.TakesControl)) && !Steps.Any(step => Uses(step, role));

    private IEnumerable<string> NamesIn(PlannedStep step) => step.NamesInView.Concat(step.Action?.Command?.Names ?? [])
        .Concat(new[] { step.Step.To, step.Step.Signal?.Value }.OfType<string>()).Concat(_kept.Where(kept => kept.Step == step.Place).Select(static kept => kept.Of));

    private static bool Uses(PlannedStep step, string role) => step.NamesInView.Contains(role) || step.Step.To == role || step.Step.Release == role || step.Step.Hold == role
        || step.Action?.Roles.Contains(role) == true || step.Action?.Command?.Names.Contains(role) == true
        || step.ConditionRoles.Contains(role);

    public IReadOnlyList<PlannedStep> GetLine(string place) => _lines[place];

    /// <summary>The steps of each line by its place.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<PlannedStep>> Lines => _lines;

    private void AddAll(IReadOnlyList<SceneStep> steps, string place, List<PlannedStep> line, PlannedTimeline? within)
    {
        for (int index = 0; index < steps.Count; index++)
        {
            Add(steps[index], $"{place}[{index}]", line, within);
        }
    }

    private int NumberOf(string moment)
    {
        if (!_moments.Contains(moment))
        {
            _moments.Add(moment);
        }
        return _moments.IndexOf(moment);
    }

    private void Add(SceneStep step, string place, List<PlannedStep> line, PlannedTimeline? within)
    {
        step = within?.WithCast(step, _commands) ?? step;
        if (step.Command is { } command && step.Arguments.TryGetValue(SceneStep.Who, out JsonElement who) && who.ValueKind == JsonValueKind.Array
            && step.GetWho() is { Count: > 0 } all && _commands.FindActor(command) == SceneStep.Who)
        {
            AddForEach(step, all, place, line, within);
        }
        else
        {
            AddOne(step, place, line, within);
        }
    }

    // Each does it in a line of their own, so whatever becomes of one is the same as in a step for them alone.
    private void AddForEach(SceneStep step, IReadOnlyList<string> all, string place, List<PlannedStep> line, PlannedTimeline? within)
    {
        SceneStep[] parts = [.. all.Select(who => step with { Chance = null, Arguments = new(step.Arguments, StringComparer.Ordinal) { [SceneStep.Who] = JsonSerializer.SerializeToElement(who) } })];
        string[] lines = [.. all.Select((_, index) => $"{place}.{SceneStep.Who}[{index}]")];
        CommandMovement? movement = _commands.FindMovement(step.Command);
        int[] places = movement is null ? [] : [.. all.Select(who =>
        {
            _kept.Add(new(place, who, KeptPlace.AsTheyGo));
            return _kept.Count - 1;
        })];
        (WrittenPlace? goal, int? keptGoal) = (GoalOf(step, movement), null);
        _movements.BeginUncertain();
        for (int index = 0; index < parts.Length; index++)
        {
            List<PlannedStep> part = [];
            AddOne(parts[index], lines[index], part, within);
            if (movement is not null)
            {
                PlannedStep moves = part[^1];
                keptGoal = moves.KeptAs(movement.To);
                part[^1] = moves with { KeptArguments = [.. moves.KeptArguments.Where(one => one.Argument != movement.To), (movement.To, places[index])] };
            }
            _lines.Add(lines[index], part.ConvertAll(static one => one with { IsOfOne = true }));
        }
        _movements.EndUncertain();
        if (step is { When: null, Chance: null })
        {
            _movements.Add(step, movement, goal, keptGoal, places, isInTimeline: within is not null);
        }
        int branch = line.Count;
        if (step.Chance is not null)
        {
            line.Add(NewBranch(step, place, null, step.Chance));
        }
        line.Add(new PlannedStep(StepKind.All, place, new SceneStep { All = parts }) { Lines = lines, Company = goal is null ? null : new(all, places, goal, keptGoal) });
        if (step.Chance is not null)
        {
            line[branch] = line[branch] with { Target = line.Count };
        }
    }

    private void AddOne(SceneStep step, string place, List<PlannedStep> line, PlannedTimeline? within)
    {
        if (step is TimelineEntry entry && entry.AwaitsItsBegin(_commands))
        {
            PlannedAction action = Plan(step with { When = null, Chance = null }, isInTimeline: true);
            line.Add(new PlannedStep(StepKind.Await, place, step) { Action = action, Awaited = action.Command?.Places.Values.Any(static one => one.Moment is not null) == true ? null : action.Command });
        }
        bool isAction = step.Command is not null || step.Sets is { Count: 1 };
        int? endsAt = step.UntilMoment is { } awaited ? NumberOf(within?.MomentOf(awaited) ?? awaited) : null;
        int start = line.Count;
        bool isUncertain = (step.When ?? step.Chance ?? step.Then ?? step.First ?? (object?)step.Repeat) is not null;
        if (isUncertain)
        {
            _movements.BeginUncertain();
        }
        bool isDrawnFirst = step.Chance is not null && step.Then is null;
        // An action that is tried again is not drawn again.
        bool isBranched = isDrawnFirst || (!isAction && step.When is not null);
        if (isBranched)
        {
            line.Add(NewBranch(step, place, step.When, isDrawnFirst ? step.Chance : null));
        }
        if (step.Steps is { } inner)
        {
            AddAll(inner, place + ".steps", line, within);
        }
        else if (step.Then is { } then)
        {
            int branch = line.Count;
            line.Add(NewBranch(step, place, step.If, step.Chance));
            AddAll(then, place + ".then", line, within);
            int jump = line.Count;
            line.Add(new PlannedStep(StepKind.Jump, place, step));
            line[branch] = line[branch] with { Target = line.Count };
            AddAll(step.Else ?? [], place + ".else", line, within);
            line[jump] = line[jump] with { Target = line.Count };
        }
        else if ((step.All ?? step.First) is { } parts)
        {
            string name = place + (step.All is null ? ".first" : ".all");
            string[] lines = [.. Enumerable.Range(0, parts.Count).Select(index => $"{name}[{index}]")];
            for (int index = 0; index < parts.Count; index++)
            {
                List<PlannedStep> part = [];
                Add(parts[index], lines[index], part, within);
                _lines.Add(lines[index], part);
            }
            line.Add(new PlannedStep(step.All is null ? StepKind.First : StepKind.All, place, step) { Lines = lines });
        }
        else if (step.Timeline is { } played)
        {
            line.Add(NewTimeline(step, played, place, within));
        }
        else if (step.Repeat is { } repeated)
        {
            string round = place + ".repeat";
            PlannedStep repeating = new(StepKind.Repeat, place, step)
            {
                Lines = [round],
                Number = _repeating.Count,
                Condition = step.While,
                ConditionRoles = step.While is null ? [] : RolesOf(step.While),
            };
            _repeating.Add(repeating);
            line.Add(repeating);
            List<PlannedStep> part = [];
            AddAll(repeated, round, part, within);
            _lines.Add(round, part);
        }
        else if (step.Signal is { } signal)
        {
            if (!_signals.Contains(signal))
            {
                _signals.Add(signal);
            }
            line.Add(new PlannedStep(StepKind.Signal, place, step) { Number = _signals.IndexOf(signal) });
        }
        else if (step.Sets is { Count: > 1 } changes)
        {
            // One after the other, since what the first leads to may end the scene.
            line.AddRange(changes.Select(change =>
                new PlannedStep(StepKind.Action, place, step) { Action = Plan(step with { Sets = [change], When = null, Chance = null }) }));
        }
        else if (step.Attach is not null && endsAt is not null)
        {
            line.Add(new PlannedStep(StepKind.Attach, place, step) { Action = Plan(step with { Chance = null }), EndsAt = endsAt });
        }
        else if (step.Attach is not null)
        {
            PlannedStep attaching = new(StepKind.Attach, place, step) { Action = Plan(step with { Chance = null }), Number = _attaching.Count };
            _attaching.Add(attaching);
            line.Add(attaching);
        }
        else if ((step.Look ?? step.Change ?? step.Aim ?? step.Lamp ?? step.Audio ?? step.AudioLevel ?? (object?)step.Script) is not null)
        {
            PlannedStep showing = new(StepKind.Show, place, WithFocusOfShots(step, within)) { Number = _showing.Count };
            showing = step.Change is null ? WithView(showing, within) : showing;
            _showing.Add(showing);
            line.Add(showing);
        }
        else if (step.CameraReturns is not null)
        {
            line.Add(new PlannedStep(StepKind.CameraReturns, place, step));
        }
        else
        {
            line.Add(step.Wait is not null ? new PlannedStep(StepKind.Wait, place, step)
                : step.Until is not null ? new PlannedStep(StepKind.Until, place, step) { Condition = step.Until, ConditionRoles = RolesOf(step.Until) }
                : step.Moment is { } moment ? new PlannedStep(StepKind.Moment, place, step) { Number = NumberOf(moment) }
                : (step.Release ?? step.Hold) is { } role
                    ? new PlannedStep(step.Release is null ? StepKind.Hold : StepKind.Release, place, step) { Number = NumberOfRole(role), Waits = Scene.Waits }
                : step.Command is null && endsAt is not null ? new PlannedStep(StepKind.UntilMoment, place, step) { EndsAt = endsAt }
                : NewAction(step, place, within) with { EndsAt = endsAt, Put = step.IfFails == SceneFailure.Put && _commands.FindMovement(step.Command) is not null ? PlanPut(step) : null });
        }
        if (isUncertain)
        {
            _movements.EndUncertain();
        }
        if (isBranched)
        {
            line[start] = line[start] with { Target = line.Count };
        }
    }

    private PlannedStep NewAction(SceneStep step, string place, PlannedTimeline? within)
    {
        PlannedAction action = Plan(step with { Chance = null }, within is not null);
        PlannedStep planned = new(StepKind.Action, place, step)
        {
            Action = action,
            Movement = _commands.FindMovement(step.Command),
            KeptArguments = [.. (action.Command?.Places ?? new Dictionary<string, WrittenPlace>()).Where(static one => one.Value.Moment is not null).Select(one => (one.Key, Keep(one.Value, place, within!)))],
        };
        _movements.Add(step, planned.Movement, GoalOf(step, planned.Movement), planned.KeptAs(planned.Movement?.To), null, isInTimeline: within is not null);
        return planned;
    }

    private int Keep(WrittenPlace written, string place, PlannedTimeline within)
    {
        _kept.Add(new(place, written.Names.First(), NumberOf(within.MomentOf(written.Moment!))));
        return _kept.Count - 1;
    }

    private PlannedStep WithView(PlannedStep looking, PlannedTimeline? within)
    {
        try
        {
            SceneStep step = looking.Step;
            if (step.Script is { } script)
            {
                PlannedPlace[] places = [.. script.Places.Select(static one => (Name: one.Key, Place: ReadPlace(one.Value.ToString(), PlannedView.Followed)!))
                    .Select(one => new PlannedPlace(one.Name, one.Place, one.Place.Moment is null ? null : KeepAtMoment(one.Place)))];
                return looking with { Places = places, NamesInView = [.. places.SelectMany(static one => one.Place.Names).Prepend(script.Who).Distinct()] };
            }
            if (step.Look is null)
            {
                PlannedView? goal = (step.Aim?.At ?? step.PlaceOfNamed) is not { } at ? null : new(ReadPlace(at, PlannedView.Aims)!, null, null, 0, null, null, null);
                return looking with { View = goal, NamesInView = [.. (step.Aim?.Who ?? []).Concat(goal?.Names ?? []).Distinct()], KeptArguments = KeepOf(goal) };
            }
            PlannedView view = PlanView(step.Look, step.From, step.FieldOfView, step.Roll, step.Focus, PlannedView.Along | PlaceForms.FoundOnce);
            PlannedView? start = step.Flight?.Start is { } begins ? PlanPoint(begins) : null;
            PlannedView[] through = [.. (step.Flight?.Through ?? []).Select(PlanPoint)];
            return looking with
            {
                View = view,
                ViewAtStart = start,
                ViewsOnTheWay = through,
                NamesInView = [.. through.Append(view).Append(start).OfType<PlannedView>().SelectMany(static one => one.Names).Distinct()],
                KeptArguments = KeepOf(view),
            };
        }
        catch (FormatException error)
        {
            return looking with { FaultOfView = error.Message };
        }

        (string, int)[] KeepOf(PlannedView? view) => [.. new (string Name, WrittenPlace? Place)[] { (PlannedView.Look, view?.At), (PlannedView.Origin, view?.From) }.Where(static one => one.Place?.Moment is not null)
            .Select(one => (one.Name, KeepAtMoment(one.Place!)))];

        int KeepAtMoment(WrittenPlace place) => Keep(place, looking.Place, within ?? throw new FormatException("'when' is for the entries of a timeline."));
    }

    private Shot? FindShot(string? name) => DefinitionId.TryCreate(name, out DefinitionId id) && _shots.TryGet(id, out Shot? shot) ? shot : null;

    // The names in them count as if the step had them.
    private SceneStep WithFocusOfShots(SceneStep step, PlannedTimeline? within)
    {
        step = step with { Focus = step.Focus ?? FocusOf(step.Look) };
        return step.Flight is not { Start: { } start } flight ? step : step with { Flight = flight with { Start = start with { Focus = start.Focus ?? FocusOf(start.Shot) } } };

        SceneFocus? FocusOf(string? shot) => FindShot(shot)?.Focus is { } focus && within is not null ? within.WithCast(focus) : FindShot(shot)?.Focus;
    }

    private PlannedView PlanPoint(FlightPoint point) => point.Shot is { } name && FindShot(name) is null ? throw new FormatException($"There is no shot '{name}'.")
        : PlanView(point.Shot ?? point.Look!, point.From, point.FieldOfView, point.Roll, point.Focus, PlannedView.Along) with { ShareOfTime = point.At };

    private PlannedView PlanView(string look, string? from, float? fieldOfView, float? roll, SceneFocus? focus, PlaceForms forms)
    {
        WrittenPlace? on = ReadPlace(focus?.On, PlannedView.Along);
        return FindShot(look) is { } shot
            ? new(WrittenPlace.FromPoint(shot.Look), WrittenPlace.FromPoint(shot.From), fieldOfView ?? shot.FieldOfView, shot.Roll, on, focus, null)
            : new(ReadPlace(look, forms)!, ReadPlace(from, forms), fieldOfView, roll ?? 0, on, focus, null);
    }

    private static WrittenPlace? ReadPlace(string? text, PlaceForms forms) => text is null ? null : WrittenPlace.Read(text, forms)
        ?? throw new FormatException($"'{text}' is not {WrittenPlace.Describe(forms)}.{(forms == PlannedView.Along ? " 'through', 'start' and 'focus' take none that are found once." : "")}");

    // One with a fault, which is told elsewhere, has nothing in it.
    private PlannedStep NewTimeline(SceneStep step, PlayedTimeline played, string place, PlannedTimeline? outer)
    {
        if (TimelineTimes.Of(played, _commands, outer?.Within ?? []) is not { Faults.Count: 0 } times || (played.Id is { } id && outer?.Within.Contains(id.Id) == true))
        {
            return new PlannedStep(StepKind.Timeline, place, step);
        }
        PlannedTimeline timeline = new(place + ".timeline", step, times, outer);
        _timelines.Add(timeline);
        string[] lines = [.. Enumerable.Range(0, times.Entries.Count).Select(index => $"{timeline.Place}.entries[{index}]")];
        // What counts in the last step still does.
        int movements = _movements.Count;
        List<Due> due = [new(times.Seconds, DueKind.End, Enumerable.Range(0, lines.Length).Any(index => times.EffectOf(index) == times.Seconds) ? 1 : 0)];
        for (int index = 0; index < lines.Length; index++)
        {
            List<PlannedStep> entry = [];
            TimelineEntry written = times.Entries[index] with { Moment = null };
            if (written.IsTimedWalk(_commands))
            {
                // It ends with the timeline at the latest.
                written = written with { Seconds = JsonSerializer.SerializeToElement(times.EffectOf(index) - times.BeginOf(index)), NoLimit = written.Within is null };
            }
            int before = _movements.Count;
            Add(written, lines[index], entry, timeline);
            _movements.Delay(before, times.EffectOf(index) ?? times.BeginOf(index));
            if (written.Command is not null && times.EffectOf(index) is { } effect)
            {
                entry = WithEffect(entry, effect);
                foreach (string one in entry.Where(static step => step.Kind == StepKind.All).SelectMany(static step => step.Lines))
                {
                    _lines[one] = WithEffect(_lines[one], effect);
                }
            }
            _lines.Add(lines[index], entry);
            due.Add(new(times.BeginOf(index), DueKind.Entry, index));
        }
        _movements.Sort(movements);
        due.AddRange(times.Moments.Where(moment => _moments.Contains(timeline.MomentOf(moment.Key))).Select(moment => new Due(moment.Value, DueKind.Moment, NumberOf(timeline.MomentOf(moment.Key)))));
        return new PlannedStep(StepKind.Timeline, place, step) { Lines = lines, Due = [.. due.OrderBy(static one => one.Second).ThenBy(static one => one.Kind)] };

        static List<PlannedStep> WithEffect(IEnumerable<PlannedStep> line, float effect) => [.. line.Select(step => step.Action is null ? step : step with { CountsAt = effect })];
    }

    private static GameAction WithAllArguments(GameAction action) => action is SceneStep { Command: not null } step ? WithArguments(step, step.AllArguments) : action;

    private static GameAction WithArguments(SceneStep step, Dictionary<string, JsonElement> arguments) => step with { To = null, From = null, Seconds = null, Arguments = arguments };

    private PlannedAction Plan(GameAction action, bool isInTimeline = false) => new(WithAllArguments(action), _names, _commands, _levels, Controlled, isInScene: true, isInTimeline);

    private static WrittenPlace? GoalOf(SceneStep step, CommandMovement? movement) => movement is null || !step.AllArguments.TryGetValue(movement.To, out JsonElement goal) ? null
        : WrittenPlace.Read(goal.ToString(), PlaceForms.Name | PlaceForms.Point | PlaceForms.FoundOnce);

    // Whoever was somewhere at a moment stands for that place.
    private PlannedAction PlanPut(SceneStep step)
    {
        CommandMovement movement = _commands.FindMovement(step.Command)!;
        Dictionary<string, JsonElement> all = step.AllArguments;
        JsonElement goal = GoalOf(step, movement) is { Moment: not null } there ? JsonSerializer.SerializeToElement(there.Names.First()) : all.GetValueOrDefault(movement.To);
        return Plan(new() { Command = "put", Arguments = new() { ["who"] = all.GetValueOrDefault(movement.Who), ["at"] = goal } });
    }

    private static GameAction NewBring(string prop, SceneRole role) => new()
    {
        Command = "bring",
        To = role.On,
        Arguments = role.At is { } at ? new() { ["who"] = JsonSerializer.SerializeToElement(prop), ["to"] = JsonSerializer.SerializeToElement(new[] { at.X, at.Y, at.Z }) }
            : new() { ["who"] = JsonSerializer.SerializeToElement(prop) },
    };

    private PlannedStep NewBranch(SceneStep step, string place, Condition? condition, Formula? chance) => new(StepKind.Branch, place, step)
    {
        Condition = condition,
        Chance = chance,
        ConditionRoles =
        [
            .. (condition is null ? Enumerable.Empty<string>() : _names.RolesIn(condition)).Union(chance is null ? [] : _names.RolesIn(chance)),
        ],
    };

    private string[] RolesOf(Condition condition) => [.. _names.RolesIn(condition)];
}
