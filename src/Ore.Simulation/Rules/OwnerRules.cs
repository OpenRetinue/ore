// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Runtime.InteropServices;
using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <summary>The rules of each owner in the order of attachment, which is that of their identifiers. The storage lists them
/// in no particular order.</summary>
internal sealed class OwnerRules(Func<EntityId, Rule>? ruleOf = null, RuleKinds? kinds = null)
{
    // Enough for somebody whom many have hit or slowed, which can come late.
    private const int RoomOfList = 32;
    // The stock at the start, and how many are made at once when little of it is left. That is when a rule is attached, so that a question makes none.
    private const int StartingLists = 128;
    private const int LeastLists = 64;
    private const int ListsAtOnce = 32;
    private const int StartingOwners = 64;
    private const int OwnersAtOnce = 16;

    // Each owner keeps what its rules answer by itself, since one table for all owners would double at once in a large world.
    private readonly Dictionary<EntityId, OwnedRules> _owners = [];
    private readonly Stack<OwnedRules> _freeOwners = new(StartingOwners);
    private readonly Stack<List<EntityId>> _freeLists = new(StartingLists);
    private int _ownersMade;
    private int _listsMade;

    /// <summary>A number that rises whenever an owner is given a rule or loses one.</summary>
    public long Changes { get; private set; }

    /// <inheritdoc cref="DictionaryGrowth.GrowAhead"/>
    public bool GrowAhead() => _owners.GrowAhead();

    /// <summary>The rules of an owner, or null when it has none.</summary>
    [NoAllocation]
    public List<EntityId>? Of(EntityId owner) => _owners.GetValueOrDefault(owner)?.All;

    /// <summary>The rules of an owner that answer a kind of call, the interface that the call casts to, or null when it has none.
    /// </summary>
    public List<EntityId>? Of(EntityId owner, Type kind)
    {
        if (!_owners.TryGetValue(owner, out OwnedRules? owned))
        {
            return null;
        }
        int number = kinds!.NumberOf(kind);
        if (owned.Unanswered.Contains(number))
        {
            return null;
        }
        // Made when first asked for, and filled again in the same list when asked after the rules have changed, so that a list keeps the room it grew to.
        int index = owned.FindAnswered(number);
        List<EntityId>? uses = index < 0 ? null : owned.Answered[index].Uses;
        if (index >= 0 && owned.Answered[index].Version == owned.Version)
        {
            return uses;
        }
        uses?.Clear();
        foreach (EntityId use in owned.All)
        {
            if (kinds.Answers(ruleOf!(use), kind, number))
            {
                (uses ??= TakeList()).Add(use);
            }
        }
        if (uses is not { Count: > 0 })
        {
            owned.Unanswered.Add(number);
            return null;
        }
        KindRules answered = new(number, owned.Version, uses);
        if (index < 0)
        {
            owned.Answered.Add(answered);
        }
        else
        {
            owned.Answered[index] = answered;
        }
        return uses;
    }

    public void Add(EntityId owner, EntityId use)
    {
        Changes++;
        if (!_owners.TryGetValue(owner, out OwnedRules? owned))
        {
            owned = TakeOwner();
            _owners.Add(owner, owned);
        }
        if (kinds is not null && _freeLists.Count < LeastLists)
        {
            MakeLists(_listsMade == 0 ? StartingLists : ListsAtOnce);
        }
        owned.Change();
        owned.All.Insert(~owned.All.BinarySearch(use, ByAge.Instance), use);
    }

    public void Remove(EntityId owner, EntityId use)
    {
        Changes++;
        OwnedRules owned = _owners[owner];
        owned.Change();
        owned.All.RemoveAt(owned.All.BinarySearch(use, ByAge.Instance));
        if (owned.All.Count == 0)
        {
            _owners.Remove(owner);
            foreach (KindRules answered in owned.Answered)
            {
                answered.Uses.Clear();
                _freeLists.Push(answered.Uses);
            }
            owned.Answered.Clear();
            _freeOwners.Push(owned);
        }
    }

    private OwnedRules TakeOwner()
    {
        if (_freeOwners.Count == 0)
        {
            int more = _ownersMade == 0 ? StartingOwners : OwnersAtOnce;
            _ownersMade += more;
            // Room to take back every one, so that the end of many at once never grows the stack.
            _freeOwners.EnsureCapacity(_ownersMade);
            for (int count = 0; count < more; count++)
            {
                _freeOwners.Push(new OwnedRules());
            }
        }
        return _freeOwners.Pop();
    }

    private List<EntityId> TakeList()
    {
        if (_freeLists.Count == 0)
        {
            MakeLists(1);
        }
        return _freeLists.Pop();
    }

    private void MakeLists(int more)
    {
        _listsMade += more;
        _freeLists.EnsureCapacity(_listsMade);
        for (int count = 0; count < more; count++)
        {
            _freeLists.Push(new List<EntityId>(RoomOfList));
        }
    }

    /// <summary>The rules of an owner that answered a kind of call when they were last asked. They still do while the version is that of the owner.</summary>
    private readonly record struct KindRules(int Kind, int Version, List<EntityId> Uses);

    private sealed class OwnedRules
    {
        // Few of the kinds that are asked have an answer, so those are found one by one, and one bit is kept for each of the others.
        public KindSet Unanswered { get; } = new();

        public List<EntityId> All { get; } = new(RoomOfList);

        public List<KindRules> Answered { get; } = new(RoomOfList);

        public int Version { get; private set; }

        public void Change()
        {
            Version++;
            Unanswered.Clear();
        }

        public int FindAnswered(int kind)
        {
            ReadOnlySpan<KindRules> answered = CollectionsMarshal.AsSpan(Answered);
            for (int index = 0; index < answered.Length; index++)
            {
                if (answered[index].Kind == kind)
                {
                    return index;
                }
            }
            return -1;
        }
    }

    private sealed class ByAge : IComparer<EntityId>
    {
        public static readonly ByAge Instance = new();

        public int Compare(EntityId left, EntityId right) => left.Serial.CompareTo(right.Serial);
    }
}
