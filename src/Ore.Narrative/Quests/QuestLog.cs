// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Runtime.CompilerServices;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Simulation;
using Ore.Simulation.Commands;
using Ore.Simulation.Facts;
using Ore.Simulation.Regions;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Narrative.Quests;

/// <summary>Reads how far the quests of a world are. Nothing moves a quest on but the facts and whatever else its conditions read.</summary>
public sealed class QuestLog
{
    internal static readonly IReadOnlySet<string> FunctionNames = new HashSet<string>(["quest_active", "quest_done", "quest_failed"], StringComparer.Ordinal);

    private readonly QuestOptions _options;
    private readonly Lazy<QuestReads[]> _quests;
    private readonly Lazy<Dictionary<DefinitionId, int>> _places;

    // Those of which a task says where it leads.
    private readonly Lazy<QuestDefinition[]> _leading;
    private readonly ListKind<QuestEntry> _entries;
    private readonly GameCommands _commands;
    private readonly ConditionalWeakTable<QuestOutcome, PlannedAction[]> _plans = [];

    internal QuestLog(
        QuestOptions options, Func<IReadOnlyList<QuestDefinition>> quests, FactNames names, ListKind<QuestEntry> entries, GameCommands commands)
    {
        (_options, Names, _entries, _commands) = (options, names, entries, commands);
        _quests = new Lazy<QuestReads[]>(() => [.. quests().Select(quest => new QuestReads(quest, names))]);
        _places = new(() => _quests.Value.Index().ToDictionary(static one => one.Item.Quest.Id, static one => one.Index));
        _leading = new(() => [.. _quests.Value.Select(static reads => reads.Quest).Where(static quest => quest.Tasks.Any(static task => task.At.Count > 0))]);
        Advance = new AdvanceQuestOperation(this, names, entries);
        Functions =
        [
            CreateFunction("quest_active", static entry => entry.State == QuestState.Active),
            CreateFunction("quest_done", static entry => entry is { State: QuestState.Ended, HasFailed: false }),
            CreateFunction("quest_failed", static entry => entry is { State: QuestState.Ended, HasFailed: true }),
        ];
    }

    /// <summary>The aspect of <see cref="WorldView.Entity"/> that changes when a quest begins, advances or ends, such as for
    /// the window of the quest log.</summary>
    public required ChangeAspect Changes { get; init; }

    internal IReadOnlyList<GameFunction> Functions { get; }

    internal AdvanceQuestOperation Advance { get; }

    private FactNames Names { get; }

    /// <summary>Finds what all quests read while the game loads, which would hold up the first step.</summary>
    internal IEnumerable<ContentProblem> Prepare()
    {
        _ = _places.Value;
        return [];
    }

    /// <summary>Lets a world have its quests from the next step on. Call it for a new world and after each <see cref="World.Load"/>, which
    /// also brings quests up to date whose content has changed since the save.</summary>
    public void Begin(World world)
    {
        ArgumentNullException.ThrowIfNull(world);
        List<EntityId> rules = [];
        world.View.FindRules<KeepQuests>(rules);
        if (rules.Count == 0)
        {
            world.Attach(world.Entity, new KeepQuests());
            return;
        }
        if (DoesAnyAdvance(world.View))
        {
            world.Request(Look, new QuestsDue(world.Entity, All: true));
        }
    }

    private bool DoesAnyAdvance(WorldView world)
    {
        Looking looking = Looking.Of(world);
        world.GetList(world.Entity, _entries, looking.Entries);
        looking.SortByQuest(_places.Value);
        FactScope scope = new(Names, world);
        QuestReads[] quests = _quests.Value;
        bool doesAny = false;
        for (int at = 0; at < quests.Length && !doesAny; at++)
        {
            try
            {
                doesAny = looking.Advances(quests[at].Quest, at, scope);
            }
            catch (Exception)
            {
                // Reported when the rule looks.
            }
        }
        return doesAny;
    }

    /// <summary>Asks for each quest that is due and that the facts move on, and tells what fails. What these change makes others due, which are looked at
    /// once all of them have moved. If each looked at once, any one would lead to the next, and the limit of a chain would stop them.</summary>
    [NoAllocation]
    internal void LookAtThoseDue(RuleContext rule)
    {
        WorldView world = rule.World;
        Looking looking = Looking.Of(world);
        if (looking.FollowedIn == world.Tick)
        {
            return;
        }
        // The one that was to follow never came, since the limit of a chain or of a step has stopped it.
        looking.All |= looking.FollowedIn >= 0;
        looking.FollowedIn = -1;
        QuestReads[] quests = _quests.Value;
        world.GetList(world.Entity, _entries, looking.Entries);
        looking.SortByQuest(_places.Value);
        FactScope scope = FactScope.Rent(Names, world);
        for (int at = 0; at < quests.Length; at++)
        {
            QuestReads reads = quests[at];
            if (!looking.IsDue(reads))
            {
                continue;
            }
            QuestDefinition quest = reads.Quest;
            try
            {
                if (looking.Advances(quest, at, scope))
                {
                    looking.Moving.Add(quest);
                }
            }
            catch (Exception error)
            {
                ConditionFailed(rule, quest, error);
            }
        }
        // A request that is asked for would hide what it changes from the reads that follow it.
        for (int at = 0; at < looking.Moving.Count; at++)
        {
            rule.Request(Advance, new AdvanceQuest(looking.Moving[at], rule.Owner));
        }
        if (looking.Moving.Count > 0)
        {
            looking.FollowedIn = world.Tick;
            rule.Request(Look, new QuestsDue(rule.Owner, All: false));
        }
        looking.Moving.Clear();
        looking.ClearDue();
        scope.Return();
    }

    // Made when a condition of a quest fails.
    [IgnoreAllocation]
    private static void ConditionFailed(RuleContext rule, QuestDefinition quest, Exception error) =>
        rule.ReportError($"A condition of the quest '{quest.Id}' failed: {error.Message}");

    /// <summary>One quest for a journal.</summary>
    public QuestView GetView(WorldView world, QuestDefinition quest)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(quest);
        return CreateView(quest, GetEntries(world).Where(entry => entry.Quest == quest.Id), new FactScope(Names, world));
    }

    /// <summary>All quests for a journal, in the order of the content, also those that are unknown.</summary>
    public IReadOnlyList<QuestView> GetViews(WorldView world)
    {
        ArgumentNullException.ThrowIfNull(world);
        ILookup<DefinitionId, QuestEntry> entries = GetEntries(world).ToLookup(entry => entry.Quest);
        FactScope scope = new(Names, world);
        return [.. _quests.Value.Select(reads => CreateView(reads.Quest, entries[reads.Quest.Id], scope))];
    }

    /// <summary>Finds where the open tasks lead now, such as for the markers of a map, in the order of the content and of <see cref="QuestTask.At"/>. What has no place now, such as
    /// somebody who is dead, is left out. Nothing is kept from one call to the next, so ask as often as you draw it.</summary>
    /// <param name="world">The world.</param>
    /// <param name="found">Gets the places, in place of what it has.</param>
    public void FindPlaces(WorldView world, List<QuestPlace> found)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(found);
        found.Clear();
        QuestDefinition[] quests = _leading.Value;
        if (quests.Length == 0)
        {
            return;
        }
        List<QuestEntry> entries = world.PerWorld<EntriesOfPlaces>();
        world.GetList(world.Entity, _entries, entries);
        foreach (QuestDefinition quest in quests)
        {
            if (!IsActive(entries, quest.Id))
            {
                continue;
            }
            for (int index = 0; index < quest.Tasks.Count; index++)
            {
                QuestTask task = quest.Tasks[index];
                if (task.At.Count > 0 && IsOpen(entries, quest.Id, task.Id))
                {
                    AddPlaces(world, quest, task, found);
                }
            }
        }
    }

    private static bool IsActive(List<QuestEntry> entries, DefinitionId quest)
    {
        foreach (QuestEntry entry in entries)
        {
            if (entry.Task is null && entry.Quest == quest)
            {
                return entry.State == QuestState.Active;
            }
        }
        return false;
    }

    private static bool IsOpen(List<QuestEntry> entries, DefinitionId quest, string task)
    {
        foreach (QuestEntry entry in entries)
        {
            if (entry.Task == task && entry.Quest == quest)
            {
                return !entry.IsDone;
            }
        }
        return false;
    }

    private void AddPlaces(WorldView world, QuestDefinition quest, QuestTask task, List<QuestPlace> found)
    {
        for (int index = 0; index < task.At.Count; index++)
        {
            DefinitionId name = task.At[index];
            if (FindRole(name) is { } role ? NamedPlaces.TryFindOf(world, name, role.Find(world), out NamedPlace place) : _options.Places!.TryFind(world, name, out place))
            {
                found.Add(new(quest, task, place));
            }
        }
    }

    private QuestRole? FindRole(DefinitionId name)
    {
        for (int index = 0; index < _options.Roles.Count; index++)
        {
            if (_options.Roles[index].Name == name.Value)
            {
                return _options.Roles[index];
            }
        }
        return null;
    }

    /// <summary>Finds what is wrong with the names of <see cref="QuestTask.At"/>, once the levels are loaded.</summary>
    internal IEnumerable<ContentProblem> CheckPlaces(IEnumerable<FoundValue<QuestTask>> tasks) =>
        from one in tasks
        from at in one.Value.At.Index()
        where FindRole(at.Item) is null
        let fault = _options.Places is { } places ? places.FindFault(at.Item)
            : $"'{at.Item}' is not one of the roles, and {nameof(QuestOptions)}.{nameof(QuestOptions.Places)} is missing."
        where fault is not null
        select one.Problem(fault, $".at[{at.Index}]");

    /// <summary>Finds a quest that reads or sets a fact of an actor, since it has no roles, rewards that nobody gives, and what is wrong with an action of an outcome.</summary>
    internal IEnumerable<DefinitionFault> Check(QuestDefinition quest)
    {
        QuestReads reads = new(quest, Names);
        if (reads.Roles.Count > 0)
        {
            yield return new(
                "$", $"It uses facts of '{string.Join("', '", reads.Roles)}'. A quest has no roles, so let a rule set a fact of the world.");
        }
        if (_options.GiveRewards is null && quest.Outcomes.Any(outcome => outcome.Rewards.Count > 0))
        {
            yield return new("$.outcomes", $"It has rewards, and {nameof(QuestOptions)}.{nameof(QuestOptions.GiveRewards)} is missing.");
        }
        for (int index = 0; index < quest.Outcomes.Count; index++)
        {
            PlannedAction[] plans = PlansOf(quest.Outcomes[index]);
            for (int action = 0; action < plans.Length; action++)
            {
                string? fault = plans[action].FindFault()
                    ?? (plans[action].Roles.FirstOrDefault(role => !_options.Roles.Any(known => known.Name == role)) is { } other
                        ? $"'{other}' is not one of the roles." : null);
                if (fault is not null)
                {
                    yield return new($"$.outcomes[{index}].do[{action}]", fault);
                }
            }
        }
    }

    internal TellOperation<QuestsDue> Look { get; } = new(static due => due.World);

    internal TellOperation<QuestActs> Act { get; } = new(static acts => acts.World);

    // Each is asked for in a call of its own, since it may read what the one before has changed.
    internal void Do(RuleContext rule, QuestDefinition quest, QuestOutcome outcome)
    {
        int count = PlansOf(outcome).Length + (outcome.Rewards.Count > 0 ? 1 : 0);
        for (int action = 0; action < count; action++)
        {
            rule.Request(Act, new QuestActs(rule.World.Entity, quest, outcome, action));
        }
    }

    internal void Do(RuleContext rule, in QuestActs acts, IActionGiver giver)
    {
        PlannedAction[] plans = PlansOf(acts.Outcome);
        if (acts.Action == plans.Length)
        {
            GiveRewards(rule, acts.Quest, acts.Outcome);
            return;
        }
        WorldView world = rule.World;
        (string, EntityId)[] roles =
            [.. _options.Roles.Select(role => (role.Name, Who: role.Find(world))).Where(role => role.Who != default && world.Exists(role.Who))];
        FactScope scope = new(Names, world, roles);
        PlannedAction action = plans[acts.Action];
        if (action.Roles.FirstOrDefault(role => !scope.Has(role)) is { } missing)
        {
            // Once for each role, at the first that needs it.
            if (!plans.Take(acts.Action).Any(before => before.Roles.Contains(missing)))
            {
                giver.Report(rule, new Refusal("nobody is '{Subject}'") { Kind = new("quests:nobody"), Subject = missing });
            }
            return;
        }
        action.Start(rule, scope, default, giver);
    }

    private PlannedAction[] PlansOf(QuestOutcome outcome) =>
        _plans.GetValue(outcome, outcome => [.. outcome.Do.Select(action => new PlannedAction(action, Names, _commands, levels: null))]);

    internal void GiveRewards(RuleContext rule, QuestDefinition quest, QuestOutcome outcome) =>
        (_options.GiveRewards ?? throw new InvalidOperationException($"Nobody gives the rewards of the quest '{quest.Id}'."))(rule, quest, outcome);

    /// <summary>The quests that have begun, with their tasks.</summary>
    internal List<QuestEntry> GetEntries(WorldView world)
    {
        List<QuestEntry> entries = [];
        world.GetList(world.Entity, _entries, entries);
        return entries;
    }

    /// <summary>Takes the quests and tasks out of a save that the content no longer has.</summary>
    internal IEnumerable<ContentProblem> TakeLost(LoadedState loaded)
    {
        List<QuestEntry> entries = [];
        loaded.GetList(loaded.World, _entries, entries);
        if (entries.Count == 0)
        {
            return [];
        }
        Dictionary<DefinitionId, QuestDefinition> quests = _quests.Value.ToDictionary(reads => reads.Quest.Id, reads => reads.Quest);
        List<ContentProblem> problems = [];
        foreach (QuestEntry entry in entries)
        {
            string? what = !quests.TryGetValue(entry.Quest, out QuestDefinition? quest) ? entry.Task is null ? $"The quest '{entry.Quest}' is gone." : null
                : entry.Task is not null ? IsGone(entry) ? $"The task '{entry.Task}' of the quest '{entry.Quest}' is gone." : null
                : entry.Outcome is not null && quest.Outcomes.All(outcome => outcome.Id != entry.Outcome)
                    ? $"The outcome '{entry.Outcome}' of the quest '{entry.Quest}' is gone. The quest stays ended."
                : null;
            if (what is not null)
            {
                problems.Add(new ContentProblem { Path = "save", Code = ContentErrors.UnknownDefinition, Message = what });
            }
        }
        loaded.SetList<QuestEntry>(loaded.World, _entries, [.. entries.Where(entry => !IsGone(entry))]);
        return problems;

        bool IsGone(QuestEntry entry) => !quests.TryGetValue(entry.Quest, out QuestDefinition? quest)
            || (entry.Task is { } name && quest.Tasks.All(task => task.Id != name));
    }

    private GameFunction CreateFunction(string name, Func<QuestEntry, bool> holds) => GameFunction.Of<QuestDefinition>(
        name,
        FormulaType.Flag,
        (scope, quest) => Holds(scope.World, quest.Id, holds) ? 1 : 0);

    [NoAllocation]
    private bool Holds(WorldView world, DefinitionId quest, Func<QuestEntry, bool> holds)
    {
        Looking looking = Looking.Of(world);
        bool isFound = looking.IsAsking && _places.Value.TryGetValue(quest, out int place) ? looking.TryFind(place, out QuestEntry found)
            : world.TryFindInList(world.Entity, _entries, quest, static (in entry, in wanted) => entry.Task is null && entry.Quest == wanted, out found);
        return isFound && holds(found);
    }

    private static QuestView CreateView(QuestDefinition quest, IEnumerable<QuestEntry> entries, FactScope scope)
    {
        QuestProgress progress = QuestProgress.Read(quest, entries);
        return new QuestView(quest, progress.State, progress.Outcome, [.. quest.Tasks.Select((task, index) =>
        {
            QuestTaskState state = progress.Tasks[index] == QuestTaskState.Open && progress.State == QuestState.Ended ? QuestTaskState.Dropped
                : progress.Tasks[index];
            return new QuestTaskView(task, state, task.To is not { } to ? 0 : state == QuestTaskState.Done ? to : MathF.Min(to, task.Count!.Evaluate(scope)));
        })]);
    }

    // The list that FindPlaces fills.
    private sealed class EntriesOfPlaces : List<QuestEntry>;
}
