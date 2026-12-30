// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Diagnostics.CodeAnalysis;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Simulation.Facts;
using Ore.Simulation.Items;
using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <content>Finds out which parts of somebody count: items that need something, rules that a skill gives, and rules under a condition.</content>
internal sealed partial class RuleRunner
{
    private const int MostJudgementsInTurn = 16;

    // Whose parts may count or not after the operation that is landing.
    private readonly HashSet<EntityId> _toJudge = [];

    // The bits in KeptValues of what was read when somebody was last judged, for those who read a fact or something that nobody tells of. Nothing that is
    // read escapes, since no kept value is used while somebody is judged.
    private readonly Dictionary<EntityId, ulong> _readWhenJudged = [];

    private static readonly Comparison<EntityId> BySerial = CompareSerials;
    private readonly Dictionary<EntityId, int> _timesJudged = [];

    // Those whose parts started and stopped each other without end when they were last judged, so that they may be left either way.
    private readonly HashSet<EntityId> _givenUp = [];

    // Which parts count, while that is being worked out or something is asked as if.
    private Judgement? _judged;
    private readonly Stack<Judgement> _freeJudgements = new();

    // The rules with a condition.
    private readonly HashSet<EntityId> _underCondition = [];

    // The world is judged for its own rules alone. In _toJudge it stands for everybody.
    private bool _hasToJudgeWorld;

    private bool HasParts => _schema.ItemNeeds is not null || _schema.RuleGivers is not null || _pieces is not null || _underCondition.Count > 0;

    private bool HasToJudge => _toJudge.Count > 0 || _hasToJudgeWorld;

    /// <summary>The worn items that do nothing since a need fails.</summary>
    public IReadOnlyList<IdleItem> FindIdleItems(EntityId wearer)
    {
        Judgement? outer = _judged;
        _judged = new Judgement(outer);
        using RentedList<Part> parts = new();
        try
        {
            Judge(wearer, parts.List);
            return [.. parts.List.Where(static part => part.Item != default && !part.Counts).Select(static part => new IdleItem(part.Item, part.Unmet))];
        }
        finally
        {
            _judged = outer;
        }
    }

    /// <summary>Lets everybody be judged anew, such as after a load, since the content may be another.</summary>
    public void JudgeEverybodyLater()
    {
        if (!HasParts)
        {
            return;
        }
        foreach (EntityId use in Store.With(_schema.GivenBy))
        {
            _toJudge.Add(OwnerOf(use));
        }
        _toJudge.UnionWith(ActingFor.Values);
        foreach (EntityId use in _underCondition)
        {
            JudgeAlone(ActsForOf(use));
        }
    }

    private void JudgeAlone(EntityId who)
    {
        if (who == World)
        {
            _hasToJudgeWorld = true;
        }
        else
        {
            _toJudge.Add(who);
        }
    }

    private void JudgeWhoReadLater(EntityId of, ulong changed)
    {
        if (of == World)
        {
            foreach ((EntityId who, ulong read) in _readWhenJudged)
            {
                if ((read & changed) != 0)
                {
                    JudgeAlone(who);
                }
            }
        }
        else if ((_readWhenJudged.GetValueOrDefault(of) & changed) != 0)
        {
            _toJudge.Add(of);
        }
    }

    private void JudgeLater(EntityId owner)
    {
        if (HasParts)
        {
            _toJudge.Add(owner);
            if (TryGetActingFor(owner, out EntityId wearer))
            {
                _toJudge.Add(wearer);
            }
        }
    }

    private bool IsJudged(EntityId use) => _judged is not null && _judged.Who.Contains(ActsForOf(use));

    public bool IsIdle(EntityId part) =>
        _judged is not null && _judged.IsIdle.TryGetValue(part, out bool isIdle) ? isIdle : Store.Has(part, _schema.Idle);

    // What is set into an item does nothing either while that one does nothing.
    public bool IsIdleItem(EntityId item)
    {
        if (_schema.ItemNeeds is null)
        {
            return false;
        }
        for (EntityId at = item; IsItem(at); at = WhereIs(at).Holder)
        {
            if (IsIdle(at))
            {
                return true;
            }
        }
        return false;
    }

    private void JudgeAll()
    {
        while (HasToJudge)
        {
            if (_toJudge.Remove(World))
            {
                JudgeEverybodyLater();
            }
            if (_hasToJudgeWorld)
            {
                _hasToJudgeWorld = false;
                JudgeNow(World);
            }
            using RentedList<EntityId> all = new();
            all.List.AddRange(_toJudge);
            all.List.Sort(BySerial);
            _toJudge.Clear();
            foreach (EntityId who in all.List)
            {
                if (Exists(who) && !IsPutOff(who))
                {
                    JudgeNow(who);
                }
            }
        }
    }

    // What is given to an item counts whether or not anybody wears it, so nobody has to judge it anew as it is put on.
    private bool IsPutOff(EntityId who) => !IsItem(who) && ReasonsOf(who) != SleepReasons.None;

    private static int CompareSerials(EntityId left, EntityId right) => left.Serial.CompareTo(right.Serial);

    /// <summary>Judges everybody anew without changing anything, and throws if a part would count that does not, or the reverse. For tests.</summary>
    /// <exception cref="QuestionException">Something has changed on which a part depends, and nobody was judged for it.</exception>
    private void CheckJudged()
    {
        JudgeEverybodyLater();
        List<EntityId> all = [.. _toJudge.Where(who => who != World), .. _hasToJudgeWorld ? new[] { World } : []];
        _toJudge.Clear();
        _hasToJudgeWorld = false;
        all.Sort(BySerial);
        foreach (EntityId who in all)
        {
            // Nobody tells of all that some have read, so they may be behind.
            if (!Exists(who) || IsPutOff(who) || _givenUp.Contains(who) || (_readWhenJudged.GetValueOrDefault(who) & KeptValues.Other) != 0)
            {
                continue;
            }
            Judgement judgement = BeginJudgement();
            (EntityId, ulong) outer = Kept.BeginReading(who);
            try
            {
                Judge(who, []);
                foreach ((EntityId part, bool isIdle) in judgement.IsIdle)
                {
                    if (Store.Has(part, _schema.Idle) != isIdle)
                    {
                        string what = IsItem(part) ? "item" : $"rule '{Store.Get(part, _schema.Rule).Declaration.Name}'";
                        throw new QuestionException($"The {what} {part} of {who} is {(isIdle ? "active and would be idle" : "idle and would be active")} if they were judged again.");
                    }
                }
            }
            finally
            {
                _judged = null;
                Kept.EndReading(outer);
                _freeJudgements.Push(judgement);
            }
        }
    }

    private void JudgeNow(EntityId who)
    {
        _givenUp.Remove(who);
        // Most who are new or have changed have no item that needs something, no skill and no rule under a condition.
        if (!HasAnyPart(who))
        {
            _readWhenJudged.Remove(who);
            return;
        }
        Judgement judgement = BeginJudgement();
        using RentedList<Part> parts = new();
        using RentedList<(EntityId Part, bool IsIdle)> changed = new();
        (EntityId, ulong) outer = Kept.BeginReading(who);
        try
        {
            // If a need fails, all parts stay as they are, and nobody knows what it would have read.
            if (!TryJudge(who, parts.List))
            {
                Kept.NoteOtherRead();
                return;
            }
            foreach ((EntityId part, bool isIdle) in judgement.IsIdle)
            {
                if (Store.Has(part, _schema.Idle) != isIdle)
                {
                    changed.List.Add((part, isIdle));
                }
            }
        }
        finally
        {
            _judged = null;
            if (Kept.EndReading(outer) is not 0 and ulong read)
            {
                _readWhenJudged[who] = read;
            }
            else
            {
                _readWhenJudged.Remove(who);
            }
            _freeJudgements.Push(judgement);
        }
        KeepCarriers(who, judgement);
        if (changed.List.Count == 0)
        {
            return;
        }
        // Parts of two who change each other's values could go on for ever.
        int times = _timesJudged[who] = _timesJudged.GetValueOrDefault(who) + 1;
        if (times > MostJudgementsInTurn)
        {
            _givenUp.Add(who);
            Warn(default, $"The items, skills and rules of {who} and of others start and stop each other without end.");
            return;
        }
        HoldCutsOf(who);
        foreach ((EntityId part, bool isIdle) in changed.List)
        {
            if (IsItem(part))
            {
                Raise(who, _schema.ChangeAspects.Wearing);
            }
            if (isIdle)
            {
                Store.Set(part, _schema.Idle);
            }
            else
            {
                Store.Clear(part, _schema.Idle);
            }
        }
        NoteChange(who);
        AddToSettle(who);
    }

    // Goes on from the one that is under way, if there is one. Whoever begins it gives it back to _freeJudgements.
    private Judgement BeginJudgement()
    {
        Judgement judgement = _freeJudgements.TryPop(out Judgement? free) ? free : new Judgement(null);
        judgement.Begin(_judged);
        _judged = judgement;
        return judgement;
    }

    private bool TryJudge(EntityId who, List<Part> parts)
    {
        try
        {
            Judge(who, parts);
            return true;
        }
        catch (Exception error)
        {
            Report("ore:needs", default, error);
            return false;
        }
    }

    // Begins with no part and goes on in rounds. All of a round change at once, so that their order does not matter, and nothing that was before is read,
    // so that a load gives the same. One that has stopped does not begin again, so there is an end.
    private void Judge(EntityId who, List<Part> parts)
    {
        FindParts(who, parts);
        _judged!.Who.Add(who);
        foreach (Part part in parts)
        {
            SetIdle(part, true);
        }
        using RentedList<Part> changing = new();
        bool hasChanged = true;
        while (hasChanged)
        {
            foreach (Part part in parts)
            {
                if (part.CanDecide && !part.HasBegun && Holds(who, part))
                {
                    changing.List.Add(part);
                }
            }
            hasChanged = changing.List.Count > 0;
            foreach (Part part in changing.List)
            {
                part.HasBegun = true;
                SetIdle(part, false);
            }
            changing.List.Clear();
            foreach (Part part in parts)
            {
                if (part.CanDecide && part.Counts && !HoldsWithoutItself(who, part))
                {
                    changing.List.Add(part);
                }
            }
            hasChanged |= changing.List.Count > 0;
            foreach (Part part in changing.List)
            {
                SetIdle(part, true);
            }
            changing.List.Clear();
        }
        foreach (Part part in parts)
        {
            if (!part.CanDecide)
            {
                SetIdle(part, !Holds(who, part));
            }
        }
    }

    // Whether FindParts finds a part.
    private bool HasAnyPart(EntityId who)
    {
        if (_schema.ItemNeeds is { } needs)
        {
            foreach (EntityId item in ItemsInUse(who))
            {
                if (needs.HasNeeds(View, item) || Store.Has(item, _schema.Idle))
                {
                    return true;
                }
            }
        }
        if (_schema.RuleGivers is not null && OwnerRules.Of(who) is { } uses)
        {
            foreach (EntityId use in uses)
            {
                if (Store.Has(use, _schema.GivenBy))
                {
                    return true;
                }
            }
        }
        return HasPiece(who) || HasConditions(who);
    }

    // Those of an item are judged with its wearer, whom they read, or by themselves while it has none.
    private bool HasConditions(EntityId who)
    {
        if (_underCondition.Count == 0 || TryGetWearer(who, out _))
        {
            return false;
        }
        if (IsItem(who))
        {
            foreach (EntityId use in OwnerRules.Of(who) ?? _none)
            {
                if (IsUnderCondition(who, use))
                {
                    return true;
                }
            }
            return false;
        }
        if (HasOneOf(who))
        {
            return true;
        }
        foreach (EntityId item in ItemsActing(who))
        {
            if (HasOneOf(item))
            {
                return true;
            }
        }
        return false;

        bool HasOneOf(EntityId owner)
        {
            bool onlyOfStep = ActsOnlyForItsSet(owner);
            foreach (EntityId use in OwnerRules.Of(owner) ?? _none)
            {
                if (_underCondition.Contains(use) && (!onlyOfStep || IsOfStep(use)))
                {
                    return true;
                }
            }
            return false;
        }
    }

    // While nobody wears an item, only a rule that acts all the same is judged. The conditions of the others are about a wearer, and the item is none.
    private bool IsUnderCondition(EntityId owner, EntityId use) =>
        _underCondition.Contains(use) && !IsOfStep(use)
            && (!IsItem(owner) || TryGetWearer(owner, out _)
                || (Store.Get(use, _schema.Rule) is var attached && (attached.Declaration.GetStaysAwakeWhile(attached.Parameters) & SleepReasons.NotInUse) != SleepReasons.None));

    private void FindParts(EntityId who, List<Part> parts)
    {
        bool hasConditions = HasConditions(who);
        if (_schema.ItemNeeds is { } needs)
        {
            foreach (EntityId item in ItemsInUse(who))
            {
                if (needs.HasNeeds(View, item) || Store.Has(item, _schema.Idle))
                {
                    parts.Add(new Part(item, default)
                    {
                        Members = { item },
                        // One in a hand decides with its stance.
                        CanDecide = _schema.IsInHand?.Invoke(View, who, item) == true || HoldsAnyWorn(item) || HasOneThatCanDecide(item, hasConditions),
                    });
                }
            }
        }
        if (_schema.RuleGivers is not null)
        {
            foreach (EntityId use in OwnerRules.Of(who) ?? _none)
            {
                if (_underCondition.Contains(use) || IsOfStep(use) || !Store.TryGet(use, _schema.GivenBy, out DefinitionId giver))
                {
                    continue;
                }
                if (FindPartOf(parts, giver) is not { } part)
                {
                    parts.Add(part = new Part(default, giver));
                }
                part.Members.Add(use);
                part.CanDecide |= CanDecide(use, hasConditions);
            }
        }
        if (hasConditions)
        {
            AddConditions(who);
            foreach (EntityId item in ItemsInUse(who))
            {
                AddConditions(item);
            }
        }
        JudgePieces(who, parts, hasConditions);

        void AddConditions(EntityId owner)
        {
            foreach (EntityId use in OwnerRules.Of(owner) ?? _none)
            {
                if (IsUnderCondition(owner, use))
                {
                    parts.Add(new Part(default, Store.TryGet(use, _schema.GivenBy, out DefinitionId giver) ? giver : default)
                    {
                        Rule = use,
                        Members = { use },
                        CanDecide = CanDecide(use, hasConditions),
                    });
                }
            }
        }
    }

    private static Part? FindPartOf(List<Part> parts, DefinitionId giver)
    {
        foreach (Part part in parts)
        {
            if (part.Giver == giver)
            {
                return part;
            }
        }
        return null;
    }

    private bool HoldsAnyWorn(EntityId item)
    {
        using RentedList<EntityId> held = new();
        FindHeld(item, held.List, onlyWorn: true);
        return held.List.Count > 0;
    }

    private bool HasOneThatCanDecide(EntityId item, bool hasConditions)
    {
        foreach (EntityId use in OwnerRules.Of(item) ?? _none)
        {
            if (CanDecide(use, hasConditions))
            {
                return true;
            }
        }
        return false;
    }

    // Which attributes decide is known of the needs of items and of skills. A condition may read any.
    private bool CanDecide(EntityId use, bool hasConditions) =>
        Store.TryGet(use, _schema.Rule, out AttachedRule attached) && attached.Declaration.Contributes
            && (hasConditions || _schema.RuleGivers?.CanDecide(attached.Parameters) != false);

    private void SetIdle(Part part, bool isIdle)
    {
        part.Counts = !isIdle;
        foreach (EntityId member in part.Members)
        {
            _judged!.IsIdle[member] = isIdle;
        }
    }

    private bool Holds(EntityId who, Part part)
    {
        if (part.Rule != default)
        {
            return (part.Giver == default || _schema.RuleGivers!.IsGiven(View, OwnerOf(part.Rule), part.Giver))
                && Holds(who, ParametersOf(part.Rule).While!);
        }
        if (part.Item == default)
        {
            return _schema.RuleGivers!.IsGiven(View, who, part.Giver);
        }
        part.Unmet = _schema.ItemNeeds!.FindUnmet(View, who, part.Item);
        return part.Unmet.Count == 0;
    }

    private bool Holds(EntityId who, Condition condition)
    {
        FactScope scope = FactScope.Rent(_schema.FactNames!, View, FactNames.Owner, who);
        try
        {
            return condition.Holds(scope);
        }
        finally
        {
            scope.Return();
        }
    }

    private bool HoldsWithoutItself(EntityId who, Part part)
    {
        SetIdle(part, true);
        bool holds = Holds(who, part);
        SetIdle(part, false);
        return holds;
    }

    // Judges those whose values are others as if something had happened.
    private void JudgeAsIf(AsIf what)
    {
        if (!HasParts)
        {
            return;
        }
        List<EntityId> all = RentList();
        for (int index = 0; index < what.Values.Count; index++)
        {
            all.Add(what.Values[index].Who);
        }
        for (int index = 0; index < what.Ranks.Count; index++)
        {
            all.Add(what.Ranks[index].Who);
        }
        for (int index = 0; index < what.Sets.Count; index++)
        {
            all.Add(what.Sets[index].Who);
        }
        for (int index = 0; index < what.Amounts.Count; index++)
        {
            all.Add(what.Amounts[index].Who);
        }
        for (int index = 0; index < what.Moves.Count; index++)
        {
            all.Add(FindHolderOfAll(what.Moves[index].From));
            all.Add(FindHolderOfAll(what.Moves[index].To));
        }
        BeginJudgement();
        using RentedList<Part> parts = new();
        for (int index = 0; index < all.Count; index++)
        {
            if (all.IndexOf(all[index]) == index && Exists(all[index]))
            {
                // One that was made or changed in this landing is judged only at its end, and what is given to it would not count yet.
                foreach (EntityId item in ItemsInUse(all[index]))
                {
                    if (HasAnyPart(item))
                    {
                        parts.List.Clear();
                        Judge(item, parts.List);
                    }
                }
                parts.List.Clear();
                Judge(all[index], parts.List);
            }
        }
        ReturnList(all);
    }

    private EntityId FindHolderOfAll(EntityId holder)
    {
        while (holder != default && IsItem(holder))
        {
            holder = WhereIs(holder).Holder;
        }
        return holder;
    }

    private sealed class Part(EntityId item, DefinitionId giver)
    {
        /// <summary>The item, or the default for rules.</summary>
        public EntityId Item { get; } = item;

        public DefinitionId Giver { get; } = giver;

        /// <summary>The rule under a condition, which is a part by itself, or the default.</summary>
        public EntityId Rule { get; init; }

        /// <summary>The item or the uses of the rules.</summary>
        public List<EntityId> Members { get; } = [];

        /// <summary>Whether others may begin or stop with it. If not, it takes no part in the rounds.</summary>
        public bool CanDecide { get; set; }

        public bool HasBegun { get; set; }

        public bool Counts { get; set; }

        public IReadOnlyList<DefinitionId> Unmet { get; set; } = [];
    }

    private sealed class Judgement
    {
        public Judgement(Judgement? outer) => Begin(outer);

        public HashSet<EntityId> Who { get; } = [];

        public Dictionary<EntityId, bool> IsIdle { get; } = [];

        /// <summary>Whether nothing else than a need would keep a rule asleep.</summary>
        public Dictionary<EntityId, bool> IsFreeToWake { get; } = [];

        /// <summary>The pieces that let the rules of their item set act.</summary>
        public List<EntityId> Carriers { get; } = [];

        public void Begin(Judgement? outer)
        {
            Who.Clear();
            IsIdle.Clear();
            IsFreeToWake.Clear();
            Carriers.Clear();
            if (outer is null)
            {
                return;
            }
            Who.UnionWith(outer.Who);
            foreach ((EntityId part, bool isIdle) in outer.IsIdle)
            {
                IsIdle.Add(part, isIdle);
            }
        }
    }
}
