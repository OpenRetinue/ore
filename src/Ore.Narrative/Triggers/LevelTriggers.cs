// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Collections.Concurrent;
using System.Collections.Immutable;
using Ore.Content;
using Ore.Simulation;
using Ore.Simulation.Commands;
using Ore.Simulation.Facts;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.Spawning;
using Ore.Simulation.State;
using Ore.Simulation.Things;
using Ore.Simulation.TimeOfDay;
using Ore.Simulation.Triggers;

namespace Ore.Narrative.Triggers;

/// <summary>The triggers of a game.</summary>
public sealed class LevelTriggers
{
    /// <summary>The role of whoever sets a trigger off: who enters, is inside, kills or gives a signal.</summary>
    public const string Activator = "activator";

    /// <summary>The role of whoever began the talk that has ended, for a trigger with <see cref="TriggerCause.TalkEnded"/>.</summary>
    public const string Speaker = "speaker";

    /// <summary>The role of whoever listened in the talk that has ended, for a trigger with <see cref="TriggerCause.TalkEnded"/>.</summary>
    public const string Listener = "listener";

    private readonly DefinitionCatalog<TriggerDefinition> _triggers;
    private readonly Levels _levels;
    private readonly GameCommands _commands;
    private readonly IReadOnlyDictionary<string, Func<WorldView, EntityId, bool>> _kinds;
    private readonly WorldClock? _clock;
    private readonly Lazy<TriggerIndex> _index;

    // To plan a trigger is most of the work of its check, so the plans of the checks are kept.
    private readonly ConcurrentDictionary<DefinitionId, TriggerPlan> _checked = [];

    internal LevelTriggers(DefinitionCatalog<TriggerDefinition> triggers, TriggerOptions options, GameSetup setup)
    {
        Levels levels = options.Levels;
        _kinds = options.Kinds;
        _clock = options.Clock;
        (_triggers, _levels, Names, _commands, Signals) = (triggers, levels, setup.Facts, setup.Commands, setup.Signals);
        Waiting = new(setup.Rules);
        _index = new Lazy<TriggerIndex>(() => new TriggerIndex([.. triggers.All.Select(PlanAt)]));
    }

    /// <summary>Lets a thing give a <see cref="Signal"/>, such as a lever that was pulled.</summary>
    public TellOperation<Signal> Signals { get; }

    /// <summary>Turns a trigger on or off.</summary>
    public TellOperation<TriggerTurned> Turn { get; } = new(static turned => turned.World);

    internal TellOperation<TriggerActs> Act { get; } = new(static acts => acts.World);

    internal TellOperation<TriggerFired> Fire { get; } = new(static fired => fired.World);

    internal TellOperation<TriggerBegins> BeginOne { get; } = new(static begins => begins.Entity);

    internal TellOperation<TriggerLooksAgain> LookAgain { get; } = new(static looks => looks.Entity);

    internal TellOperation<TriggerFinds> FindNext { get; } = new(static finds => finds.Entity);

    internal TellOperation<AllHaveLeft> EndLeaving { get; } = new(static left => left.World);

    internal TellOperation<NextHasLeft> LeaveNext { get; } = new(static left => left.World);

    internal WaitingSignals Waiting { get; }

    internal TriggerIndex Index => _index.Value;

    internal FactNames Names { get; }

    /// <summary>Plans all triggers while the game loads, which would hold up the step that asks for the first one, and tells the clock for which hours they wait.</summary>
    internal IEnumerable<ContentProblem> Prepare()
    {
        foreach (float hour in Index.All.SelectMany(static plan => plan.Trigger.On.Select(static cause => cause.Hour).OfType<float>().Distinct()))
        {
            _clock?.AddHour(hour);
        }
        return [];
    }

    private TriggerPlan PlanAt(TriggerDefinition trigger, int place)
    {
        TriggerPlan plan = _checked.GetValueOrDefault(trigger.Id) ?? new(trigger, Names, _commands, _levels);
        plan.Place = place;
        return plan;
    }

    /// <summary>Finds what is wrong with a trigger beyond its form.</summary>
    internal IEnumerable<DefinitionFault> Check(TriggerDefinition trigger)
    {
        TriggerPlan plan = _checked[trigger.Id] = new(trigger, Names, _commands, _levels);
        List<DefinitionFault> faults = [];
        if (_levels.Find(trigger.Id) is not null)
        {
            faults.Add(new("$.id", $"'{trigger.Id}' is the name of a thing too, so a signal would have two meanings."));
        }
        for (int index = 0; index < trigger.On.Count; index++)
        {
            TriggerCause cause = trigger.On[index];
            if (cause.Signal is { } signal && _levels.Find(signal) is null && Find(signal) is null)
            {
                faults.Add(new($"$.on[{index}].signal", $"There is no thing and no trigger '{signal}'."));
            }
            if (cause.Hour is not null && _clock is null)
            {
                faults.Add(new($"$.on[{index}].hour", $"The triggers of this game have no clock. AddWorldClock makes one for {nameof(TriggerOptions)}.{nameof(TriggerOptions.Clock)}."));
            }
            if (cause.Volumes.FirstOrDefault(static thing => !thing.Definition.IsVolume) is { } solid)
            {
                faults.Add(new($"$.on[{index}]", $"'{solid}' is not a volume."));
            }
            if (cause.Who is { } kind && !_kinds.ContainsKey(kind))
            {
                faults.Add(new($"$.on[{index}].who", $"'{kind}' is nobody whom the game knows: {string.Join(", ", _kinds.Keys.Select(static one => $"'{one}'"))}."));
            }
            if ((cause.Spawned ?? cause.SpawnedDied ?? cause.Cleared) is { } spawner && !_levels.HasRule<Spawner>(spawner.Definition))
            {
                string member = cause.Spawned is not null ? "spawned" : cause.SpawnedDied is not null ? "spawnedDied" : "cleared";
                faults.Add(new($"$.on[{index}].{member}", $"'{spawner}' is no spawner, so nothing can ask what it made."));
            }
            if (cause.Taken is { } taken && taken.Definition.What?.Definition.IsItem != true)
            {
                faults.Add(new($"$.on[{index}].taken", $"'{taken}' is no item, so nobody can take it."));
            }
            if ((cause.Died ?? cause.Harmed ?? cause.Struck) is { Definition.IsVolume: true } volume && !_levels.HasLife(volume.Definition))
            {
                string member = cause.Died is not null ? "died" : cause.Harmed is not null ? "harmed" : "struck";
                faults.Add(new($"$.on[{index}].{member}", $"'{volume}' is a volume without life, so nothing can harm it."));
            }
        }
        CheckRoles("$", plan.Roles);
        for (int index = 0; index < trigger.Do.Count; index++)
        {
            PlannedAction action = plan.Actions.All[index];
            string path = $"$.do[{index}]";
            if (action.FindFault() is { } fault)
            {
                faults.Add(new(path, fault));
            }
            else
            {
                CheckRoles(path, action.Roles);
            }
        }
        return faults;

        void CheckRoles(string path, IEnumerable<string> roles)
        {
            bool hasTalk = trigger.On.Any(static cause => cause.TalkEnded is not null);
            if (roles.FirstOrDefault(role => role != Activator && !(hasTalk && role is (Speaker or Listener))) is { } other)
            {
                faults.Add(new(path, other == FactNames.Owner
                    ? $"A trigger has no owner, whom a name without a role is about. Write the role before it, as in '{Activator}.strength'."
                    : $"A trigger has nobody with the role '{other}', only the '{Activator}', and with 'talkEnded' the '{Speaker}' and the '{Listener}'."));
            }
            else if (roles.Any() && !trigger.CanHaveActivator)
            {
                faults.Add(new(path, $"Nobody sets this trigger off, so it has no '{Activator}'."));
            }
        }
    }

    /// <summary>Lets a world have its triggers from the next step on. Call it for a new world, once its level is created, and after each
    /// <see cref="World.Load"/>.</summary>
    /// <remarks>What happens counts from the second step on. Whoever is in a volume by then has not entered it, but is inside.</remarks>
    public void Begin(World world)
    {
        ArgumentNullException.ThrowIfNull(world);
        WorldView view = world.View;
        WorldTriggers present = WorldTriggers.Of(view, Index);
        if (present.HasBegun)
        {
            return;
        }
        present.HasBegun = true;
        List<EntityId> rules = [];
        view.FindRules<KeepTriggers>(rules);
        if (rules.Count == 0 && (Index.All.Length > 0 || Waiting.AreAny(view)))
        {
            world.Attach(world.Entity, new KeepTriggers());
        }
        foreach (TriggerPlan plan in Index.All.Where(plan => present.UseOf(plan) == default))
        {
            world.Create(new NewEntity { Rules = [new RunTrigger(plan.Trigger.Id)] });
        }
    }

    /// <summary>Takes down the triggers of a world that are not as new, without those that are to be so after the load. Between two steps nothing else of one is open: what it does lands in the step in which it acts.</summary>
    /// <remarks>It asks only those that may have changed since the last save. The others are shared with it.</remarks>
    internal SavedTriggers? TakeSaved(SaveScope scope)
    {
        WorldTriggers present = WorldTriggers.Of(scope.World, Index);
        ImmutableSortedDictionary<int, SavedTrigger>.Builder all = present.LastSaved.ToBuilder();
        List<TriggerPlan> changing = [];
        foreach (int place in present.ToSave)
        {
            TriggerPlan plan = Index.All[place];
            if (TakeSaved(scope, present, plan, out bool isChanging) is { } saved)
            {
                all[place] = saved;
            }
            else
            {
                all.Remove(place);
            }
            if (isChanging)
            {
                changing.Add(plan);
            }
        }
        present.ForgetToSave();
        changing.ForEach(present.SaveLater);
        present.LastSaved = all.ToImmutable();
        return present.LastSaved.IsEmpty ? null : new(present.LastSaved.Values);
    }

    // Or null if it is as new.
    private SavedTrigger? TakeSaved(SaveScope scope, WorldTriggers present, TriggerPlan plan, out bool isChanging)
    {
        WorldView world = scope.World;
        EntityId use = present.UseOf(plan);
        if (!world.Exists(use) || !world.TryGetState(use, out TriggerMemory memory))
        {
            // It has not begun since the last load.
            isChanging = false;
            return present.Saved.GetValueOrDefault(plan.Trigger.Id);
        }
        SavedTrigger saved = new(
            plan.Trigger.Id,
            WithoutParty(plan, memory.State, scope, present.Found),
            memory.Activator.Name,
            memory.Speaker.Name,
            memory.Listener.Name,
            SecondsLeft(world, use, TriggerTimer.Act, plan.Trigger.Delay),
            SecondsLeft(world, use, TriggerTimer.Cooldown, plan.Trigger.Cooldown));
        isChanging = IsChanging(plan, saved with { State = memory.State });
        return saved.State != plan.Fresh || saved.ActsAfterSeconds is not null ? saved : null;
    }

    /// <summary>Whether a save can have something else of a trigger although nobody has changed its memory: while a timer runs, or while somebody is inside who may join the party.</summary>
    internal static bool IsChanging(TriggerPlan plan, SavedTrigger saved)
    {
        if (saved.ActsAfterSeconds is not null || saved.CoolsDownForSeconds is not null)
        {
            return true;
        }
        for (int index = 0; index < plan.Trigger.On.Count; index++)
        {
            if (plan.Trigger.On[index].Inside is not null && saved.State.IsHolding(index))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Gives them to a new world, whose triggers go on from there when they begin.</summary>
    internal void GiveSaved(World world, SavedTriggers saved)
    {
        WorldTriggers present = WorldTriggers.Of(world.View, Index);
        foreach (SavedTrigger one in saved.Changed)
        {
            present.Saved[one.Trigger] = one;
        }
        // While the game loads, so that its first save asks only those that have changed since.
        present.LastSaved = present.LastSaved.AddRange(
            from one in present.Saved.Values
            let plan = Index.Get(one.Trigger)
            where plan is { Trigger.ResetsOnLoad: false }
            select KeyValuePair.Create(plan.Place, one));
    }

    // The party comes in somewhere else. Of a place that is not in the world then, nobody would notice that they have left it.
    private TriggerState WithoutParty(TriggerPlan plan, TriggerState state, SaveScope scope, List<EntityId> found)
    {
        for (int index = 0; index < plan.Trigger.On.Count; index++)
        {
            TriggerCause cause = plan.Trigger.On[index];
            if (cause.Inside is { } places && state.IsHolding(index)
                && places.All(place => TryFindInside(scope.World, place, found) && found.All(who => scope.Party.Contains(who) || !IsFor(scope.World, cause, who))))
            {
                state = state.WithHolding(index, holds: false);
            }
        }
        return state;
    }

    private static float? SecondsLeft(WorldView world, EntityId use, TriggerTimer timer, float? seconds) =>
        world.GetSecondsOfTimer(use, timer) is { } passed ? Math.Max(0, (seconds ?? 0) - (float)passed) : null;

    /// <summary>Counts the triggers that are looked at. It asks each of those that may need looks, so it is not for each step of a game.</summary>
    public TriggerLooks CountLooks(WorldView world)
    {
        ArgumentNullException.ThrowIfNull(world);
        return new(Index.MayNeedLooks.Count(plan => NeedsLook(world, plan)), WorldTriggers.Of(world, Index).CountLooks(world.Tick));
    }

    /// <summary>Whether something that nobody tells of can matter to a trigger now, so that it has to look by itself.</summary>
    [NoAllocation]
    internal bool NeedsLook(WorldView world, TriggerPlan plan)
    {
        WorldTriggers present = WorldTriggers.Of(world, Index);
        if (!world.Exists(present.UseOf(plan)) || !world.TryGetState(present.UseOf(plan), out TriggerMemory memory))
        {
            return false;
        }
        TriggerState state = memory.State;
        if (!memory.HasBegun || state.IsOff || state.TimesFired >= plan.Settings.MostTimes)
        {
            return false;
        }
        IReadOnlyList<TriggerCause> causes = plan.Trigger.On;
        if (causes.Count == 0)
        {
            return true;
        }
        if (IsAway(world, plan))
        {
            return false;
        }
        if (plan.AsksForWhatIsNotTold && !memory.IsActing && !state.IsCoolingDown && !state.HasFiredForThis && state.HasEverything(plan.Settings))
        {
            return true;
        }
        for (int index = 0; index < causes.Count; index++)
        {
            TriggerCause cause = causes[index];
            if (cause.Inside is null && cause.Empty is null)
            {
                continue;
            }
            // Somebody can join or leave a kind only while they are inside. Otherwise somebody may still seem to be there who does not count any more, or who was
            // to return and never will.
            bool seemsInside = state.IsHolding(index) != (cause.Empty is not null);
            if ((cause.Who is not null || seemsInside) && (IsAnybodyInside(world, cause, present.Found, out bool isThere) ? cause.Who is not null : isThere && seemsInside))
            {
                return true;
            }
        }
        return false;
    }

    [NoAllocation]
    private static bool IsAway(WorldView world, TriggerPlan plan)
    {
        for (int index = 0; index < plan.Things.Count; index++)
        {
            if (!world.TryFind(plan.Things[index], out EntityId thing) || !world.IsAway(thing))
            {
                return false;
            }
        }
        return plan.Things.Count > 0;
    }

    [NoAllocation]
    private static bool IsAnybodyInside(WorldView world, TriggerCause cause, List<EntityId> found, out bool isThere)
    {
        isThere = false;
        for (int index = 0; index < cause.Volumes.Count; index++)
        {
            if (TryFindInside(world, cause.Volumes[index], found))
            {
                isThere = true;
                if (found.Count > 0)
                {
                    return true;
                }
            }
        }
        return false;
    }

    /// <summary>Finds who is inside a volume, unless it does not exist or is off and so watches nothing.</summary>
    [NoAllocation]
    internal static bool TryFindInside(WorldView world, DefinitionReference<PlacedThing> place, List<EntityId> found)
    {
        if (!world.TryFind(place.Id, out EntityId volume) || !world.IsVolume(volume) || world.GetVolume(volume).IsOff)
        {
            return false;
        }
        world.FindInside(volume, found);
        return true;
    }

    /// <summary>Whether a cause is about somebody who enters or is inside.</summary>
    internal bool IsFor(WorldView world, TriggerCause cause, EntityId who) => cause.Who is not { } kind || _kinds[kind](world, who);

    internal TriggerPlan? GetPlan(DefinitionId id) => Index.Get(id);

    internal TriggerDefinition? Find(DefinitionId id) => _triggers.TryGet(id, out TriggerDefinition? found) ? found : null;
}
