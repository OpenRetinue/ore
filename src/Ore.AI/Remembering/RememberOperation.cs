// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Runtime.InteropServices;
using Ore.AI.Threats;
using Ore.Content;
using Ore.Navigation;
using Ore.Physics;
using Ore.Simulation;
using Ore.Simulation.Actors;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.AI.Remembering;

/// <summary>Changes what an observer knows, in the list of their awareness, and tells what came of it.</summary>
internal sealed class RememberOperation(
    AwarenessOptions options, ThreatValue threats, GroupMemory memory, ListKind<KnownRow> rows, ListKind<WeakId> knownBy, StateKind<float> halvesIn)
    : Operation<MemoryChange, MemoryOutcome>
{
    internal static readonly ListMatch<KnownRow, WeakId> IsAbout = static (in KnownRow row, in WeakId other) => row.Other == other;

    // Free lists of what changes tell. A list is taken when a change is worked out and given back once it is told, so a list holds
    // nothing between landings.
    [ThreadStatic]
    private static Stack<List<Told>>? _free;

    internal static readonly ListMatch<KnownRow, AlarmState> HasAlarm = static (in KnownRow row, in AlarmState wanted) => row.Alarm == wanted;

    private static readonly Refusal ObserverAway = new("the observer is away") { Kind = new("ore:away") };

    private readonly AwarenessOptions _options = options;
    private readonly ListKind<KnownRow> _rows = rows;
    private readonly ListKind<WeakId> _knownBy = knownBy;
    private readonly GroupMemory _memory = memory;
    private readonly ThreatValue _threats = threats;
    private readonly StateKind<float> _halvesIn = halvesIn;

    protected override void Describe(in MemoryChange request, OperationScope scope)
    {
        scope.AddTarget(request.Observer);
        scope.AddTarget(request.Table);
        scope.AllowChange(request.Table, _rows);
        if (request.Kind is MemoryChangeKind.Notice or MemoryChangeKind.ChangeThreat or MemoryChangeKind.ThreatRate)
        {
            scope.AllowChange(request.Table, _halvesIn);
        }
        if (request.Kind is MemoryChangeKind.Notice or MemoryChangeKind.ChangeThreat && request.Other != default)
        {
            scope.AddTarget(request.Other);
            scope.AllowChange(request.Other, _knownBy);
        }
    }

    protected override Refusal? Check(in MemoryChange request, WorldView world) => request.Kind switch
    {
        MemoryChangeKind.ChangeThreat => CheckThreat(request),
        MemoryChangeKind.Alarm => world.TryFindInList(request.Table, _rows, AlarmState.Due, HasAlarm, out _) ? null : Refusal.Gone,
        not MemoryChangeKind.Notice => null,
        _ => !(request.Amount >= 0 && double.IsFinite(request.Amount)) ? Mistakes.Mistake("{Number} is no amount", number: request.Amount)
            : request.Other == request.Observer ? Mistakes.Mistake("nobody notices themselves")
            : request.Other == default && request.Place is null ? Mistakes.Mistake("it tells neither who nor where")
            : world.IsAway(request.Observer) ? ObserverAway
            : request.Other != default && !IsThere(world, request.Other, _options.Life) ? Refusal.Gone
            : request.Other != default && !world.CanTarget(request.Observer, request.Other) ? Refusal.NotTargetable
            : null,
    };

    protected override MemoryOutcome Resolve(in MemoryChange request, OperationRolls rolls) =>
        new((_free ??= []).TryPop(out List<Told>? free) ? free : []);

    protected override bool CanBeReplaced(in MemoryOutcome outcome) => false;

    protected override void Apply(in MemoryChange request, in MemoryOutcome outcome, OperationChanges changes)
    {
        if (!TryChangeOne(request, outcome.Told, changes))
        {
            ChangeTable(request, outcome.Told, changes);
        }
    }

    // Most changes are about one whom the observer knows. A table can be long, so for them it is not read and written as a whole.
    private bool TryChangeOne(in MemoryChange request, List<Told> told, OperationChanges changes)
    {
        if (request.Kind is not (MemoryChangeKind.Notice or MemoryChangeKind.Attack or MemoryChangeKind.Died) || request.Other == default)
        {
            return false;
        }
        WeakId other = new(request.Other);
        if (!changes.World.TryFindInList(request.Table, _rows, other, IsAbout, out KnownRow row))
        {
            return request.Kind != MemoryChangeKind.Notice;
        }
        switch (request.Kind)
        {
            case MemoryChangeKind.Notice:
                changes.ReplaceInList(request.Table, _rows, other, IsAbout, Renew(request, row, told, changes));
                break;
            case MemoryChangeKind.Attack:
                changes.ReplaceInList(request.Table, _rows, other, IsAbout, row with { HasAttacked = true });
                break;
            case MemoryChangeKind.Died:
                changes.RemoveFromList(request.Table, _rows, other, IsAbout);
                told.Add(new Told(ToldKind.Forgotten, request.Other, default, row.Place, false, 0));
                break;
        }
        told.Add(new Told(ToldKind.Changed, default, default, default, false, 0));
        return true;
    }

    private void ChangeTable(in MemoryChange request, List<Told> told, OperationChanges changes)
    {
        WorldView world = changes.World;
        using RentedList<KnownRow> rows = new();
        world.GetList(request.Table, _rows, rows.List);
        switch (request.Kind)
        {
            case MemoryChangeKind.Notice:
                Notice(world, request, rows.List, told, changes);
                break;
            case MemoryChangeKind.Look:
                Look(world, request, rows.List, told, changes);
                break;
            case MemoryChangeKind.Alarm:
                Alarm(rows.List);
                break;
            case MemoryChangeKind.Forget:
                ForgetDue(world, rows.List, told);
                break;
            case MemoryChangeKind.ChangeThreat:
                ChangeThreat(world, request, rows.List, told, changes);
                break;
            case MemoryChangeKind.ThreatRate:
                UpdateRate(world, request, rows.List, changes);
                break;
        }
        changes.SetList(request.Table, _rows, CollectionsMarshal.AsSpan(rows.List));
        long next = long.MaxValue;
        foreach (KnownRow row in rows.List)
        {
            next = Math.Min(next, row.ForgetTick);
        }
        told.Add(new Told(ToldKind.Changed, default, default, default, false, 0) { ForgetTick = next });
    }

    protected override void Tell(in MemoryChange request, in MemoryOutcome outcome, OperationEvents events)
    {
        EntityId observer = request.Observer;
        foreach (Told told in outcome.Told)
        {
            switch (told.Kind)
            {
                case ToldKind.Noticed:
                    events.Tell(observer, new Noticed(observer, told.Other, told.How, told.Place, told.Flag) { HeardFrom = told.HeardFrom });
                    break;
                case ToldKind.LostSight:
                    events.Tell(observer, new LostSightOf(observer, told.Other, told.Place));
                    break;
                case ToldKind.Forgotten:
                    events.Tell(observer, new Forgotten(observer, told.Other, told.Place));
                    break;
                case ToldKind.Nearness:
                    events.Tell(observer, new NearnessChanged(observer, told.Other, told.Place, told.Flag));
                    break;
                case ToldKind.ThreatRose:
                    events.Tell(observer, new ThreatRose(observer, told.Other, told.Threat, told.How) { HeardFrom = told.HeardFrom, IsByMood = told.Flag });
                    break;
                case ToldKind.ThreatFell:
                    events.Tell(observer, new ThreatFell(observer, told.Other, told.Threat) { IsByMood = told.Flag });
                    break;
                case ToldKind.StruckUnseen:
                    events.Tell(observer, new StruckUnseen(observer, told.Other, told.Place));
                    break;
                case ToldKind.Changed:
                    events.Tell(new KnownChanged(observer, told.ForgetTick));
                    break;
            }
        }
        outcome.Told.Clear();
        _free!.Push(outcome.Told);
    }

    // Of somebody whom the observer knows already. They are never forgotten sooner for it.
    private KnownRow Renew(in MemoryChange request, KnownRow row, List<Told> told, OperationChanges changes)
    {
        WorldView world = changes.World;
        long tick = world.Tick;
        EntityId other = request.Other;
        double added = ThreatOf(world, request, changes);
        double threat = row.GetThreat(tick, HalvesInTicks(world, request.Table)) + added;
        row = row with { Threat = threat, ThreatTick = tick, LastTick = tick, RoseTick = added > 0 ? tick : row.RoseTick, HasAttacked = row.HasAttacked || IsAttack(request) };
        if (!row.IsSeen)
        {
            NavigationPlace place = request.Place ?? (IsThere(world, other, _options.Life) ? world.GetPlace(other) : row.Place);
            row = row with
            {
                How = request.How,
                Place = place,
                ForgetTick = Math.Max(row.ForgetTick, ForgetTickOf(world, request, request.How, request.Since, changes)),
            };
        }
        if (added > 0)
        {
            told.Add(new Told(ToldKind.ThreatRose, other, request.How, default, false, threat) { HeardFrom = request.HeardFrom });
        }
        if (!row.IsSeen && IsBlow(request))
        {
            told.Add(new Told(ToldKind.StruckUnseen, other, default, row.Place, false, 0));
        }
        return row;
    }

    private void Notice(WorldView world, in MemoryChange request, List<KnownRow> rows, List<Told> told, OperationChanges changes)
    {
        long tick = world.Tick;
        EntityId observer = request.Observer;
        EntityId other = request.Other;
        if (rows.Count == 0)
        {
            SetRate(world, request, changes);
        }
        DropGone(world, rows);
        while (rows.Count >= _options.MostKnown)
        {
            Forget(world, rows, StalestOf(rows), told);
        }
        bool isSeen = other != default && request.How == NoticedBy.Sight;
        NavigationPlace at = request.Place ?? world.GetPlace(other);
        double first = ThreatOf(world, request, changes);
        long forget = isSeen ? long.MaxValue : ForgetTickOf(world, request, request.How, request.Since, changes);
        rows.Add(new KnownRow(other == default ? default : new WeakId(other), request.How, at, isSeen, IsJustSeen: false, IsNear: false, AlarmAfter(request.How), first, tick, forget, tick, first > 0 ? tick : null) { HasAttacked = IsAttack(request) });
        told.Add(new Told(ToldKind.Noticed, other, request.How, at, isSeen, 0) { HeardFrom = request.HeardFrom });
        if (first > 0)
        {
            told.Add(new Told(ToldKind.ThreatRose, other, request.How, default, request.IsByMood, first) { HeardFrom = request.HeardFrom });
        }
        if (IsBlow(request))
        {
            told.Add(new Told(ToldKind.StruckUnseen, other, default, at, false, 0));
        }
        if (other != default)
        {
            AddKnownBy(world, observer, other, changes);
        }
    }

    private static bool IsAttack(in MemoryChange request) => request.Harm is not null || request.How == NoticedBy.Shot;

    // On the observer, and not on a friend who tells of it.
    private static bool IsBlow(in MemoryChange request) =>
        request.Harm is { } harm ? harm.IsStrike && harm.Target == request.Observer : request.How == NoticedBy.Shot;

    // Who knows somebody, in the order in which they came to know them. It can hold some who no longer exist or have forgotten them, so
    // whoever reads it asks each. To look for those takes the whole table of each, so whoever is added looks at two only, which keeps them
    // from ever being many more than the others.
    private void AddKnownBy(WorldView world, EntityId observer, EntityId other, OperationChanges changes)
    {
        const int Checked = 2;
        using RentedList<WeakId> knownBy = new();
        world.GetList(other, _knownBy, knownBy.List);
        WeakId added = new(observer);
        knownBy.List.Remove(added);
        for (int check = 0; check < Checked && knownBy.List.Count > 0; check++)
        {
            // Spread over the list, and the same after a load.
            int index = (int)((((ulong)world.Tick * 2654435761) + (ulong)check) % (ulong)knownBy.List.Count);
            if (!world.TryResolve(knownBy.List[index], out EntityId known) || !Knows(world, known, other))
            {
                knownBy.List.RemoveAt(index);
            }
        }
        knownBy.List.Add(added);
        changes.SetList(other, _knownBy, CollectionsMarshal.AsSpan(knownBy.List));
    }

    // Whoever is no longer in the world goes without a word, since nobody could be told who it was.
    private bool Knows(WorldView world, EntityId observer, EntityId other) =>
        Awareness.TryFindTable(world, observer, out EntityId table) && world.TryFindInList(table, _rows, new WeakId(other), IsAbout, out _);

    private static void DropGone(WorldView world, List<KnownRow> rows)
    {
        for (int index = rows.Count - 1; index >= 0; index--)
        {
            if (rows[index].Other != default && !world.TryResolve(rows[index].Other, out _))
            {
                rows.RemoveAt(index);
            }
        }
    }

    private void Look(WorldView world, in MemoryChange request, List<KnownRow> rows, List<Told> told, OperationChanges changes)
    {
        long tick = world.Tick;
        EntityId observer = request.Observer;
        for (int index = 0; index < rows.Count; index++)
        {
            KnownRow row = rows[index];
            if (row.Other == default)
            {
                continue;
            }
            if (!world.TryResolve(row.Other, out EntityId other) || !world.Exists(other))
            {
                rows.RemoveAt(index--);
                continue;
            }
            bool sees = request.Range > 0 && IsThere(world, other, _options.Life)
                && Awareness.IsInRange(world, observer, other, request.Range)
                && world.CanTarget(observer, other)
                && CanNotice(world, request, other, changes)
                && world.IsClear(observer, other, SolidFor.Sight);
            if (sees)
            {
                NavigationPlace place = world.GetPlace(other);
                if (!row.IsSeen)
                {
                    row = row with { Alarm = AlarmAfter(NoticedBy.Sight) };
                    told.Add(new Told(ToldKind.Noticed, other, NoticedBy.Sight, place, true, 0));
                }
                float near = row.IsNear ? request.Near * SightRule.ShareToLose : request.Near;
                bool isNear = near > 0 && Awareness.IsInRange(world, observer, other, near);
                if (isNear != row.IsNear)
                {
                    told.Add(new Told(ToldKind.Nearness, other, default, place, isNear, 0));
                }
                else if (row.IsSeen && !row.IsJustSeen && place == row.Place)
                {
                    continue;
                }
                rows[index] = row with { How = NoticedBy.Sight, Place = place, IsSeen = true, IsJustSeen = !row.IsSeen, IsNear = isNear, ForgetTick = long.MaxValue, LastTick = tick };
            }
            else if (row.IsSeen)
            {
                rows[index] = row with { IsSeen = false, IsJustSeen = false, IsNear = false, ForgetTick = ForgetTickOf(world, request, row.How, since: null, changes), LastTick = tick };
                told.Add(new Told(ToldKind.LostSight, other, default, row.Place, false, 0));
            }
        }
        if (request.Memory != default)
        {
            Hear(world, request, rows, changes);
        }
    }

    private bool CanNotice(WorldView world, in MemoryChange request, EntityId other, OperationChanges changes)
    {
        try
        {
            return _options.CanNotice(world, request.Observer, other);
        }
        catch (Exception error)
        {
            changes.ReportFailure(request.Table, "Whether an observer can notice somebody", other, error);
            return false;
        }
    }

    // What somebody was told by a friend is not told again.
    private AlarmState AlarmAfter(DefinitionId how) => _options.Alarms is null || how == NoticedBy.Friend ? AlarmState.None : AlarmState.Due;

    private static void Alarm(List<KnownRow> rows)
    {
        for (int index = 0; index < rows.Count; index++)
        {
            rows[index] = rows[index] with { Alarm = rows[index].Alarm == AlarmState.Due ? AlarmState.Given : AlarmState.None };
        }
    }

    // What friends have seen since of those who are out of sight.
    private void Hear(WorldView world, in MemoryChange request, List<KnownRow> rows, OperationChanges changes)
    {
        using RentedList<GroupSighting> heard = new();
        _memory.Read(world, request.Memory, request.Observer, request.MemoryRange, heard.List, out Exception? error);
        if (error is not null)
        {
            changes.ReportFailure(request.Table, GroupMemory.MemoryQuestion, request.Observer, error);
        }
        foreach (GroupSighting one in heard.List)
        {
            int index = IndexOf(rows, one.Other);
            if (index >= 0 && rows[index] is { IsSeen: false } row && one.Tick > row.LastTick)
            {
                rows[index] = row with
                {
                    How = NoticedBy.Friend,
                    Place = one.Place,
                    ForgetTick = Math.Max(row.ForgetTick, ForgetTickOf(world, request, NoticedBy.Friend, one.Tick, changes)),
                    LastTick = one.Tick,
                };
            }
        }
    }

    private static void ForgetDue(WorldView world, List<KnownRow> rows, List<Told> told)
    {
        for (int index = 0; index < rows.Count; index++)
        {
            if (rows[index].ForgetTick <= world.Tick)
            {
                Forget(world, rows, index--, told);
            }
        }
    }

    private void UpdateRate(WorldView world, in MemoryChange request, List<KnownRow> rows, OperationChanges changes)
    {
        double before = HalvesInTicks(world, request.Table);
        for (int index = 0; index < rows.Count; index++)
        {
            rows[index] = rows[index] with { Threat = rows[index].GetThreat(world.Tick, before), ThreatTick = world.Tick };
        }
        SetRate(world, request, changes);
    }

    private void SetRate(WorldView world, in MemoryChange request, OperationChanges changes)
    {
        if (_threats.FindHalvesIn(world, request.Observer) is { } seconds)
        {
            changes.Set(request.Table, _halvesIn, seconds);
        }
        else if (world.Has(request.Table, _halvesIn))
        {
            changes.Clear(request.Table, _halvesIn);
        }
    }

    private static Refusal? CheckThreat(in MemoryChange request) =>
        !(request.Factor >= 0 && double.IsFinite(request.Factor)) ? Mistakes.Mistake("a threat cannot be multiplied by {Number}", number: request.Factor)
            : !double.IsFinite(request.Added) ? Mistakes.Mistake("{Number} cannot be added to a threat", number: request.Added)
            : request.ShareOfGreatest is { } share && !(share >= 0 && double.IsFinite(share)) ? Mistakes.Mistake("{Number} is no share of a threat", number: share)
            : request.Other == request.Observer ? Mistakes.Mistake("nobody is a threat to themselves")
            : null;

    private void ChangeThreat(WorldView world, in MemoryChange request, List<KnownRow> rows, List<Told> told, OperationChanges changes)
    {
        double halvesIn = HalvesInTicks(world, request.Table);
        WeakId wanted = request.Other == default ? default : new WeakId(request.Other);
        double least = 0;
        if (request.ShareOfGreatest is { } share)
        {
            foreach (KnownRow row in rows)
            {
                least = row.Other == wanted ? least : Math.Max(least, share * row.GetThreat(world.Tick, halvesIn));
            }
        }
        bool isKnown = false;
        for (int index = 0; index < rows.Count; index++)
        {
            KnownRow row = rows[index];
            if (row.Other == default || (request.Other != default && row.Other != wanted))
            {
                continue;
            }
            isKnown = true;
            double before = row.GetThreat(world.Tick, halvesIn);
            double after = request.ShareOfGreatest is null ? Changed(request, before) : Math.Max(before, least);
            rows[index] = row with { Threat = after, ThreatTick = world.Tick, RoseTick = after > before ? world.Tick : row.RoseTick };
            if (after != before && world.TryResolve(row.Other, out EntityId other))
            {
                told.Add(new Told(after > before ? ToldKind.ThreatRose : ToldKind.ThreatFell, other, NoticedBy.ThreatChange, default, request.IsByMood, after));
            }
        }
        double first = request.ShareOfGreatest is null ? Changed(request, 0) : least;
        if (!isKnown && first > 0 && request.Other != default && !world.IsAway(request.Observer) && IsThere(world, request.Other, _options.Life)
            && world.CanTarget(request.Observer, request.Other))
        {
            Notice(world, request with { How = NoticedBy.ThreatChange, Threat = first }, rows, told, changes);
        }
    }

    private static double Changed(in MemoryChange request, double threat) => Math.Max(0, (threat * request.Factor) + request.Added);

    private static void Forget(WorldView world, List<KnownRow> rows, int index, List<Told> told)
    {
        KnownRow row = rows[index];
        rows.RemoveAt(index);
        EntityId other = default;
        if (row.Other == default || world.TryResolve(row.Other, out other))
        {
            told.Add(new Told(ToldKind.Forgotten, other, default, row.Place, false, 0));
        }
    }

    // Those out of sight go before those in sight, and of them whoever changed longest ago.
    private static int StalestOf(List<KnownRow> rows)
    {
        int stalest = 0;
        for (int index = 1; index < rows.Count; index++)
        {
            KnownRow row = rows[index];
            KnownRow other = rows[stalest];
            if ((!row.IsSeen && other.IsSeen) || (row.IsSeen == other.IsSeen && row.LastTick < other.LastTick))
            {
                stalest = index;
            }
        }
        return stalest;
    }

    internal static int IndexOf(List<KnownRow> rows, WeakId other)
    {
        for (int index = 0; index < rows.Count; index++)
        {
            if (rows[index].Other == other)
            {
                return index;
            }
        }
        return -1;
    }

    // The dead are not there to be noticed, though their bodies may lie in sight.
    internal static bool IsThere(WorldView world, EntityId other, Life life) =>
        world.Exists(other) && !world.IsAway(other) && world.TryGetPlace(other, out _)
        && !(world.Has(other, life) && life.GetCondition(world, other) == LifeCondition.Dead);

    private long ForgetTickOf(WorldView world, in MemoryChange request, DefinitionId how, long? since, OperationChanges changes)
    {
        float seconds = _memory.MemorySecondsOf(world, request.Observer, how, out Exception? error);
        if (error is not null)
        {
            changes.ReportFailure(request.Table, GroupMemory.MemoryQuestion, request.Observer, error);
        }
        return TickAfter(world, seconds, since);
    }

    /// <summary>When somebody is forgotten who is remembered for some time, from now or from a tick on.</summary>
    internal static long TickAfter(WorldView world, float seconds, long? since = null) =>
        float.IsPositiveInfinity(seconds) ? long.MaxValue : (since ?? world.Tick) + Math.Max(1, (long)Math.Round(seconds * world.TicksPerSecond));

    private double ThreatOf(WorldView world, in MemoryChange request, OperationChanges changes)
    {
        try
        {
            return request.Threat ?? _threats.Of(world, new ThreatMade(request.Observer, request.Other, request.How, request.Amount) { Harm = request.Harm });
        }
        catch (Exception error)
        {
            changes.ReportFailure(request.Table, "How much of a threat somebody is", request.Other, error);
            return 0;
        }
    }

    private double HalvesInTicks(WorldView world, EntityId table) => Awareness.HalvesInTicks(world, table, _halvesIn, _options);
}
