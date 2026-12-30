// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Collections.Concurrent;
using System.Numerics;
using Ore.AI.Decisions;
using Ore.Content;
using Ore.Navigation;
using Ore.Simulation;
using Ore.Simulation.Commands;
using Ore.Simulation.Facts;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.AI.Moods;

/// <summary>A mood that somebody can feel, as it is now.</summary>
/// <param name="Definition">The mood.</param>
/// <param name="Level">Its level.</param>
/// <param name="Stage">Which of <see cref="MoodDefinition.Stages"/> holds, counted from 1, or 0 for none.</param>
/// <param name="Source">Towards whom they feel it, or the default for nobody or somebody who is gone.</param>
public readonly record struct PresentMood(MoodDefinition Definition, double Level, int Stage, EntityId Source);

/// <summary>The moods of a game, from <see cref="MoodRules.AddMoods"/>.</summary>
public sealed class GameMoods
{
    private readonly GameCommands _commands;
    private readonly MoodOptions _options;
    private readonly ConcurrentDictionary<MoodDefinition, MoodPlan> _plans = new(ReferenceEqualityComparer.Instance);

    internal GameMoods(Brains brains, FactNames names, GameCommands commands, MoodOptions options) => (Brains, Names, _commands, _options) = (brains, names, commands, options);

    /// <summary>Changes the level of a mood.</summary>
    public Operation<ChangeMood, ChangeMood> Change { get; } = new TellOperation<ChangeMood>(static change => change.Who);

    /// <summary>Tells somebody that a player controls them now or no longer does, so that a mood ends at once that they do not feel under control.</summary>
    public Operation<ControlChanged, ControlChanged> ControlChanged { get; } = new TellOperation<ControlChanged>(static changed => changed.Who);

    internal Operation<FriendEvent, FriendEvent> TellFriend { get; } = new TellOperation<FriendEvent>(static told => told.Who);

    internal Operation<MoodOfKindChanged, MoodOfKindChanged> KindChanged { get; } = new TellOperation<MoodOfKindChanged>(static changed => changed.Who);

    internal DefinitionCatalog<MoodDefinition>? Catalog { get; set; }

    internal Brains Brains { get; }

    internal FactNames Names { get; }

    /// <summary>Finds a mood by its id, or null.</summary>
    /// <param name="id">The id.</param>
    public MoodDefinition? Find(DefinitionId id) => Catalog is { } moods && moods.TryGet(id, out MoodDefinition? mood) ? mood : null;

    /// <summary>Finds the moods that somebody can feel, such as for a debug view.</summary>
    /// <param name="world">The world.</param>
    /// <param name="who">Whose.</param>
    /// <param name="found">Gets them in place of what it has.</param>
    public static void Find(WorldView world, EntityId who, List<PresentMood> found)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(found);
        found.Clear();
        using RentedList<(EntityId Rule, FeelsMood Feels)> rules = new();
        FindRules(world, who, rules.List);
        foreach ((EntityId rule, FeelsMood feels) in rules.List)
        {
            if (world.TryGetState(rule, out MoodState state))
            {
                MoodDefinition mood = feels.Mood.Definition;
                found.Add(new(mood, state.LevelAt(world.Tick, world.TicksPerSecond, mood.Most), state.Stage, world.TryResolve(state.Source, out EntityId source) ? source : default));
            }
        }
    }

    // Their own, also those that sleep, and of what they wear those that act for them.
    private static void FindRules(WorldView world, EntityId who, List<(EntityId Rule, FeelsMood Feels)> found)
    {
        using RentedList<EntityId> own = new();
        world.FindRules(who, own.List);
        foreach (EntityId rule in own.List)
        {
            if (world.GetParameters(rule) is FeelsMood feels)
            {
                found.Add((rule, feels));
            }
        }
        using RentedList<(EntityId Rule, EntityId Owner, FeelsMood Parameters)> acting = new();
        world.FindActing(who, acting.List);
        foreach ((EntityId rule, EntityId owner, FeelsMood feels) in acting.List)
        {
            if (owner != who)
            {
                found.Add((rule, feels));
            }
        }
    }

    /// <summary>Whether a mood of somebody has given a status, as its stage that holds.</summary>
    internal static bool HasGiven(WorldView world, EntityId who, EntityId status) => world.Exists(status) && FindGiving(world, who, status);

    /// <summary>Whether a mood of somebody has asked for the status of its stage and does not know yet what came of it.</summary>
    internal static bool IsGiving(WorldView world, EntityId who) => FindGiving(world, who, default);

    private static bool FindGiving(WorldView world, EntityId who, EntityId status)
    {
        using RentedList<(EntityId Rule, FeelsMood Feels)> rules = new();
        FindRules(world, who, rules.List);
        foreach ((EntityId rule, _) in rules.List)
        {
            if (world.IsAwake(rule) && world.TryGetState(rule, out MoodState state) && state.Stage > 0 && state.Status != default
                && (world.TryResolve(state.Status, out EntityId given) ? given == status : status == default))
            {
                return true;
            }
        }
        return false;
    }

    internal IEnumerable<DefinitionFault> Check(MoodDefinition mood) => new MoodPlan(mood, Names, _commands).FindFaults();

    internal MoodPlan PlanOf(MoodDefinition mood) => _plans.TryGetValue(mood, out MoodPlan? plan) ? plan : MakePlan(mood);

    // Once for each mood.
    [IgnoreAllocation]
    private MoodPlan MakePlan(MoodDefinition mood) => _plans.GetOrAdd(mood, new MoodPlan(mood, Names, _commands)
    {
        IsToldToFriends = Catalog!.All.Any(other => other.RaisedBy.Any(rise => rise.Mood?.Definition == mood)),
        FollowsDeaths = mood.RaisedBy.Any(static rise => rise.On == MoodEvent.FriendDied),
    });

    /// <summary>Tells those of the group who have a mood that this raises.</summary>
    [NoAllocation]
    internal void TellFriends(RuleContext rule, EntityId friend, MoodEvent on, DefinitionId mood, EntityId source)
    {
        WorldView world = rule.World;
        if (!world.TryGetGroup(friend, out EntityId group))
        {
            return;
        }
        bool isLeader = world.GetLeader(group) == friend;
        Vector3? place = world.TryGetPlace(friend, out NavigationPlace at) ? at.Position : null;
        using RentedList<EntityId> members = new();
        world.FindMembers(group, members.List);
        foreach (EntityId member in members.List)
        {
            if (member != friend && IsRaisedBy(world, member, on, mood))
            {
                rule.Request(TellFriend, new FriendEvent(member, friend, on, mood, source, isLeader, place)).MayBeRefused();
            }
        }
    }

    private bool IsRaisedBy(WorldView world, EntityId who, MoodEvent on, DefinitionId mood)
    {
        using RentedList<(EntityId Rule, FeelsMood Feels)> rules = new();
        FindRules(world, who, rules.List);
        foreach ((EntityId rule, FeelsMood feels) in rules.List)
        {
            if (!world.IsIdle(rule) && PlanOf(feels.Mood.Definition).IsRaisedBy(on, mood))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Whether another mood of the same kind goes before this one.</summary>
    /// <param name="world">The world.</param>
    /// <param name="who">Whose moods.</param>
    /// <param name="mood">The mood that wants to hold a stage.</param>
    /// <param name="holds">Whether it holds one already, so that one of equal rank does not take its place.</param>
    [NoAllocation]
    internal static bool IsHeldBack(WorldView world, EntityId who, MoodDefinition mood, bool holds)
    {
        if (mood.Kind is not { } kind)
        {
            return false;
        }
        using RentedList<(EntityId Rule, FeelsMood Feels)> rules = new();
        FindRules(world, who, rules.List);
        foreach ((EntityId rule, FeelsMood feels) in rules.List)
        {
            if (feels.Mood.Definition is var other && other != mood && other.Kind == kind
                && (other.Rank > mood.Rank || (other.Rank == mood.Rank && !holds))
                && !world.IsIdle(rule) && world.TryGetState(rule, out MoodState state) && state.Stage > 0)
            {
                return true;
            }
        }
        return false;
    }

    // Asked once for each kind of event.
    /// <summary>Whether a mood of the game is raised by an event, or has a rate that is worked out anew at every event. With null only the latter.</summary>
    [IgnoreAllocation]
    internal bool Follow(MoodEvent? happened) =>
        Catalog!.All.Any(mood => mood.PerSecond is { IsConstant: false } || mood.RaisedBy.Any(rise => rise.On == happened));

    /// <summary>Whether a mood of the game has a kind, so that others of it can wait for its end.</summary>
    internal bool HasKinds
    {
        // Asked once.
        [IgnoreAllocation]
        get => Catalog!.All.Any(static mood => mood.Kind is not null);
    }

    internal bool IsFeltBy(WorldView world, EntityId who, MoodDefinition mood) =>
        mood.FeltBy == MoodFeltBy.Everybody || _options.IsOfParty?.Invoke(world, who) != true
        || (mood.FeltBy == MoodFeltBy.Companions && _options.IsControlled?.Invoke(world, who) != true);
}
