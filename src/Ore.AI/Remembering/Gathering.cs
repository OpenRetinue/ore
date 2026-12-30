// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Runtime.InteropServices;
using Ore.Content;
using Ore.Navigation;
using Ore.Physics.Shapes;
using Ore.Simulation;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.AI.Remembering;

/// <summary>A rule that gathers what is done in a step with <see cref="Gathering"/>, and says who hears of it and what they are told.</summary>
internal interface ITellsGathered
{
    /// <summary>Finds all who may hear of any of it, each once.</summary>
    void FindListeners(RuleContext rule, List<Gathered> rows, List<EntityId> listeners);

    /// <summary>Whether there is still something to tell of whoever did it, who exists.</summary>
    bool CanTellOf(RuleContext rule, EntityId source, in Gathered one);

    /// <summary>Whether somebody within its range, who can act, hears of it.</summary>
    /// <param name="rule">The use that tells it.</param>
    /// <param name="listener">Who might hear.</param>
    /// <param name="source">Who did it.</param>
    /// <param name="one">What they did.</param>
    /// <param name="threat">The threat that comes of it, for one that asks for it by itself.</param>
    bool Hears(RuleContext rule, EntityId listener, EntityId source, in Gathered one, out double threat);

    /// <summary>What somebody is told of a deed of which they hear, if it says anything new.</summary>
    bool TryFindNews(RuleContext rule, EntityId listener, in Deed deed, List<Deed> deeds, in Gathered first, out MemoryChange news);
}

/// <summary>All that one source did by one ability, as far as a listener hears of it.</summary>
internal readonly record struct Deed(EntityId Source, DefinitionId How, DefinitionId Ability, bool IsHarm)
{
    public bool IsHeard { get; init; }

    public double Amount { get; init; }

    public double Threat { get; init; }

    /// <summary>Where the nearest one stood to whom it was done, of those of whom they hear.</summary>
    public Vector3 Nearest { get; init; }

    /// <summary>The first that they hear of, by its place in the list.</summary>
    public int First { get; init; }
}

/// <summary>Finds who may hear of what was done to one.</summary>
internal delegate void FindFor<in T>(WorldView world, in Gathered one, T with, List<EntityId> found);

/// <summary>Gathers what is done to many in a step and tells it once to each whom it concerns, or an area that strikes many would be told as often to each of the others.</summary>
internal sealed class Gathering(Awareness awareness, ListKind<Gathered> rows, GatherOperation gather)
{
    // What is asked for in one call waits all at once, and the places for it are kept from then on.
    private const int MostToldAtOnce = 64;

    private readonly Awareness _awareness = awareness;
    private readonly ListKind<Gathered> _rows = rows;
    private readonly GatherOperation _gather = gather;

    // Whom a call has found already.
    [ThreadStatic]
    private static HashSet<EntityId>? _found;

    // Whom the telling that goes on still has to tell, for all its portions. It ends within its step, and no two go on at once.
    [ThreadStatic]
    private static List<EntityId>? _listeners;

    // By the source, the place of its first deed.
    [ThreadStatic]
    private static Dictionary<WeakId, int>? _firstDeeds;

    /// <summary>When it is told: after bodies have moved and shots have flown, and before anybody decides.</summary>
    public const StepPhase Phase = StepPhase.Volumes;

    public void Add(RuleContext rule, EntityId use, in Gathered added) => rule.Request(_gather, new Gather(use, added)).MayBeRefused();

    /// <summary>Drops what is not told yet.</summary>
    public void Drop(RuleContext rule) => rule.Request(_gather, new Gather(rule.Id, null, int.MaxValue)).MayBeRefused();

    /// <summary>Finds each once who may hear of what was done to one of those in the list.</summary>
    /// <param name="world">The world.</param>
    /// <param name="rows">What was done.</param>
    /// <param name="with">What <paramref name="find"/> needs.</param>
    /// <param name="find">Finds them for one of the rows, in place of what the list has.</param>
    /// <param name="listeners">Gets them, in the order in which they are found.</param>
    public static void FindForEach<T>(WorldView world, List<Gathered> rows, T with, FindFor<T> find, List<EntityId> listeners)
    {
        listeners.Clear();
        HashSet<EntityId> found = _found ??= [];
        found.Clear();
        using RentedList<EntityId> some = new();
        for (int index = 0; index < rows.Count; index++)
        {
            if (IsFirstTo(rows, index))
            {
                find(world, rows[index], with, some.List);
                foreach (EntityId one in some.List)
                {
                    if (found.Add(one))
                    {
                        listeners.Add(one);
                    }
                }
            }
        }
    }

    private static bool IsFirstTo(List<Gathered> rows, int index)
    {
        for (int before = 0; before < index; before++)
        {
            if (rows[before].To == rows[index].To && rows[before].From == rows[index].From)
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>Tells each listener once of each source and ability. What was gathered is gone after that, also if a rule fails meanwhile.</summary>
    public void Tell(RuleContext rule, ITellsGathered teller)
    {
        using RentedList<Gathered> rows = new();
        rule.World.GetList(rule.Id, _rows, rows.List);
        int count = rows.List.Count;
        if (count == 0)
        {
            return;
        }
        // A call that fails takes back all that it has asked for. So nothing that a game can make fail is asked in the one that drops what is told.
        rule.Request(_gather, new Gather(rule.Id, null))
            .Then((Gathering: this, Teller: teller, Count: count), static (rule, _, state) => state.Gathering.TellAll(rule, state.Teller, state.Count))
            .MayBeRefused();
        // What is done in answer to the telling comes after these, and is for the next step.
        rule.Request(_gather, new Gather(rule.Id, null, count)).MayBeRefused();
    }

    private void TellAll(RuleContext rule, ITellsGathered teller, int count)
    {
        using RentedList<Gathered> rows = new();
        if (!TryGetRows(rule, count, rows.List))
        {
            return;
        }
        using RentedList<int> deedOf = new();
        using RentedList<Deed> deeds = new();
        FindDeeds(rule, teller, rows.List, deedOf.List, deeds.List);
        using RentedList<EntityId> listeners = new();
        teller.FindListeners(rule, rows.List, listeners.List);
        int most = Math.Max(1, MostToldAtOnce / Math.Max(1, deeds.List.Count));
        if (listeners.List.Count <= most)
        {
            Tell(rule, teller, rows.List, deedOf.List, deeds.List, listeners.List);
            return;
        }
        List<EntityId> all = _listeners ??= [];
        all.Clear();
        all.AddRange(listeners.List);
        // Side by side, since a chain of requests may not be long. Each changes nothing itself, and what it tells lands before the next.
        for (int first = 0; first < listeners.List.Count; first += most)
        {
            rule.Request(_gather, new Gather(rule.Id, null))
                .Then((Gathering: this, Teller: teller, First: first, Most: most, Count: count),
                    static (rule, _, state) => state.Gathering.TellSome(rule, state.Teller, state.First, state.Most, state.Count))
                .MayBeRefused();
        }
    }

    private void TellSome(RuleContext rule, ITellsGathered teller, int first, int most, int count)
    {
        using RentedList<Gathered> rows = new();
        if (!TryGetRows(rule, count, rows.List))
        {
            return;
        }
        using RentedList<EntityId> listeners = new();
        listeners.List.AddRange(CollectionsMarshal.AsSpan(_listeners).Slice(first, Math.Min(most, _listeners!.Count - first)));
        using RentedList<int> deedOf = new();
        using RentedList<Deed> deeds = new();
        FindDeeds(rule, teller, rows.List, deedOf.List, deeds.List);
        Tell(rule, teller, rows.List, deedOf.List, deeds.List, listeners.List);
    }

    private void TellOne(RuleContext rule, ITellsGathered teller, EntityId listener, int count)
    {
        using RentedList<Gathered> rows = new();
        if (!TryGetRows(rule, count, rows.List))
        {
            return;
        }
        using RentedList<int> deedOf = new();
        using RentedList<Deed> deeds = new();
        FindDeeds(rule, teller, rows.List, deedOf.List, deeds.List);
        using RentedList<EntityId> listeners = new();
        listeners.List.Add(listener);
        Tell(rule, teller, rows.List, deedOf.List, deeds.List, listeners.List);
    }

    // Those that were there as the telling began, if none of them has been dropped.
    private bool TryGetRows(RuleContext rule, int count, List<Gathered> rows)
    {
        rule.World.GetList(rule.Id, _rows, rows);
        if (rows.Count < count)
        {
            return false;
        }
        rows.RemoveRange(count, rows.Count - count);
        return true;
    }

    private void Tell(RuleContext rule, ITellsGathered teller, List<Gathered> rows, List<int> deedOf, List<Deed> deeds, List<EntityId> listeners)
    {
        using RentedList<MemoryChange> news = new();
        foreach (EntityId listener in listeners)
        {
            try
            {
                FindNews(rule, teller, listener, rows, deedOf, deeds, news.List);
            }
            catch (Exception) when (listeners.Count > 1)
            {
                // In a call of its own it fails for this listener alone, and is reported there.
                rule.Request(_gather, new Gather(rule.Id, null))
                    .Then((Gathering: this, Teller: teller, Listener: listener, rows.Count),
                        static (rule, _, state) => state.Gathering.TellOne(rule, state.Teller, state.Listener, state.Count))
                    .MayBeRefused();
                continue;
            }
            foreach (MemoryChange change in news.List)
            {
                _awareness.Notice(rule, change);
            }
        }
    }

    // It reads what the listener knows, which nothing may do once a change of it is asked for. So all is found before any of it is told.
    private void FindNews(
        RuleContext rule, ITellsGathered teller, EntityId listener, List<Gathered> rows, List<int> deedOf, List<Deed> deeds, List<MemoryChange> news)
    {
        news.Clear();
        // They may be gone since the telling began.
        if (!rule.World.Exists(listener) || rule.World.IsAway(listener) || _awareness.Options.Life.CheckThatItCanAct(rule.World, listener) is not null)
        {
            return;
        }
        // Many blows to many listeners are the most of the telling. So a blow is not copied, and what is the same for all of them is found once.
        Span<Deed> heard = CollectionsMarshal.AsSpan(deeds);
        foreach (ref Deed deed in heard)
        {
            deed = deed with { IsHeard = false, Amount = 0, Threat = 0 };
        }
        WeakId self = new(listener);
        bool hasPlace = rule.World.TryGetPlace(listener, out NavigationPlace at);
        rule.World.TryGetBody(listener, out CylinderShape body);
        ReadOnlySpan<Gathered> blows = CollectionsMarshal.AsSpan(rows);
        for (int index = 0; index < blows.Length; index++)
        {
            ref readonly Gathered one = ref blows[index];
            if (deedOf[index] < 0 || one.To == self || (one.Range is { } meters && !(hasPlace && Awareness.IsInRange(one.From, at.Position, body, meters))))
            {
                continue;
            }
            ref Deed deed = ref heard[deedOf[index]];
            if (teller.Hears(rule, listener, deed.Source, one, out double threat))
            {
                bool isNearest = !deed.IsHeard || Vector3.DistanceSquared(one.From, at.Position) < Vector3.DistanceSquared(deed.Nearest, at.Position);
                deed = deed with
                {
                    IsHeard = true,
                    Amount = deed.Amount + one.Amount,
                    Threat = deed.Threat + threat,
                    Nearest = isNearest ? one.From : deed.Nearest,
                    First = deed.IsHeard ? deed.First : index,
                };
            }
        }
        foreach (Deed deed in deeds)
        {
            if (deed.IsHeard && teller.TryFindNews(rule, listener, deed, deeds, rows[deed.First], out MemoryChange change))
            {
                news.Add(change);
            }
        }
    }

    private static void FindDeeds(RuleContext rule, ITellsGathered teller, List<Gathered> rows, List<int> deedOf, List<Deed> deeds)
    {
        Dictionary<WeakId, int> firstDeeds = _firstDeeds ??= [];
        firstDeeds.Clear();
        foreach (Gathered one in rows)
        {
            deedOf.Add(FindDeed(rule, teller, deeds, firstDeeds, one));
        }
    }

    // Returns its place in the list, or -1 if there is nothing to tell of it any more.
    private static int FindDeed(RuleContext rule, ITellsGathered teller, List<Deed> deeds, Dictionary<WeakId, int> firstDeeds, in Gathered one)
    {
        if (!rule.World.TryResolve(one.Source, out EntityId source) || !teller.CanTellOf(rule, source, one))
        {
            return -1;
        }
        Deed wanted = new(source, one.How, one.Harm?.Ability ?? default, one.Harm is not null);
        if (firstDeeds.TryAdd(one.Source, deeds.Count))
        {
            deeds.Add(wanted);
            return deeds.Count - 1;
        }
        for (int index = firstDeeds[one.Source]; index < deeds.Count; index++)
        {
            if (deeds[index] == wanted)
            {
                return index;
            }
        }
        deeds.Add(wanted);
        return deeds.Count - 1;
    }
}
