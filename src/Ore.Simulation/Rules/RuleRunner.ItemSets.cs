// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <content>Lets the rules of an item set act for whoever wears enough of its pieces. Each piece carries those of all steps, and one of the pieces worn, the carrier, lets them act.</content>
internal sealed partial class RuleRunner
{
    // Null if the content has no item set, so that nobody else pays for them.
    private readonly WornPieces? _pieces;

    // By item, whom its rules act for. A worn piece of an item set counts here even if it is not in use, since the rules of its set act all the same.
    private Dictionary<EntityId, EntityId> ActingFor => _pieces?.ActingFor ?? _wearers;

    /// <summary>The items with a rule that can act for somebody: <see cref="ItemsInUse"/>, and the pieces of item sets that they wear and that are not in use.</summary>
    public List<EntityId> ItemsActing(EntityId wearer) =>
        _pieces is null ? ItemsInUse(wearer)
            : _given.Moves is null ? _pieces.Items.Of(wearer) ?? _none
            : FindWornAsIf(wearer).Acting;

    /// <summary>Whom a rule of an item set acts for. The others of its piece go by <see cref="TryGetWearer"/>.</summary>
    public bool TryGetActingFor(EntityId item, out EntityId wearer)
    {
        if (_given.Moves is null)
        {
            return ActingFor.TryGetValue(item, out wearer);
        }
        wearer = IsItem(item) ? FindActingFor(item) : default;
        return wearer != default;
    }

    private EntityId FindActingFor(EntityId item) =>
        FindWearer(item) is var wearer && wearer != default ? wearer
            : _pieces is not null && Exists(item) && _pieces.Sets.TryGetPiece(View, item, out _, out _) ? FindWearerOfPiece(item)
            : default;

    // What counts as worn for an item set, which is what WorldView.FindWorn finds.
    private EntityId FindWearerOfPiece(EntityId item) =>
        WhereIs(item) is var (holder, slots) && !slots.IsEmpty && holder != default && !IsItem(holder) ? holder : default;

    private void UpdatePiece(EntityId item)
    {
        if (_pieces is null)
        {
            return;
        }
        EntityId wearer = FindActingFor(item);
        _pieces.ActingFor.TryGetValue(item, out EntityId before);
        if (Exists(item) && (wearer == default || (before != default && wearer != before)))
        {
            StopCarrying(item);
        }
        if (wearer == before)
        {
            return;
        }
        if (before != default)
        {
            _pieces.Items.Remove(before, item);
            _pieces.ActingFor.Remove(item);
            NoteChange(before);
        }
        if (wearer != default)
        {
            _pieces.Items.Add(wearer, item);
            _pieces.ActingFor.Add(item, wearer);
            NoteChange(wearer);
        }
        if (before != default && wearer != default)
        {
            _passing.Add(item);
        }
        if (Exists(item))
        {
            _pieces.ToReclaim.Add(item);
            SettleLater(item);
        }
    }

    // After a load.
    private void RegisterPiece(EntityId item)
    {
        if (_pieces is not null && FindActingFor(item) is var wearer && wearer != default)
        {
            _pieces.Items.Add(wearer, item);
            _pieces.ActingFor.Add(item, wearer);
        }
    }

    /// <summary>How many different pieces of an item set somebody wears.</summary>
    public int CountPieces(EntityId wearer, DefinitionId set)
    {
        if (_pieces is null)
        {
            return 0;
        }
        using RentedList<DefinitionId> different = new();
        foreach (EntityId item in ItemsActing(wearer))
        {
            if (IsPieceOf(item, wearer, set, out DefinitionId piece) && !different.List.Contains(piece))
            {
                different.List.Add(piece);
            }
        }
        return different.List.Count;
    }

    private bool IsPieceOf(EntityId item, EntityId wearer, DefinitionId set, out DefinitionId piece) =>
        _pieces!.Sets.TryGetPiece(View, item, out DefinitionId its, out piece) && its == set && FindWearerOfPiece(item) == wearer;

    // The one that carried them before goes on, so that they do not begin anew when another piece is put on or taken off.
    private EntityId FindCarrier(EntityId wearer, DefinitionId set)
    {
        EntityId first = default;
        foreach (EntityId item in ItemsActing(wearer))
        {
            if (!IsPieceOf(item, wearer, set, out _))
            {
                continue;
            }
            if (HasCarried(item, wearer))
            {
                return item;
            }
            first = first == default ? item : first;
        }
        return _pieces!.GotNew.Contains((wearer, set)) ? default : first;
    }

    // As if it had moved, a piece does not carry them for whoever has it then.
    private bool HasCarried(EntityId item, EntityId wearer) =>
        Store.Has(item, _pieces!.Sets.Carries) && _pieces.ActingFor.GetValueOrDefault(item) == wearer;

    // The pieces of somebody who is made from a record come one after the other, and one of the later ones may have carried the rules before.
    private void NoteNewPiece(EntityId item)
    {
        if (_pieces is null || !_pieces.Sets.TryGetPiece(View, item, out DefinitionId set, out _) || !_pieces.ActingFor.TryGetValue(item, out EntityId wearer))
        {
            return;
        }
        foreach (EntityId worn in ItemsActing(wearer))
        {
            if (HasCarried(worn, wearer) && IsPieceOf(worn, wearer, set, out _))
            {
                return;
            }
        }
        _pieces.GotNew.Add((wearer, set));
    }

    // Once all that was asked for has landed.
    private bool JudgeWhoGotPieces()
    {
        if (_pieces is not { GotNew.Count: > 0 })
        {
            return false;
        }
        foreach ((EntityId wearer, _) in _pieces.GotNew)
        {
            _toJudge.Add(wearer);
        }
        _pieces.GotNew.Clear();
        return true;
    }

    private void KeepCarriers(EntityId who, Judgement judgement)
    {
        if (_pieces is null)
        {
            return;
        }
        foreach (EntityId item in ItemsActing(who))
        {
            if (judgement.Carriers.Contains(item))
            {
                Store.Set(item, _pieces.Sets.Carries);
            }
            else
            {
                Store.Clear(item, _pieces.Sets.Carries);
            }
        }
    }

    // Nobody judges a piece that is not worn, and whoever wears it next may have another one that carries them.
    private void StopCarrying(EntityId item)
    {
        Store.Clear(item, _pieces!.Sets.Carries);
        foreach (EntityId use in OwnerRules.Of(item) ?? _none)
        {
            if (IsOfStep(use))
            {
                Store.Set(use, _schema.Idle);
            }
        }
    }

    /// <summary>Whether an item is worn and not in use, so that of its rules only those of its item set act for the wearer.</summary>
    public bool ActsOnlyForItsSet(EntityId item) => _pieces is not null && !TryGetWearer(item, out _) && TryGetActingFor(item, out _);

    /// <summary>Whether a step of an item set gave a rule.</summary>
    public bool IsOfStep(EntityId use) => _pieces is not null && Store.TryGet(use, _schema.GivenBy, out DefinitionId giver) && _pieces.Sets.IsStep(giver);

    // Before it is attached, a rule has its giver only in the request.
    private bool IsOfStep(in Attach attach) =>
        _pieces is not null && (attach.GivenBy != default ? _pieces.Sets.IsStep(attach.GivenBy) : attach.Use != default && IsOfStep(attach.Use));

    private bool HasPiece(EntityId who)
    {
        if (_pieces is null)
        {
            return false;
        }
        foreach (EntityId item in ItemsActing(who))
        {
            if (_pieces.Sets.TryGetPiece(View, item, out _, out _))
            {
                return true;
            }
        }
        return false;
    }

    // What is worn does not depend on what counts, so the steps are known before the first round. Only a rule with a condition is a part.
    private void JudgePieces(EntityId who, List<Part> parts, bool hasConditions)
    {
        if (_pieces is null)
        {
            return;
        }
        foreach (EntityId item in ItemsActing(who))
        {
            if (_pieces.Sets.TryGetPiece(View, item, out DefinitionId set, out _))
            {
                bool isCarrier = FindCarrier(who, set) == item;
                if (isCarrier)
                {
                    _judged!.Carriers.Add(item);
                }
                JudgeSteps(item, isCarrier, isCarrier ? CountPieces(who, set) : 0);
            }
        }

        void JudgeSteps(EntityId item, bool isCarrier, int pieces)
        {
            foreach (EntityId use in OwnerRules.Of(item) ?? _none)
            {
                if (!IsOfStep(use))
                {
                    continue;
                }
                bool counts = isCarrier && _pieces.Sets.Counts(Store.Get(use, _schema.GivenBy), pieces);
                if (counts && _underCondition.Contains(use))
                {
                    parts.Add(new Part(default, default) { Rule = use, Members = { use }, CanDecide = CanDecide(use, hasConditions) });
                }
                else
                {
                    _judged!.IsIdle[use] = !counts;
                }
            }
        }
    }

    private sealed class WornPieces(IItemSets sets)
    {
        public IItemSets Sets { get; } = sets;

        public OwnerRules Items { get; } = new();

        public Dictionary<EntityId, EntityId> ActingFor { get; } = [];

        /// <summary>Those who got a piece from a record while requests land, and had no carrier for its set. They get none that has not been one until all have landed.</summary>
        public HashSet<(EntityId Wearer, DefinitionId Set)> GotNew { get; } = [];

        /// <summary>Pieces whose rules of a set claim anew, since they act for somebody else.</summary>
        public HashSet<EntityId> ToReclaim { get; } = [];
    }
}
