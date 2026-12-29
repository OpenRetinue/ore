// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Characters.Equipment;
using Ore.Content;
using Ore.Navigation;
using Ore.Simulation.Items;
using Ore.Simulation.Movement;
using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <content>Lets the rules of an item act for whoever wears it, and sleep while it is not in use.</content>
internal sealed partial class RuleRunner
{
    // Worked out from where the items are. An item that is worn by another one, such as a gem in a sword, acts for whoever wears that.
    private readonly Dictionary<EntityId, EntityId> _wearers = [];
    private readonly OwnerRules _itemsInUse = new();

    // Items that go from one wearer to another at once. Their rules sleep in between, so that nothing of the first one stays.
    private readonly HashSet<EntityId> _passing = [];

    // Items whose rules claim anew, since they act for somebody else.
    private readonly HashSet<EntityId> _toReclaim = [];

    // Maxima are compared once all rules of the items that moved sleep or are awake.
    private bool _cutsAfterSettling;
    private bool _hasUntoldCuts;

    private readonly List<EntityId> _none = [];

    // The items in use as if, found once for each question, since many of its parts ask for them. Those of the question that is answered begin at the number.
    private readonly List<(EntityId Wearer, List<EntityId> Items, List<EntityId> Acting)> _inUseAsIf = [];
    private int _firstInUseAsIf;

    // Moves that have not happened, while a question is answered as if they had. Empty while it is only about sets.
    private ItemMove[]? _asIf;
    private GivenSet[]? _givenSets;
    private GivenValue[]? _given;
    private GivenRanks[]? _givenRanks;
    private GivenPlace[]? _givenPlaces;
    private GivenAmount[]? _givenAmounts;
    private (EntityId Item, RuleParameters Made)? _givenMade;

    /// <summary>The items whose rules act for somebody, the one that was created first before the others.</summary>
    public List<EntityId> ItemsInUse(EntityId wearer) =>
        _asIf is null ? _itemsInUse.Of(wearer) ?? _none : FindWornAsIf(wearer).InUse;

    public bool TryGetWearer(EntityId item, out EntityId wearer)
    {
        if (_asIf is null)
        {
            return _wearers.TryGetValue(item, out wearer);
        }
        wearer = IsItem(item) ? FindWearer(item) : default;
        return wearer != default;
    }

    /// <summary>Asks something as if some items had moved and some values were others.</summary>
    public T AskAsIf<TState, T>(AsIf what, TState state, Func<WorldView, TState, T> ask)
        where TState : allows ref struct
    {
        if (MoveItemsOperation.CheckPlaces(what.Moves, View) is { } refusal)
        {
            throw new ArgumentException($"The items cannot move like this: {refusal.Reason}.", nameof(what));
        }
        IReadOnlyList<ItemMove> moves = what.Moves.Any(static move => move.Count is not null || move.Joins || move.Into != default)
            ? FindWholeMoves(what) : what.Moves;
        for (int index = 0; index < what.Sets.Count; index++)
        {
            GivenSet given = what.Sets[index];
            if (!HasSet(given.Who, given.Number))
            {
                throw new ArgumentException($"There is no set {given.Number}.", nameof(what));
            }
        }
        if (what.Values.Any(static given => !double.IsFinite(given.Value)) || what.Amounts.Any(static given => !double.IsFinite(given.Value)))
        {
            throw new ArgumentException("A given value is not finite.", nameof(what));
        }
        if (what.Places.Any(given => !BodyBounds.IsFinite(given.Place.Position) || !Store.Has(given.Who, _schema.Place)))
        {
            throw new ArgumentException("A given place is not finite, or is of somebody who stands nowhere.", nameof(what));
        }
        if (what.Amounts.Any(given => !Store.Has(given.Who, given.Amount.State)))
        {
            throw new ArgumentException("A given amount is of somebody who does not have it.", nameof(what));
        }
        foreach (DefinitionId name in what.Values.Select(static given => given.Name).Concat(what.Ranks.Select(static given => given.Name)))
        {
            if (_schema.RuleGivers?.IsKnown(name) != true)
            {
                throw new ArgumentException($"There is no attribute '{name}'.", nameof(what));
            }
        }
        GivenSet[]? outerSets = _givenSets;
        (GivenPlace[]? outerPlaces, GivenAmount[]? outerAmounts) = (_givenPlaces, _givenAmounts);
        (EntityId Item, RuleParameters Made)? outerMade = _givenMade;
        int outerFirst = _firstInUseAsIf;
        _firstInUseAsIf = _inUseAsIf.Count;
        (ItemMove[]? outerMoves, GivenValue[]? outerValues, GivenRanks[]? outerRanks, Judgement? outerJudged) = (_asIf, _given, _givenRanks, _judged);
        _asIf = moves.Count > 0 || what.Sets.Count > 0 ? [.. outerMoves ?? [], .. moves] : outerMoves;
        _givenSets = what.Sets.Count > 0 ? [.. outerSets ?? [], .. what.Sets] : outerSets;
        _given = what.Values.Count > 0 ? [.. outerValues ?? [], .. what.Values] : outerValues;
        _givenRanks = what.Ranks.Count > 0 ? [.. outerRanks ?? [], .. what.Ranks] : outerRanks;
        _givenPlaces = what.Places.Count > 0 ? [.. outerPlaces ?? [], .. what.Places] : outerPlaces;
        _givenAmounts = what.Amounts.Count > 0 ? [.. outerAmounts ?? [], .. what.Amounts] : outerAmounts;
        _givenMade = what.Made ?? outerMade;
        try
        {
            JudgeAsIf(what);
            return ask(View, state);
        }
        finally
        {
            if (_judged is not null && _judged != outerJudged)
            {
                _freeJudgements.Push(_judged);
            }
            (_asIf, _given, _givenRanks, _judged) = (outerMoves, outerValues, outerRanks, outerJudged);
            _givenSets = outerSets;
            (_givenPlaces, _givenAmounts) = (outerPlaces, outerAmounts);
            _givenMade = outerMade;
            for (int index = _inUseAsIf.Count - 1; index >= _firstInUseAsIf; index--)
            {
                ReturnList(_inUseAsIf[index].Items);
                if (_inUseAsIf[index].Acting != _inUseAsIf[index].Items)
                {
                    ReturnList(_inUseAsIf[index].Acting);
                }
                _inUseAsIf.RemoveAt(index);
            }
            _firstInUseAsIf = outerFirst;
        }
    }

    // What piles that are divided and joined change in who has which item. A part has no identity yet, so where it is worn its pile stands for it.
    private List<ItemMove> FindWholeMoves(AsIf what)
    {
        PlannedMoves plan = PlannedMoves.Plan(new MoveItems(what.Moves), View, tells: false);
        if (plan.Refusal is { } refusal)
        {
            throw new ArgumentException($"The items cannot move like this: {refusal.Reason}.", nameof(what));
        }
        List<ItemMove> whole = [];
        foreach ((ItemMove move, bool isPart) in plan.Places)
        {
            if (isPart && !move.Slots.IsEmpty && !WhereIs(move.Item).Slots.IsEmpty)
            {
                throw new ArgumentException("A part of a worn pile cannot be asked about as if it was worn too.", nameof(what));
            }
            if (!isPart || !move.Slots.IsEmpty)
            {
                whole.Add(move);
            }
        }
        foreach (ItemMove move in what.Moves)
        {
            // Its pile has taken all of it, so nobody has it any more.
            if (!plan.Stays(move.Item) && !whole.Exists(other => other.Item == move.Item))
            {
                whole.Add(new ItemMove(move.Item, move.From, default));
            }
        }
        return whole;
    }

    /// <summary>Whether somebody has a set of weapons with this number.</summary>
    public bool HasSet(EntityId who, int number) => number >= 0 && Exists(who) && number < (_schema.FindLayout(View, who)?.Sets?.Sets.Length ?? 0);

    /// <summary>The set that somebody is taken to have chosen while a question is answered, or null.</summary>
    public int? FindGivenSet(EntityId who)
    {
        for (int index = (_givenSets?.Length ?? 0) - 1; index >= 0; index--)
        {
            if (_givenSets![index].Who == who)
            {
                return _givenSets[index].Number;
            }
        }
        return null;
    }

    public bool TryGetGiven(EntityId who, DefinitionId name, out double value)
    {
        for (int index = (_given?.Length ?? 0) - 1; index >= 0; index--)
        {
            if (_given![index].Who == who && _given[index].Name == name)
            {
                value = _given[index].Value;
                return true;
            }
        }
        value = 0;
        return false;
    }

    [NoAllocation]
    public bool TryGetGivenPlace(EntityId who, out NavigationPlace place)
    {
        for (int index = (_givenPlaces?.Length ?? 0) - 1; index >= 0; index--)
        {
            if (_givenPlaces![index].Who == who)
            {
                place = _givenPlaces[index].Place;
                return true;
            }
        }
        place = default;
        return false;
    }

    [NoAllocation]
    public bool TryGetGivenAmount(EntityId who, Amount amount, out double value)
    {
        for (int index = (_givenAmounts?.Length ?? 0) - 1; index >= 0; index--)
        {
            if (_givenAmounts![index].Who == who && _givenAmounts[index].Amount == amount)
            {
                value = _givenAmounts[index].Value;
                return true;
            }
        }
        value = 0;
        return false;
    }

    public int? FindGivenRanks(EntityId who, DefinitionId name)
    {
        for (int index = (_givenRanks?.Length ?? 0) - 1; index >= 0; index--)
        {
            if (_givenRanks![index].Who == who && _givenRanks[index].Name == name)
            {
                return _givenRanks[index].Bought;
            }
        }
        return null;
    }

    /// <summary>Who holds an item and in which slots, also while a question is answered as if it had moved.</summary>
    public (EntityId Holder, SlotSet Slots) WhereIs(EntityId item)
    {
        for (int index = (_asIf?.Length ?? 0) - 1; index >= 0; index--)
        {
            if (_asIf![index].Item == item)
            {
                return (_asIf[index].To, _asIf[index].Slots);
            }
        }
        return (Store.TryGetTarget(item, _schema.Holder, out EntityId holder) ? holder : default, new(Store.Get(item, _schema.Slots)));
    }

    // An item is away with its holder, and one that is put on the ground is here.
    private bool WouldBeAway(EntityId entity)
    {
        if (_asIf is null || !IsItem(entity))
        {
            return IsAway(entity);
        }
        EntityId holder = WhereIs(entity).Holder;
        return holder != default ? WouldBeAway(holder) : IsAway(entity) && !IsMovedAsIf(entity);
    }

    private bool IsMovedAsIf(EntityId item)
    {
        foreach (ItemMove move in _asIf!)
        {
            if (move.Item == item)
            {
                return true;
            }
        }
        return false;
    }

    private (List<EntityId> InUse, List<EntityId> Acting) FindWornAsIf(EntityId wearer)
    {
        for (int index = _firstInUseAsIf; index < _inUseAsIf.Count; index++)
        {
            if (_inUseAsIf[index].Wearer == wearer)
            {
                return (_inUseAsIf[index].Items, _inUseAsIf[index].Acting);
            }
        }
        List<EntityId> all = RentList();
        List<EntityId> worn = RentList();
        FindHeld(wearer, all, onlyWorn: true);
        for (int index = 0; index < all.Count; index++)
        {
            FindHeld(all[index], worn, onlyWorn: true);
            all.AddRange(worn);
        }
        ReturnList(worn);
        for (int index = all.Count - 1; index >= 0; index--)
        {
            if (FindWearer(all[index]) != wearer)
            {
                all.RemoveAt(index);
            }
        }
        SortBySerial(all);
        List<EntityId> acting = all;
        if (_pieces is not null)
        {
            acting = RentList();
            FindHeld(wearer, acting, onlyWorn: true);
            acting.RemoveAll(item => all.Contains(item) || FindActingFor(item) != wearer);
            acting.AddRange(all);
            SortBySerial(acting);
        }
        _inUseAsIf.Add((wearer, all, acting));
        return (all, acting);
    }

    /// <summary>Whom a rule acts for: whoever wears its owner, or the owner itself.</summary>
    public EntityId ActsForOf(EntityId use) => ActsFor(OwnerOf(use), IsOfStep(use));

    // Only a rule of an item set acts for whoever wears its owner while that is not in use.
    private EntityId ActsFor(EntityId owner, bool isOfStep) =>
        (isOfStep ? TryGetActingFor(owner, out EntityId wearer) : TryGetWearer(owner, out wearer)) && !_passing.Contains(owner) ? wearer : owner;

    private bool IsItem(EntityId entity) => _schema.ItemOptions is not null && Store.Has(entity, _schema.Slots);

    // Who is changing their set of weapons, with the rule that does it until it ends. One whose rule has finished stays until the set changes.
    private readonly Dictionary<EntityId, EntityId> _setSwitches = [];
    private readonly HashSet<EntityId> _switchingSets = [];

    public EntityId? FindSetSwitch(EntityId wearer) => _setSwitches.TryGetValue(wearer, out EntityId use) ? use : null;

    public void EndSetSwitch(EntityId wearer)
    {
        if (_switchingSets.Remove(wearer))
        {
            UpdateWornUse(wearer);
        }
    }

    // A switch that finished but whose choice was refused or dropped gives the set in use back.
    private bool EndUnchosenSetSwitches()
    {
        if (_switchingSets.Count == _setSwitches.Count)
        {
            return false;
        }
        List<EntityId> unchosen = RentList();
        foreach (EntityId wearer in _switchingSets)
        {
            if (!_setSwitches.ContainsKey(wearer))
            {
                unchosen.Add(wearer);
            }
        }
        SortBySerial(unchosen);
        foreach (EntityId wearer in unchosen)
        {
            EndSetSwitch(wearer);
        }
        ReturnList(unchosen);
        return true;
    }

    private void NoteSetSwitch(EntityId use, EndReason? ended, bool isLoaded = false)
    {
        EntityId wearer = OwnerOf(use);
        if (ended is null)
        {
            _setSwitches[wearer] = use;
            _switchingSets.Add(wearer);
            if (!isLoaded)
            {
                UpdateWornUse(wearer);
            }
            return;
        }
        _setSwitches.Remove(wearer);
        if (ended != EndReason.Finished)
        {
            EndSetSwitch(wearer);
        }
    }

    private void UpdateWornUse(EntityId wearer)
    {
        HoldCutsOf(wearer);
        List<EntityId> worn = [];
        View.FindWorn(wearer, worn);
        foreach (EntityId item in worn)
        {
            UpdateUse(item);
        }
    }

    private bool IsInUse(EntityId item) => TryGetWearer(item, out _) && !_passing.Contains(item);

    private EntityId FindWearer(EntityId item)
    {
        if (!Exists(item) || WhereIs(item) is not ({ } holder, { IsEmpty: false } slots))
        {
            return default;
        }
        if (IsItem(holder))
        {
            return FindWearer(holder);
        }
        int? given = FindGivenSet(holder);
        int chosen = given ?? (Store.TryGet(holder, _schema.ChosenSet, out int number) ? number : 0);
        return LayoutToWear(holder, item)?.Sets is not { } sets
            || (sets.IsInUse(slots, Math.Min(chosen, sets.Sets.Length - 1)) && !(given is null && _switchingSets.Contains(holder) && sets.IsInAnySet(slots))) ? holder : default;
    }

    // Without an answer of the game it counts as worn, as where there is no layout.
    private SlotLayout? LayoutToWear(EntityId wearer, EntityId item)
    {
        try
        {
            return _schema.FindLayout(View, wearer);
        }
        catch (Exception error)
        {
            ReportFailure(default, "Which slots the wearer has", item, error);
            return null;
        }
    }

    /// <summary>Notes what somebody can have before items move that they have or get, to cut it once after all of it.</summary>
    public void HoldCutsOf(EntityId holder)
    {
        while (Store.TryGetTarget(holder, _schema.Holder, out EntityId next))
        {
            holder = next;
        }
        if (!_holdsCuts)
        {
            _maxima.Clear();
            _holdsCuts = true;
            _cutsAfterSettling = true;
        }
        for (int index = 0; index < _schema.Amounts.Count; index++)
        {
            NoteMaximum(holder, index, _schema.Amounts[index]);
        }
    }

    private void CutAfterSettling()
    {
        if (_cutsAfterSettling)
        {
            (_cutsAfterSettling, _holdsCuts) = (false, false);
            CutToMaxima();
            _hasUntoldCuts = true;
        }
    }

    // Whoever wakes hears first that it is awake.
    private void TellCutsOfItems()
    {
        if (_hasUntoldCuts && _waking.Count == 0)
        {
            _hasUntoldCuts = false;
            TellCuts();
        }
    }

    /// <summary>Finds out whom an item acts for, with those worn by it, after it has moved or its holder has.</summary>
    public void UpdateUse(EntityId item)
    {
        UpdatePiece(item);
        EntityId wearer = FindWearer(item);
        _wearers.TryGetValue(item, out EntityId before);
        if (wearer == before)
        {
            return;
        }
        if (before != default)
        {
            _itemsInUse.Remove(before, item);
            _wearers.Remove(item);
            NoteChange(before);
            Raise(before, _schema.ChangeAspects.Wearing);
        }
        if (wearer != default)
        {
            _itemsInUse.Add(wearer, item);
            _wearers.Add(item, wearer);
            NoteChange(wearer);
            Raise(wearer, _schema.ChangeAspects.Wearing);
        }
        if (before != default && wearer != default)
        {
            _passing.Add(item);
        }
        if (Exists(item))
        {
            _toReclaim.Add(item);
            SettleLater(item);
        }
        List<EntityId> held = ListSources(item, _schema.Holder);
        foreach (EntityId worn in held)
        {
            UpdateUse(worn);
        }
        ReturnList(held);
    }

    /// <summary>Takes up an item that is in the storage already, after a load.</summary>
    public void RegisterItem(EntityId item)
    {
        UpdateItemIndex(item);
        if (FindWearer(item) is var wearer && wearer != default)
        {
            _itemsInUse.Add(wearer, item);
            _wearers.Add(item, wearer);
        }
        RegisterPiece(item);
    }

    // Lets go of what a rule has claimed for somebody else, and claims it for whom it acts now. That pushes nobody out.
    private void Reclaim(EntityId use)
    {
        ReleaseClaims(use);
        SleepReasons reasons = SleepReasonsOf(use);
        if ((reasons & SleepReasons.NotInUse) != SleepReasons.None)
        {
            return;
        }
        ClaimSet claims;
        try
        {
            claims = DeclaredClaims(ParametersOf(use), OwnerOf(use), IsOfStep(use));
        }
        catch (Exception error)
        {
            // It claims nothing for whoever wears it now.
            Report(Store.Get(use, _schema.Rule).Declaration.Name, use, error);
            return;
        }
        foreach (Claim claim in claims)
        {
            if (claim.Kind.CountsDuring(reasons) && FindMisfit(use, claim, takesOver: false) is not null)
            {
                Lose(StoreClaim(use, claim), use, claim.Kind, claim.Target, ClaimLossReason.NoLongerFits);
            }
            else
            {
                TakeClaims(use, ClaimSet.From([claim]));
            }
        }
    }
}
