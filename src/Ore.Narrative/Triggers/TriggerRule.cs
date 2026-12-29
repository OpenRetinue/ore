// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using Ore.Content;
using Ore.Narrative.Quests;
using Ore.Simulation;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Commands;
using Ore.Simulation.Facts;
using Ore.Simulation.Items;
using Ore.Simulation.Regions;
using Ore.Simulation.Rules;
using Ore.Simulation.Spawning;
using Ore.Simulation.State;
using Ore.Simulation.Things;
using Ore.Simulation.Triggers;
using Ore.Simulation.Volumes;

namespace Ore.Narrative.Triggers;

[NoAllocation]
internal sealed class TriggerRule(LevelTriggers triggers)
    : Rule<RunTrigger, TriggerMemory>, IReactTo<Attached>, IReactTo<TriggerChanged>, IReactTo<TriggerBegins>, IReactTo<TriggerLooksAgain>, IReactTo<TriggerFinds>, IReactTo<NextHasLeft>, IReactTo<TriggerTurned>, IReactTo<TriggerFired>,
        IReactTo<QuestChanged>, IReactTo<TalkEnded>, IReactInRole<EnteredVolume, AsPlace>, IReactInRole<LeftVolume, AsPlace>, IReactInRole<VolumeChanged, AsPlace>, IReactInRole<VolumeCreated, AsPlace>, IReactInRole<VolumeRemoved, AsPlace>,
        IReactInRole<Died, AsPlace>, IReactInRole<Harmed, AsPlace>, IReactInRole<Struck, AsPlace>, IReactInRole<Signal, AsPlace>, IReactInRole<UseRefused, AsPlace>, IReactInRole<SpawnedOne, AsPlace>, IReactInRole<SpawnedDied, AsPlace>, IReactInRole<SpawnerCleared, AsPlace>, IReactInRole<ItemMoved, AsPlace>,
        IReactInRole<FactChanged, AsPlace>, IReactToTimer<TriggerTimer>
{
    private readonly LevelTriggers _triggers = triggers;

    protected override Lifetime? GetLifetime(RunTrigger parameters) => Lifetime.UntilRemoved;

    protected override bool IsLasting(RunTrigger parameters) => true;

    protected override TriggerMemory GetLasting(WorldView world, EntityId rule, in TriggerMemory state) => state with
    {
        Activator = state.Activator with { Who = null },
        Speaker = state.Speaker with { Who = null },
        Listener = state.Listener with { Who = null },
    };

    public void React(RuleContext rule, in Attached happened)
    {
        TriggerPlan plan = _triggers.GetPlan(Parameters(rule).Trigger)!;
        WorldTriggers present = WorldTriggers.Of(rule.World, _triggers.Index);
        present.Saved.Remove(plan.Trigger.Id, out SavedTrigger? saved);
        SetState(rule, new TriggerMemory
        {
            State = saved?.State ?? plan.Fresh,
            Activator = new(Who: null, saved?.Activator),
            Speaker = new(Who: null, saved?.Speaker),
            Listener = new(Who: null, saved?.Listener),
            CoolsDownUntilItActs = saved is { State.IsCoolingDown: true, CoolsDownForSeconds: null },
            On = plan.On,
            When = plan.When,
        });
        if (saved?.ActsAfterSeconds is { } acts)
        {
            rule.StartTimer(TriggerTimer.Act, acts);
        }
        if (saved?.CoolsDownForSeconds is { } cools)
        {
            rule.StartTimer(TriggerTimer.Cooldown, cools);
        }
        present.Add(plan, rule.Id);
        present.LookLater(plan);
    }

    public void React(RuleContext rule, in TriggerBegins happened) => SetState(rule, State(rule) with { HasBegun = true, HasToFind = true });

    public void React(RuleContext rule, in TriggerLooksAgain happened)
    {
        if (_triggers.GetPlan(Parameters(rule).Trigger) is { } plan)
        {
            if (State(rule).HasToFind)
            {
                SetState(rule, State(rule) with { HasToFind = false });
                if (AskToTakeWhoIsInside(rule, plan, allHaveCrossed: true))
                {
                    // After them, since what has happened before a load may let it fire for the first of them.
                    rule.Request(_triggers.LookAgain, happened);
                    return;
                }
            }
            Look(rule, plan, State(rule), allHaveCrossed: true);
        }
    }

    public void React(RuleContext rule, in TriggerFinds happened)
    {
        if (IsStillInside(rule.World, happened))
        {
            Note(rule, Happening.FoundInside, happened.Volume, happened.Who, allHaveCrossed: happened.AllHaveCrossed);
        }
    }

    public void React(RuleContext rule, in NextHasLeft happened) => Note(rule, Happening.Left, happened.Volume, happened.Who, left: happened.Reason);

    public void React(RuleContext rule, in TriggerChanged happened)
    {
        TriggerMemory memory = State(rule);
        if (_triggers.GetPlan(Parameters(rule).Trigger) is not { } plan || plan.Fits(memory))
        {
            return;
        }
        if (memory.On != plan.On)
        {
            memory = memory with { State = memory.State with { Holding = 0, Happened = 0, HasFiredForThis = false } };
        }
        memory = memory with { On = plan.On, When = plan.When };
        SetState(rule, memory);
        Look(rule, plan, memory);
    }

    public void React(RuleContext rule, in TriggerTurned happened)
    {
        if (happened.Trigger == Parameters(rule).Trigger && _triggers.GetPlan(happened.Trigger) is { } plan)
        {
            TriggerMemory memory = State(rule);
            // First, since a function of the game may throw as the trigger looks.
            SetState(rule, memory with { State = memory.State.WithOff(happened.IsOff) });
            Look(rule, plan, State(rule));
            if (memory.State.IsOff && !happened.IsOff)
            {
                // It cannot fire before it knows whether a place is empty, and would remember only the last who is found.
                if (State(rule).SeemsLeft)
                {
                    SetState(rule, State(rule) with { HasToFind = true });
                }
                else
                {
                    AskToTakeWhoIsInside(rule, plan, allHaveCrossed: false);
                }
            }
        }
    }

    public void React(RuleContext rule, in TriggerFired happened)
    {
        if (happened.Trigger == Parameters(rule).Trigger)
        {
            SetState(rule, State(rule) with { IsActing = false });
        }
        bool looks = NoteSignal(rule, happened.Trigger, happened.Activator);
        // Its cooldown can be over, and only now it has done everything.
        if (!looks && happened.Trigger == Parameters(rule).Trigger && _triggers.GetPlan(happened.Trigger) is { } plan)
        {
            Look(rule, plan, State(rule));
        }
    }

    public void React(RuleContext rule, in QuestChanged happened)
    {
        if (_triggers.GetPlan(Parameters(rule).Trigger) is { } plan)
        {
            Look(rule, plan, State(rule));
        }
    }

    public void React(RuleContext rule, in TalkEnded happened)
    {
        NoteTalk(rule, happened, happened.Speaker, happened.Listener);
        NoteTalk(rule, happened, happened.Listener, happened.Speaker);
    }

    public void ReactInRole(RuleContext rule, in EnteredVolume happened, AsPlace role)
    {
        if (rule.World.TryGetName(happened.Volume, out DefinitionId name))
        {
            Note(rule, Happening.Entered, name, happened.Who);
        }
    }

    public void ReactInRole(RuleContext rule, in LeftVolume happened, AsPlace role)
    {
        if (rule.World.TryGetName(happened.Volume, out DefinitionId name))
        {
            Note(rule, Happening.Left, name, happened.Who, left: happened.Reason);
        }
    }

    public void ReactInRole(RuleContext rule, in VolumeChanged happened, AsPlace role) => NoteSwitched(rule, happened.Volume);

    public void ReactInRole(RuleContext rule, in VolumeCreated happened, AsPlace role) => NoteSwitched(rule, happened.Volume);

    public void ReactInRole(RuleContext rule, in VolumeRemoved happened, AsPlace role) => NoteSwitched(rule, happened.Volume);

    public void ReactInRole(RuleContext rule, in Died happened, AsPlace role)
    {
        if (rule.World.TryGetName(happened.Who, out DefinitionId name))
        {
            Note(rule, Happening.Died, name, happened.Source);
        }
    }

    public void ReactInRole(RuleContext rule, in Harmed happened, AsPlace role) => NoteHarm(rule, happened.Outcome);

    public void ReactInRole(RuleContext rule, in Struck happened, AsPlace role)
    {
        if (rule.World.TryGetName(happened.Outcome.Context.Target, out DefinitionId name))
        {
            Note(rule, Happening.Struck, name, happened.Outcome.Context.Source);
        }
        NoteHarm(rule, happened.Outcome);
    }

    public void ReactInRole(RuleContext rule, in Signal happened, AsPlace role)
    {
        if (rule.World.TryGetName(happened.Thing, out DefinitionId name))
        {
            NoteSignal(rule, name, happened.By);
        }
    }

    public void ReactInRole(RuleContext rule, in UseRefused happened, AsPlace role)
    {
        if (rule.World.TryGetName(happened.Thing, out DefinitionId name))
        {
            Note(rule, Happening.Refused, name, happened.User);
        }
    }

    public void ReactInRole(RuleContext rule, in SpawnedOne happened, AsPlace role)
    {
        if (!happened.IsReturning && rule.World.TryGetName(happened.Spawner, out DefinitionId name))
        {
            Note(rule, Happening.Spawned, name, happened.Who);
        }
    }

    public void ReactInRole(RuleContext rule, in SpawnedDied happened, AsPlace role)
    {
        if (rule.World.TryGetName(happened.Spawner, out DefinitionId name))
        {
            Note(rule, Happening.SpawnedDied, name, happened.Source);
        }
    }

    public void ReactInRole(RuleContext rule, in SpawnerCleared happened, AsPlace role)
    {
        if (rule.World.TryGetName(happened.Spawner, out DefinitionId name))
        {
            Note(rule, Happening.Cleared, name, default);
        }
    }

    public void ReactInRole(RuleContext rule, in ItemMoved happened, AsPlace role)
    {
        if (happened.Name != default)
        {
            Note(rule, Happening.Taken, happened.Name, happened.By != default ? happened.By : FindCarrier(rule.World, happened.To));
        }
    }

    public void ReactInRole(RuleContext rule, in FactChanged happened, AsPlace role)
    {
        if (_triggers.GetPlan(Parameters(rule).Trigger) is { } plan)
        {
            Look(rule, plan, State(rule));
        }
    }

    public void ReactToTimer(RuleContext rule, TriggerTimer timer, int times)
    {
        TriggerMemory memory = State(rule);
        if (_triggers.GetPlan(Parameters(rule).Trigger) is not { } plan)
        {
            return;
        }
        switch (timer)
        {
            case TriggerTimer.Cooldown:
                memory = memory with { State = memory.State.AfterCooldown() };
                // First, since a function of the game may throw as the trigger looks.
                SetState(rule, memory);
                Look(rule, plan, memory);
                break;
            case TriggerTimer.Act:
                memory = memory with { State = memory.CoolsDownUntilItActs ? memory.State.AfterCooldown() : memory.State };
                SetState(rule, memory);
                Act(rule, plan, TriggerPeople.Find(rule.World, memory));
                // Last, since nothing would ever reset it after a call that has thrown.
                SetState(rule, memory with { IsActing = true });
                break;
        }
    }

    // Each in a request of their own, so that all that the trigger does for one lands before the next. Returns whether there is anybody.
    private bool AskToTakeWhoIsInside(RuleContext rule, TriggerPlan plan, bool allHaveCrossed)
    {
        bool isAnybody = false;
        for (int at = 0; at < plan.FindsInside.Length; at++)
        {
            List<EntityId> found = WorldTriggers.Of(rule.World, _triggers.Index).Found;
            if (LevelTriggers.TryFindInside(rule.World, plan.FindsInside[at], found))
            {
                for (int index = 0; index < found.Count; index++)
                {
                    rule.Request(_triggers.FindNext, new TriggerFinds(rule.Owner, plan.FindsInside[at].Id, found[index], allHaveCrossed));
                    isAnybody = true;
                }
            }
        }
        return isAnybody;
    }

    private bool IsStillInside(WorldView world, in TriggerFinds happened)
    {
        if (!world.Exists(happened.Who) || !world.TryFind(happened.Volume, out EntityId volume))
        {
            return false;
        }
        List<EntityId> found = WorldTriggers.Of(world, _triggers.Index).Found;
        world.FindVolumesOf(happened.Who, found);
        return found.Contains(volume);
    }

    private void NoteSwitched(RuleContext rule, EntityId volume)
    {
        if (rule.World.TryGetName(volume, out DefinitionId name))
        {
            Note(rule, Happening.Switched, name, default);
        }
    }

    private void NoteHarm(RuleContext rule, in HarmOutcome outcome)
    {
        if (outcome.LifeLost > 0 && rule.World.TryGetName(outcome.Context.Target, out DefinitionId name))
        {
            Note(rule, Happening.Harmed, name, outcome.Context.Source);
        }
    }

    private void NoteTalk(RuleContext rule, in TalkEnded talk, EntityId who, EntityId with)
    {
        if (rule.World.TryGetName(who, out DefinitionId name))
        {
            Note(rule, Happening.TalkEnded, name, with, talk);
        }
    }

    // An item can go into a bag that somebody carries.
    private static EntityId FindCarrier(WorldView world, EntityId holder)
    {
        while (world.IsItem(holder) && world.TryGetHolder(holder, out EntityId outer))
        {
            holder = outer;
        }
        return holder;
    }

    private bool NoteSignal(RuleContext rule, DefinitionId name, EntityId by) => Note(rule, Happening.Signal, name, by);

    private bool HasHappened(WorldView world, TriggerCause cause, Happening what, DefinitionId name, EntityId by, LeftVolumeReason? left) => what switch
    {
        Happening.Entered => cause.Entered?.Id == name && _triggers.IsFor(world, cause, by),
        // Of whoever is removed, nothing is left to ask about.
        Happening.Left => cause.Left?.Id == name && left is { } reason && Counts(cause, reason) && world.Exists(by) && _triggers.IsFor(world, cause, by),
        Happening.FoundInside => cause.FoundInside?.Id == name && _triggers.IsFor(world, cause, by),
        Happening.Died => cause.Died?.Id == name,
        Happening.Harmed => cause.Harmed?.Id == name,
        Happening.Struck => cause.Struck?.Id == name,
        Happening.Signal => cause.Signal == name,
        Happening.Refused => cause.Refused?.Id == name,
        Happening.Spawned => cause.Spawned?.Id == name,
        Happening.SpawnedDied => cause.SpawnedDied?.Id == name,
        Happening.Cleared => cause.Cleared?.Id == name,
        Happening.TalkEnded => cause.TalkEnded?.Id == name,
        Happening.Taken => cause.Taken?.Id == name,
        _ => false,
    };

    private static bool Counts(TriggerCause cause, LeftVolumeReason reason)
    {
        if (cause.Reasons is not { } reasons)
        {
            return reason == LeftVolumeReason.Outside;
        }
        for (int index = 0; index < reasons.Count; index++)
        {
            if (reasons[index] == reason)
            {
                return true;
            }
        }
        return false;
    }

    private static bool HasChanged(TriggerCause cause, Happening what, DefinitionId name)
    {
        if ((cause.Inside ?? cause.Empty) is not null ? what is Happening.Entered or Happening.Left or Happening.Switched : what == Happening.Entered && cause.Entered is not null)
        {
            for (int index = 0; index < cause.Volumes.Count; index++)
            {
                if (cause.Volumes[index].Id == name)
                {
                    return true;
                }
            }
        }
        return false;
    }

    // Returns whether it has looked whether the trigger fires.
    private bool Note(RuleContext rule, Happening what, DefinitionId name, EntityId by, TalkEnded? talk = null, LeftVolumeReason? left = null, bool allHaveCrossed = false)
    {
        if (_triggers.GetPlan(Parameters(rule).Trigger) is not { } plan)
        {
            return false;
        }
        WorldView world = rule.World;
        TriggerMemory memory = State(rule);
        IReadOnlyList<TriggerCause> causes = plan.Trigger.On;
        bool happens = false;
        TriggerPeople people = TriggerPeople.Find(world, memory) with { Activator = by };
        if (talk is { } ended)
        {
            people = people with { Speaker = ended.Speaker, Listener = ended.Listener };
        }
        if (memory is { HasBegun: true, State: { IsOff: false, IsCoolingDown: false } } && HasAnyHappened(world, causes, what, name, by, left) && WhenHolds(rule, plan, people))
        {
            for (int index = 0; index < causes.Count; index++)
            {
                if (HasHappened(world, causes[index], what, name, by, left))
                {
                    happens = true;
                    memory = memory with { State = memory.State.WithHappened(index) };
                }
            }
            memory = memory with
            {
                Activator = Remembered.Of(world, by),
                Speaker = talk is null ? memory.Speaker : Remembered.Of(world, people.Speaker),
                Listener = talk is null ? memory.Listener : Remembered.Of(world, people.Listener),
            };
        }
        if (!happens)
        {
            bool changes = false;
            for (int index = 0; index < causes.Count && !changes; index++)
            {
                changes = HasChanged(causes[index], what, name);
            }
            if (!changes)
            {
                return false;
            }
        }
        Look(rule, plan, memory, happens ? people : null, allHaveCrossed);
        return true;
    }

    private bool HasAnyHappened(WorldView world, IReadOnlyList<TriggerCause> causes, Happening what, DefinitionId name, EntityId by, LeftVolumeReason? left)
    {
        for (int index = 0; index < causes.Count; index++)
        {
            if (HasHappened(world, causes[index], what, name, by, left))
            {
                return true;
            }
        }
        return false;
    }

    /// <param name="rule">The rule.</param>
    /// <param name="plan">The trigger.</param>
    /// <param name="memory">What it remembers.</param>
    /// <param name="now">Who has the roles since something has happened now, or null if nothing has.</param>
    /// <param name="allHaveCrossed">Whether nobody crosses any more in this step. Before that, a place that everybody has left may still
    /// get somebody, so whether it is empty is left open.</param>
    private void Look(RuleContext rule, TriggerPlan plan, TriggerMemory memory, TriggerPeople? now = null, bool allHaveCrossed = false)
    {
        if (!memory.HasBegun || memory.State.TimesFired >= plan.Settings.MostTimes)
        {
            SetState(rule, memory);
            return;
        }
        WorldView world = rule.World;
        WorldTriggers present = WorldTriggers.Of(world, _triggers.Index);
        present.NoteLook(plan, world.Tick);
        IReadOnlyList<TriggerCause> causes = plan.Trigger.On;
        TriggerState state = memory.State;
        EntityId inside = default;
        bool seemsLeft = false;
        for (int index = 0; index < causes.Count; index++)
        {
            if (causes[index].Inside is { } places)
            {
                EntityId first = FindInside(world, causes[index], places, out _, out bool isKnown);
                inside = inside == default ? first : inside;
                seemsLeft |= first == default && isKnown && state.IsHolding(index);
                state = first != default || (isKnown && allHaveCrossed) ? state.WithHolding(index, first != default) : state;
            }
            else if (causes[index].Empty is { } empty)
            {
                bool isAnybodyThere = FindInside(world, causes[index], empty, out bool isThere, out bool isKnown) != default;
                bool isEmpty = !isAnybodyThere && isThere;
                seemsLeft |= isEmpty && isKnown && !state.IsHolding(index);
                state = isAnybodyThere || (isKnown && (!isEmpty || allHaveCrossed)) ? state.WithHolding(index, isEmpty) : state;
            }
        }
        memory = memory with { SeemsLeft = seemsLeft && !allHaveCrossed };
        if (memory.SeemsLeft)
        {
            present.LookLater(plan);
        }
        if (memory.SeemsLeft || memory.IsActing)
        {
            SetState(rule, memory with { State = state });
            return;
        }
        TriggerPeople people = now ?? TriggerPeople.Find(world, memory);
        people = now is null && inside != default ? people with { Activator = inside } : people;
        state = causes.Count == 0 ? state.WithHolding(0, WhenHolds(rule, plan, people)) : state;
        if (!state.TryFire(plan.Settings, out TriggerState next) || (causes.Count > 0 && !WhenHolds(rule, plan, people)))
        {
            SetState(rule, memory with { State = state });
            return;
        }
        (float delay, float cooldown) = (plan.Trigger.Delay ?? 0, plan.Trigger.Cooldown ?? 0);
        SetState(rule, memory with
        {
            State = next,
            Activator = people.Activator == default ? memory.Activator with { Who = null } : Remembered.Of(world, people.Activator),
            CoolsDownUntilItActs = cooldown <= delay,
        });
        if (cooldown > delay)
        {
            rule.StartTimer(TriggerTimer.Cooldown, cooldown);
        }
        if (delay > 0)
        {
            rule.StartTimer(TriggerTimer.Act, delay);
        }
        else
        {
            Act(rule, plan, people);
        }
    }

    // Each action is done in a call of its own, since it may read what the one before has changed.
    private void Act(RuleContext rule, TriggerPlan plan, in TriggerPeople people)
    {
        FactScope scope = people.Rent(_triggers.Names, rule.World);
        for (int index = 0; index < plan.Trigger.Sets.Count; index++)
        {
            FactChange change = plan.Trigger.Sets[index];
            if (change.Fact.Role is not { } role || scope.Has(role))
            {
                rule.SetFact(change.For(scope, people.Activator)).IfRefused(plan.Actions.Reports);
            }
        }
        scope.Return();
        EntityId world = rule.World.Entity;
        for (int index = 0; index < plan.Actions.All.Count; index++)
        {
            rule.Request(_triggers.Act, new TriggerActs(world, plan.Trigger.Id, index, people));
        }
        rule.Request(_triggers.Fire, new TriggerFired(world, plan.Trigger.Id, people.Activator));
    }

    private bool WhenHolds(RuleContext rule, TriggerPlan plan, in TriggerPeople people)
    {
        if (plan.Trigger.When is not { } when)
        {
            return true;
        }
        if (!people.Have(rule.World, plan.WhenRoles))
        {
            return false;
        }
        FactScope scope = people.Rent(_triggers.Names, rule.World);
        try
        {
            return when.Holds(scope);
        }
        catch (Exception error)
        {
            ConditionFailed(rule, plan, error);
            return false;
        }
        finally
        {
            scope.Return();
        }
    }

    // Made when a condition fails.
    [IgnoreAllocation]
    private static void ConditionFailed(RuleContext rule, TriggerPlan plan, Exception error) =>
        rule.ReportError($"A condition of the trigger '{plan.Trigger.Id}' failed: {error}");

    // While one of the places is not in the world because nobody is near, what held before goes on as long as nobody is found in the others.
    // The one who was created first, of the first place where somebody is. Who sleeps there counts, but can do nothing, so somebody awake comes before them.
    private EntityId FindInside(WorldView world, TriggerCause cause, IReadOnlyList<DefinitionReference<PlacedThing>> places, out bool isThere, out bool isKnown)
    {
        isThere = false;
        isKnown = true;
        EntityId sleeper = default;
        List<EntityId> found = WorldTriggers.Of(world, _triggers.Index).Found;
        for (int at = 0; at < places.Count; at++)
        {
            if (LevelTriggers.TryFindInside(world, places[at], found))
            {
                isThere = true;
                for (int index = 0; index < found.Count; index++)
                {
                    if ((sleeper != default && world.IsAway(found[index])) || !_triggers.IsFor(world, cause, found[index]))
                    {
                        continue;
                    }
                    if (!world.IsAway(found[index]))
                    {
                        return found[index];
                    }
                    sleeper = found[index];
                }
                isKnown &= sleeper != default || !(world.TryFind(places[at].Id, out EntityId volume) && AreAnyToCome(world, cause, volume));
            }
            else if (WorldRegions.WillBeMade(world, places[at].Id))
            {
                isKnown = false;
            }
        }
        return sleeper;
    }

    private bool AreAnyToCome(WorldView world, TriggerCause cause, EntityId volume)
    {
        IReadOnlyList<EntityId> arriving = WorldRegions.FindArriving(world, volume);
        for (int index = 0; index < arriving.Count; index++)
        {
            if (_triggers.IsFor(world, cause, arriving[index]))
            {
                return true;
            }
        }
        // Nobody can say of those who are still to be made whether they are of the kind of 'who'.
        return cause.Who is null && (Spawners.AreAnyToReturn(world, volume) || WorldRegions.AreAnyToReturn(world, volume));
    }
}
