// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.AI.Moods;
using Ore.AI.Remembering;
using Ore.AI.Threats;
using Ore.Content;
using Ore.Navigation;
using Ore.Physics.Shapes;
using Ore.Simulation;
using Ore.Simulation.Combat;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.AI;

/// <summary>Reads and tells what actors know about others.</summary>
public sealed class Awareness
{
    internal static readonly StackId Stack = new("ai:known");

    private readonly AwarenessOptions _options;
    private readonly RememberOperation _remember;
    private readonly ListKind<KnownRow> _rows;
    private readonly ListKind<WeakId> _knownBy;
    private readonly StateKind<float> _halvesIn;

    internal Awareness(
        AwarenessOptions options, ThreatValue threats, RememberOperation remember, ListKind<KnownRow> rows, ListKind<WeakId> knownBy, StateKind<float> halvesIn, ListKind<Gathered> gathered,
        GatherOperation gather)
    {
        (_options, Threats, _remember, _rows, _knownBy, _halvesIn) = (options, threats, remember, rows, knownBy, halvesIn);
        Gathering = new Gathering(this, gathered, gather);
    }

    internal ThreatValue Threats { get; }

    internal Gathering Gathering { get; }

    internal AwarenessOptions Options => _options;

    /// <summary>Whether an observer attacks somebody or would do so on sight, as their brain says, or null in a game without <see cref="Decisions.BrainRules.AddBrain"/>.</summary>
    internal Func<WorldView, EntityId, EntityId, bool>? WouldAttack { get; set; }

    // Without brains nobody says who is peaceful, so whoever sees a foe counts as in a fight.
    internal bool IsInFightWith(WorldView world, EntityId observer, EntityId other) =>
        WouldAttack is not { } wouldAttack || (TryGetKnown(world, observer, other, out KnownOther known) && known.Threat > 0) || wouldAttack(world, observer, other);

    /// <summary>Tells an observer about somebody, such as for an alarm, a noise or a taunt: if they know the other already, it is added to that.
    /// They forget as the options say.</summary>
    /// <param name="rule">The rule that tells it.</param>
    /// <param name="observer">Who notices.</param>
    /// <param name="other">Who is noticed, or the default if it is only known where somebody is.</param>
    /// <param name="how">How, such as <see cref="NoticedBy.Sight"/> or an id of the game.</param>
    /// <param name="amount">How much they did, 0 or more. <see cref="ThreatMade"/> asks what threat comes of it.</param>
    /// <param name="place">Where they are said to be, or null for where they are.</param>
    public void Notice(RuleContext rule, EntityId observer, EntityId other, DefinitionId how, double amount = 0, NavigationPlace? place = null) =>
        Notice(rule, new MemoryChange(MemoryChangeKind.Notice, observer, default) { Other = other, How = how, Amount = amount, Place = place });

    internal void Notice(RuleContext rule, in MemoryChange change)
    {
        EntityId observer = change.Observer;
        if (TryFindTable(rule.World, observer, out EntityId table))
        {
            rule.Request(_remember, change with { Table = table }).MayBeRefused();
            return;
        }
        // The first time, the list is made, and whoever made one in the same step already is told once it has landed. The world
        // hears deaths before the first notice lands, so that one which it leads to is heard.
        AttachAwarenessOfAll(rule);
        rule.Attach(new Attach(observer, KnownOthers.Instance), out _)
            .MayBeRefused()
            .Then((Awareness: this, Change: change), static (rule, outcome, state) => state.Awareness.Tell(rule, state.Change with { Table = outcome.Use }))
            .IfRefused((Awareness: this, Change: change), static (rule, _, state) => state.Awareness.TellIfKnown(rule, state.Change));
    }

    /// <summary>Lets an observer remember somebody from now on, as long as when they noticed them first. The threat counts only if they have forgotten them.</summary>
    internal void Remind(RuleContext rule, EntityId observer, EntityId other, DefinitionId how, double threat)
    {
        WorldView world = rule.World;
        if (RememberOperation.IsThere(world, other, _options.Life))
        {
            Notice(rule, new MemoryChange(MemoryChangeKind.Notice, observer, default) { Other = other, How = how, Threat = TryGetKnown(world, observer, other, out _) ? 0 : threat });
        }
    }

    // Of somebody in sight it would say nothing new, and most of what a group is told is of that kind. It reads what the friend knows, so a call
    // may tell each friend once only.
    internal void TellFriend(RuleContext rule, EntityId friend, EntityId other, double amount, NavigationPlace? place, Vector3? heardFrom) =>
        TellFriend(rule, new MemoryChange(MemoryChangeKind.Notice, friend, default) { Other = other, How = NoticedBy.Friend, Amount = amount, Place = place, HeardFrom = heardFrom });

    /// <summary>What a friend is told of harm to others by one source, which has a place.</summary>
    internal static MemoryChange HarmTo(EntityId friend, EntityId source, double amount, DefinitionId how, in HarmContext harm, Vector3 heardFrom) =>
        new(MemoryChangeKind.Notice, friend, default) { Other = source, How = how, Amount = amount, Harm = harm, HeardFrom = heardFrom };

    internal bool Sees(WorldView world, EntityId observer, EntityId other) => TryFindKnown(world, observer, other, out _, out KnownRow row) && row.IsSeen;

    private void TellFriend(RuleContext rule, in MemoryChange change)
    {
        if (IsNews(rule.World, change))
        {
            Notice(rule, change);
        }
    }

    internal bool IsNews(WorldView world, in MemoryChange change) =>
        change.Amount > 0 || !TryFindKnown(world, change.Observer, change.Other, out _, out KnownRow row) || !row.IsSeen || (change.Harm is not null && !row.HasAttacked);

    /// <summary>Lets an observer remember that somebody whom they know has attacked them or a friend.</summary>
    internal void NoteAttack(RuleContext rule, EntityId observer, EntityId attacker)
    {
        if (TryFindAttack(rule.World, observer, attacker, out MemoryChange attack))
        {
            Tell(rule, attack);
        }
    }

    internal bool TryFindAttack(WorldView world, EntityId observer, EntityId attacker, out MemoryChange attack)
    {
        bool isNews = TryFindKnown(world, observer, attacker, out EntityId table, out KnownRow row) && !row.HasAttacked;
        attack = isNews ? new MemoryChange(MemoryChangeKind.Attack, observer, table) { Other = attacker } : default;
        return isNews;
    }

    /// <summary>Whether somebody has attacked an observer or a friend of theirs, as long as the observer knows them, also if it harmed nobody.</summary>
    internal bool HasAttacked(WorldView world, EntityId observer, EntityId attacker) => TryFindKnown(world, observer, attacker, out _, out KnownRow row) && row.HasAttacked;

    /// <summary>Makes somebody more or less of a threat to an observer on purpose. The threat is multiplied by a factor, then something is added, and it is never below 0.
    /// No rule changes what is added. Whoever is not known yet becomes known if a threat comes of it.</summary>
    /// <param name="rule">The rule that changes it.</param>
    /// <param name="observer">Who feels the threat.</param>
    /// <param name="other">Whose threat it is, or the default for everybody whom the observer knows.</param>
    /// <param name="factor">What it is multiplied by, 0 or more. 0 lets the observer forget it, but not that they know the other.</param>
    /// <param name="added">What is added after that.</param>
    public void ChangeThreat(RuleContext rule, EntityId observer, EntityId other, double factor = 1, double added = 0) =>
        ChangeKnownThreat(rule, new MemoryChange(MemoryChangeKind.ChangeThreat, observer, default) { Other = other, Factor = factor, Added = added });

    /// <summary>Raises the threat of somebody to a share of the greatest threat that the observer feels from anybody else. It never lowers it.</summary>
    /// <param name="rule">The rule that changes it.</param>
    /// <param name="observer">Who feels the threat.</param>
    /// <param name="other">Whose threat it is.</param>
    /// <param name="share">The share, 0 or more, such as 1.1 for a tenth above the greatest.</param>
    public void RaiseThreat(RuleContext rule, EntityId observer, EntityId other, double share)
    {
        if (other == default)
        {
            throw new ArgumentException("Nobody is named whose threat rises.", nameof(other));
        }
        ChangeKnownThreat(rule, new MemoryChange(MemoryChangeKind.ChangeThreat, observer, default) { Other = other, Factor = 1, ShareOfGreatest = share });
    }

    /// <summary>Finds everybody who knows somebody, who has known them for the longest time first.</summary>
    internal void FindObservers(WorldView world, EntityId other, List<EntityId> found)
    {
        using RentedList<WeakId> knownBy = new();
        world.GetList(other, _knownBy, knownBy.List);
        foreach (WeakId known in knownBy.List)
        {
            if (world.TryResolve(known, out EntityId observer) && TryFindKnown(world, observer, other, out _, out _))
            {
                found.Add(observer);
            }
        }
    }

    // Without a table nobody is known, so there is nothing to lower.
    private void ChangeKnownThreat(RuleContext rule, in MemoryChange change)
    {
        if (change.Other != default || TryFindTable(rule.World, change.Observer, out _))
        {
            Notice(rule, change with { IsByMood = IsByMood(rule, change.Observer) });
        }
    }

    private static bool IsByMood(RuleContext rule, EntityId observer) =>
        rule.World.GetAttachedBy(rule.Id) is var by && rule.World.Exists(by) && rule.World.TryGetState(by, out MoodState mood) && mood.Feeler == new WeakId(observer);

    /// <summary>Lets the threats to the owner of a rule fade from now on as their rules say.</summary>
    internal void UpdateThreatRate(RuleContext rule)
    {
        if (TryFindTable(rule.World, rule.Owner, out EntityId table))
        {
            Tell(rule, new MemoryChange(MemoryChangeKind.ThreatRate, rule.Owner, table));
        }
    }

    internal static void AttachAwarenessOfAll(RuleContext rule)
    {
        WorldView world = rule.World;
        if (world.FindParameters<AwarenessOfAll>(world.Entity) is null)
        {
            rule.Attach(new Attach(world.Entity, AwarenessOfAll.Instance), out _).MayBeRefused();
        }
    }

    private void Tell(RuleContext rule, in MemoryChange change) => rule.Request(_remember, change).MayBeRefused();

    private void TellIfKnown(RuleContext rule, in MemoryChange change)
    {
        if (TryFindTable(rule.World, change.Observer, out EntityId table))
        {
            Tell(rule, change with { Table = table });
        }
    }

    /// <summary>Finds everybody whom an observer knows, whom they have known for the longest time first.</summary>
    /// <param name="world">The world.</param>
    /// <param name="observer">Who knows them.</param>
    /// <param name="found">Gets them in place of what it has.</param>
    public void FindKnown(WorldView world, EntityId observer, List<KnownOther> found)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(found);
        found.Clear();
        if (!TryFindTable(world, observer, out EntityId table))
        {
            return;
        }
        using RentedList<KnownRow> rows = new();
        world.GetList(table, _rows, rows.List);
        foreach (KnownRow row in rows.List)
        {
            if (row.Other == default)
            {
                found.Add(Read(world, table, default, row));
            }
            else if (world.TryResolve(row.Other, out EntityId other))
            {
                found.Add(Read(world, table, other, row));
            }
        }
    }

    /// <summary>Finds what an observer knows about somebody.</summary>
    public bool TryGetKnown(WorldView world, EntityId observer, EntityId other, out KnownOther known)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (TryFindKnown(world, observer, other, out EntityId table, out KnownRow row))
        {
            known = Read(world, table, other, row);
            return true;
        }
        known = default;
        return false;
    }

    internal bool TryFindKnown(WorldView world, EntityId observer, EntityId other, out EntityId table, out KnownRow row)
    {
        row = default;
        if (other == default || !world.Exists(other) || !TryFindTable(world, observer, out table))
        {
            table = default;
            return false;
        }
        return world.TryFindInList(table, _rows, new WeakId(other), RememberOperation.IsAbout, out row);
    }

    /// <summary>Reads whom an observer knows, in the order in which they noticed them.</summary>
    internal void ReadKnown(WorldView world, EntityId observer, List<KnownRow> found)
    {
        found.Clear();
        if (TryFindTable(world, observer, out EntityId table))
        {
            world.GetList(table, _rows, found);
        }
    }

    internal static bool TryFindTable(WorldView world, EntityId observer, out EntityId table) => world.TryFindRule<KnownOthers>(observer, out table, out _);

    /// <summary>Whether somebody has yet to alarm friends.</summary>
    internal bool IsAlarmDue(WorldView world, EntityId observer) =>
        TryFindTable(world, observer, out EntityId table) && world.TryFindInList(table, _rows, AlarmState.Due, RememberOperation.HasAlarm, out _);

    /// <summary>Asks for the alarm of somebody. <paramref name="give"/> is called once it is known about whom, which are the rows with <see cref="AlarmState.Given"/>.</summary>
    internal void Alarm(RuleContext rule, SightRule sight, Action<RuleContext, MemoryOutcome, SightRule> give)
    {
        if (TryFindTable(rule.World, rule.Owner, out EntityId table))
        {
            rule.Request(_remember, new MemoryChange(MemoryChangeKind.Alarm, rule.Owner, table)).Then(sight, give).MayBeRefused();
        }
    }

    private KnownOther Read(WorldView world, EntityId table, EntityId other, in KnownRow row) =>
        new(table, other, row.How, row.Place, row.IsSeen, row.IsNear, row.GetThreat(world.Tick, HalvesInTicks(world, table, _halvesIn, _options)),
            row.RoseTick is { } rose ? (world.Tick - rose) / (double)world.TicksPerSecond : double.PositiveInfinity);

    internal static double HalvesInTicks(WorldView world, EntityId table, StateKind<float> halvesIn, AwarenessOptions options) =>
        (world.TryGet(table, halvesIn, out float seconds) ? seconds : options.ThreatHalvesIn) * (double)world.TicksPerSecond;

    /// <summary>Whether somebody is so near that an observer could see them. With <see cref="IsInView"/> and
    /// <see cref="WorldView.IsClear(EntityId, EntityId)"/> it is what <see cref="Sight"/> asks, for a game with a way of its own to
    /// notice, such as by degrees.</summary>
    /// <exception cref="InvalidOperationException">One of them has no place.</exception>
    public static bool IsInRange(WorldView world, EntityId observer, EntityId other, float range)
    {
        ArgumentNullException.ThrowIfNull(world);
        return IsInRange(world, world.GetPlace(observer).Position, other, range);
    }

    internal static bool IsInRange(WorldView world, Vector3 from, EntityId other, float range)
    {
        world.TryGetBody(other, out CylinderShape body);
        return IsInRange(from, world.GetPlace(other).Position, body, range);
    }

    internal static bool IsInRange(Vector3 from, Vector3 place, in CylinderShape body, float range) => Vector3.Distance(from, place) - body.Radius <= range;

    /// <summary>Whether somebody is in the angle of view of an observer.</summary>
    /// <param name="world">The world.</param>
    /// <param name="observer">Who looks.</param>
    /// <param name="other">Who could be seen.</param>
    /// <param name="angle">The whole angle in radians.</param>
    /// <exception cref="InvalidOperationException">One of them has no place.</exception>
    public static bool IsInView(WorldView world, EntityId observer, EntityId other, float angle)
    {
        ArgumentNullException.ThrowIfNull(world);
        return angle >= MathF.Tau || world.IsFacing(observer, world.GetPlace(other).Position, angle / 2);
    }
}
