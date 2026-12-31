// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.AI.Routines;
using Ore.AI.Targets;
using Ore.Navigation;
using Ore.Simulation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Facts;
using Ore.Simulation.Movement;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.AI.Decisions;

/// <summary>What a <see cref="Choice{TSettings}"/> can ask, and how it answers.</summary>
public readonly ref struct DecisionContext
{
    private readonly List<EntityId> _rules;
    private readonly EntityId _forced;
    private readonly float _sightRange;
    private readonly EntityId _anchor;
    private readonly NavigationPlace? _anchorPlace;
    private readonly KeepNear? _lastKeepNear;
    private readonly bool _ignoresSomebody;
    private readonly EntityId _investigates;

    /// <param name="brains">Know whom others attack, and what the game says.</param>
    /// <param name="world">The world.</param>
    /// <param name="actor">Who decides.</param>
    /// <param name="its">The rule of their brain.</param>
    /// <param name="brain">What that rule says.</param>
    /// <param name="rules">All rules of the actor, which are read once for all choices.</param>
    internal DecisionContext(Brains brains, WorldView world, EntityId actor, EntityId its, Brain brain, List<EntityId> rules)
    {
        Brains = brains;
        World = world;
        Actor = actor;
        (Rule, Period, _lastKeepNear) = (its, brain.Period, brain.LastKeepNear);
        _rules = rules;
        EntityId guarded = default;
        NavigationPlace? home = null;
        Routine? routine = null;
        EntityId routineRule = default;
        bool isBeforeLeader = false;
        foreach (EntityId rule in rules)
        {
            if (world.IsIdle(rule))
            {
                continue;
            }
            switch (world.GetParameters(rule))
            {
                case Guard guard:
                    guarded = guard.Who;
                    break;
                case Home at:
                    home = HomeRule.PlaceOf(world, actor, rule, at);
                    isBeforeLeader = at.BeforeLeader;
                    break;
                case Routine day:
                    (routine, routineRule) = (day, rule);
                    break;
                case ForcedTarget:
                    _forced = rule;
                    break;
                case Sight sight:
                    _sightRange = Math.Max(_sightRange, sight.Range);
                    break;
                case TargetBonus:
                    HasTargetBonus = true;
                    break;
                case Investigates:
                    _investigates = rule;
                    break;
                case KeepsSet:
                    KeepsItsSet = true;
                    break;
                case Ignored:
                    _ignoresSomebody = true;
                    break;
            }
        }
        EntityId leader = world.TryGetGroup(actor, out EntityId group) ? world.GetLeader(group) : default;
        if (IsThere(world, guarded, out NavigationPlace place))
        {
            (_anchor, _anchorPlace) = (guarded, place);
        }
        else if (!(isBeforeLeader && home is not null) && leader != actor && IsThere(world, leader, out place))
        {
            (_anchor, _anchorPlace) = (leader, place);
        }
        else
        {
            // Whom they guard or follow can be away for a moment, such as on a journey.
            bool isAlone = guarded == default && (leader == default || leader == actor);
            EntryIndex = routine is null || !isAlone || (isBeforeLeader && home is not null) ? null : brains.Routines?.FindPresent(world, actor, routine);
            if (EntryIndex is { } index)
            {
                Entry = routine!.Entries[index];
                LeashOnTheWay = RoutineRule.FindLeashOnTheWay(brains, world, actor, routineRule, index);
            }
            _anchorPlace = Entry?.Where ?? home;
        }
    }

    /// <summary>What the game says about deciding.</summary>
    public BrainOptions Options => Brains.Options;

    internal Brains Brains { get; }

    /// <summary>The world as it is now.</summary>
    public WorldView World { get; }

    /// <summary>The actor who decides.</summary>
    public EntityId Actor { get; }

    /// <summary>The rule of the brain, which gives the order. <see cref="Abilities.Check"/> can be asked in its name.</summary>
    public EntityId Rule { get; }

    /// <summary>The target of the order that the brain gave and that still runs, or the default.</summary>
    public EntityId Target { get; internal init; }

    /// <summary>Whom a choice with <see cref="AgainstEnemies.KeepsTarget"/> attacked last, or the default.</summary>
    internal EntityId Kept { get; init; }

    /// <summary>Whether whom the actor follows has set out or stopped, and it is not the turn of the actor yet, see <see cref="KeepNear.SecondsPerRank"/>.</summary>
    internal bool WaitsToSetOut { get; init; }

    /// <summary>The order under way that this choice did not give, or the default. A choice with <see cref="UseAbilities.BetweenOrders"/> can come before it.</summary>
    internal EntityId Below { get; init; }

    /// <summary>Whether a player steers the actor.</summary>
    internal bool IsSteered { get; init; }

    /// <summary>Whether what the actor does by order of somebody else waits now for something that takes time. For a choice that <see cref="Choice{TSettings}.ComesBetweenOrders"/>.</summary>
    /// <param name="between">Which orders wait.</param>
    public bool CanComeBetween(BetweenOrders between)
    {
        ArgumentNullException.ThrowIfNull(between);
        return OrderGap.IsOpen(this, between);
    }

    /// <summary>The enemy whom an order of a player attacks, or the default. They count whatever else a choice asks of enemies, and come first.</summary>
    internal EntityId Ordered { get; init; }

    /// <summary>The order that this choice gave and that still runs, or null.</summary>
    public RuleParameters? Present { get; internal init; }

    /// <summary>A number from 0 to below 1 for a choice among several. It stays the same until an order of the brain has ended, so that nobody
    /// changes their mind on the way.</summary>
    public double Draw { get; internal init; }

    /// <summary>The number from 0 to below 1 that was drawn for a beat of <see cref="UseAbilities.Every"/> that has come and is not used up, or null.</summary>
    internal double? BeatDraw { get; init; }

    /// <summary>Whether the actor stays with the set of weapons in hand for now, see <see cref="KeepsSet"/>.</summary>
    internal bool KeepsItsSet { get; }

    /// <summary>Where somebody unseen has struck the actor from, if they have not looked there yet, see <see cref="Investigate"/>.</summary>
    internal InvestigatesState? Blow => !ForgetsBlow && _investigates != default && World.TryGetState(_investigates, out InvestigatesState blow) ? blow : null;

    /// <summary>Whether that is over with this decision.</summary>
    internal bool ForgetsBlow { get; init; }

    /// <summary>The seconds from one decision to the next.</summary>
    internal float Period { get; }

    /// <summary>The other set of weapons that is weighed, or null for the one in hand.</summary>
    internal int? Set { get; init; }

    /// <summary>Gets what a choice has weighed, if somebody wants an explanation.</summary>
    internal List<AbilityAnswer>? Notes { get; init; }

    /// <summary>Gets which enemies a choice has scored or left out, if somebody wants an explanation.</summary>
    internal List<EnemyAnswer>? Enemies { get; init; }

    /// <summary>Whether somebody wants an explanation of this decision, such as a debug view. Only then is the reason of
    /// <see cref="No"/> or <see cref="Rest"/> read, so a choice builds a reason with numbers in it only then.</summary>
    public bool IsExplaining => Notes is not null;

    /// <summary>Whom the actor lets go with this decision, or the default.</summary>
    internal EntityId LetGo { get; init; }

    /// <summary>Whether the actor lets go of their target with this decision, since it led too far.</summary>
    public bool LetsGo => LetGo != default;

    /// <summary>An answer with an order.</summary>
    /// <param name="order">The parameters of the order.</param>
    /// <param name="target">Whom it is for, or the default. Another target replaces the order, and the same one lets it
    /// go on. The order ends when they die or are removed.</param>
    /// <param name="isRenewed">Whether it takes the place of <see cref="Present"/> also for the same target, such as since the goal has moved.
    /// </param>
    public static Chosen Order(RuleParameters order, EntityId target = default, bool isRenewed = false)
    {
        ArgumentNullException.ThrowIfNull(order);
        return new Chosen { Order = order, Target = target, IsRenewed = isRenewed };
    }

    /// <summary>The answer that this does not apply now, so that the next choice is asked.</summary>
    public static Chosen No(string why) => new() { Why = why };

    /// <summary>The answer to do nothing. No further choice is asked.</summary>
    public static Chosen Rest(string why) => new() { Why = why, IsRest = true };

    /// <summary>The entry of their <see cref="Routine"/> that says where the actor belongs, or null if something else does.</summary>
    internal RoutineEntry? Entry { get; }

    /// <summary>The place of <see cref="Entry"/> in the routine.</summary>
    internal int? EntryIndex { get; }

    /// <summary>Where a leash counts from while the actor is on the way to the place of <see cref="Entry"/>, or null once they have been there.</summary>
    internal NavigationPlace? LeashOnTheWay { get; }

    /// <summary>Whether a choice only breaks off a fight, since another one below it leads to where the actor belongs.</summary>
    internal bool OnlyBreaksOff(KeepNear choice) => !ReferenceEquals(choice, _lastKeepNear);

    /// <summary>Finds where the actor belongs: near whom they <see cref="Guard"/>, else near the leader of their group, else where their <see cref="Routine"/> has them at this hour, else at their
    /// <see cref="Home"/>, which can count <see cref="Home.BeforeLeader"/>.</summary>
    /// <param name="who">Whom they belong to, or the default for a place.</param>
    /// <param name="place">Where that is now.</param>
    public bool TryGetAnchor(out EntityId who, out NavigationPlace place)
    {
        who = _anchor;
        place = _anchorPlace ?? default;
        return _anchorPlace is not null;
    }

    /// <summary>Finds from where it counts how far a fight leads the actor away: where they belong, or on the way there where the fight found them.</summary>
    internal bool TryGetLeashPlace(out NavigationPlace place)
    {
        place = LeashOnTheWay ?? _anchorPlace ?? default;
        return _anchorPlace is not null;
    }

    /// <summary>Whether the actor leaves somebody alone for now, see <see cref="Ignored"/>.</summary>
    public bool Ignores(EntityId other)
    {
        if (other == default)
        {
            return false;
        }
        if (other == LetGo)
        {
            return true;
        }
        if (_ignoresSomebody)
        {
            for (int index = 0; index < _rules.Count; index++)
            {
                if (World.GetParameters(_rules[index]) is Ignored ignored && ignored.Other == other)
                {
                    return ignored.RetryAfter is not { } retry || World.GetTimeLeft(_rules[index]) > ignored.Seconds - retry;
                }
            }
        }
        return false;
    }

    /// <summary>Whether the actor could not attack somebody a short while ago, so that others go before them, also once they are no longer
    /// ignored.</summary>
    internal bool HasFailedAgainst(EntityId other)
    {
        if (_ignoresSomebody && other != Target)
        {
            for (int index = 0; index < _rules.Count; index++)
            {
                if (World.GetParameters(_rules[index]) is Ignored { RetryAfter: not null } ignored && ignored.Other == other)
                {
                    return true;
                }
            }
        }
        return false;
    }

    /// <summary>Whether an attack on somebody would stay near enough to where the actor belongs, see <see cref="BrainOptions.GetLeash"/>.
    /// </summary>
    /// <param name="target">Whom.</param>
    /// <param name="place">Where they are said to be.</param>
    /// <param name="threat">How much of a threat they are.</param>
    public bool MayBegin(EntityId target, NavigationPlace place, double threat) => IsOnLeash(target, place, threat, isBeginning: true);

    /// <summary>Finds the only one whom the actor may attack now, see <see cref="ForcedTarget"/>.</summary>
    public bool TryGetForcedTarget(out EntityId other)
    {
        other = _forced == default ? default : World.GetSource(_forced);
        if (other == default || !World.Exists(other) || (((ForcedTarget)World.GetParameters(_forced)).NeedsSight && !Options.Awareness.Sees(World, Actor, other)))
        {
            other = default;
            return false;
        }
        return true;
    }

    /// <summary>Whether the actor has a <see cref="TargetBonus"/>.</summary>
    internal bool HasTargetBonus { get; }

    /// <summary>What each <see cref="TargetBonus"/> of the actor adds to the score of an enemy.</summary>
    internal double GetTargetBonus(FactScope enemy)
    {
        double sum = 0;
        for (int index = 0; index < _rules.Count; index++)
        {
            if (!World.IsIdle(_rules[index]) && World.GetParameters(_rules[index]) is TargetBonus bonus && bonus.When?.Holds(enemy) != false)
            {
                sum += bonus.Add;
            }
        }
        return sum;
    }

    /// <summary>Over which distance nearness counts, in metres: up to the limit of a choice, or else to the range of sight, or 0 for somebody who has neither.</summary>
    internal float GetReach(float within) => float.IsFinite(within) ? within : float.IsFinite(_sightRange) ? _sightRange : 0;

    /// <summary>Whom the actor breaks off an ability for, if they can go for them, see <see cref="ForcedTarget.InterruptsAbility"/>, or the default.</summary>
    internal EntityId FindWhomToInterruptFor() => TryGetForcedTarget(out EntityId other) && ((ForcedTarget)World.GetParameters(_forced)).InterruptsAbility ? other : default;

    /// <summary>Whether somebody is there and lives, and the actor can target them and would fight them.</summary>
    public bool IsEnemy(EntityId other) => IsEnemy(Options, World, Actor, other);

    /// <summary>How many somebody knows for whom <see cref="IsEnemy(EntityId)"/> holds.</summary>
    internal static int CountEnemies(BrainOptions options, WorldView world, EntityId actor)
    {
        using RentedList<KnownOther> known = new();
        options.Awareness.FindKnown(world, actor, known.List);
        int count = 0;
        foreach (KnownOther other in known.List)
        {
            count += IsEnemy(options, world, actor, other.Other) ? 1 : 0;
        }
        return count;
    }

    internal static bool IsEnemy(BrainOptions options, WorldView world, EntityId actor, EntityId other) =>
        IsThere(world, other, out _) && options.Life.CheckThatItLives(world, other) is null && world.CanTarget(actor, other)
        && options.IsHostile(world, actor, other);

    /// <summary>Whether somebody is the actor, whom they guard, their leader, a member of their group, or summoned by one of these.</summary>
    internal bool IsOneOfTheirs(EntityId who)
    {
        for (EntityId one = who; one != default; one = MakerOf(World, one))
        {
            if (one == Actor || one == _anchor)
            {
                return true;
            }
            if (World.TryGetGroup(one, out EntityId group) && group == GroupOf(World, Actor))
            {
                return true;
            }
        }
        return false;
    }

    // Of somebody who was summoned, it is that of whoever summoned them.
    private static EntityId GroupOf(WorldView world, EntityId who)
    {
        for (EntityId one = who; one != default; one = MakerOf(world, one))
        {
            if (world.TryGetGroup(one, out EntityId group))
            {
                return group;
            }
        }
        return default;
    }

    private static EntityId MakerOf(WorldView world, EntityId made) => Abilities.TryGetOrigin(world, made, out AbilityOrigin origin) ? origin.User : default;

    internal void Note(AbilityDefinition ability, EntityId target, Refusal? why, AbilityWorth worth = default) =>
        Notes?.Add(new AbilityAnswer(ability.Id, target, why, worth) { Set = Set });

    internal bool IsOnLeash(EntityId target, NavigationPlace place, double threat, bool isBeginning)
    {
        if (Options.GetLeash is not { } getLeash || !TryGetLeashPlace(out NavigationPlace anchor))
        {
            return true;
        }
        Vector3 own = World.GetPlace(Actor).Position;
        float leash = getLeash(World, new Pursuit(Actor, target, anchor, Vector3.Distance(own, place.Position), threat)
        {
            IsBeginning = isBeginning,
            World = World,
        });
        return Vector3.Distance(own, anchor.Position) <= leash
            && (!isBeginning || Vector3.Distance(place.Position, anchor.Position) <= leash);
    }

    private static bool IsThere(WorldView world, EntityId who, out NavigationPlace place)
    {
        place = default;
        return who != default && world.Exists(who) && !world.IsAway(who) && world.TryGetPlace(who, out place);
    }
}
