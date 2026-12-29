// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Characters.Equipment;
using Ore.Content;
using Ore.Navigation;
using Ore.Physics;
using Ore.Simulation.Items;
using Ore.Simulation.Movement;
using Ore.Simulation.Profiling;
using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <content>Who holds which items, and which lie on the ground.</content>
internal sealed partial class RuleRunner
{
    private readonly HashSet<EntityId> _cameInStep = [];

    public LinkKind HolderKind => _schema.Holder;

    public StateKind<ulong> SlotsKind => _schema.Slots;

    public StateKind<NavigationPlace> GroundKind => _schema.Ground;

    public StateKind<GridCell> CellKind => _schema.Cell;

    /// <param name="item">What somebody carries.</param>
    /// <param name="cell">Its cell, or null for none.</param>
    public void SetCell(EntityId item, GridCell? cell)
    {
        if (cell is { } place)
        {
            Store.Set(item, _schema.Cell, place);
        }
        else
        {
            Store.Clear(item, _schema.Cell);
        }
        NoteChange(item);
    }

    public StateKind<double> PileKind => _schema.Pile;

    public Request<ItemsMoved> AskToMoveItems(in MoveItems request, EntityId asker)
    {
        MoveItems copy = WithCopies(FindWear(request));
        ItemMove[] moves = [.. copy.Moves];
        EntityId[]? parts = null;
        for (int index = 0; index < moves.Length; index++)
        {
            if (moves[index].Count is not null)
            {
                EntityId part = Reserve(asker, Lasts.ByItself);
                moves[index] = moves[index] with { Part = part };
                parts = [.. parts ?? [], part];
            }
        }
        return AskFor(_schema.MoveItems, copy with { Moves = moves }, asker, parts: parts);
    }

    /// <summary>How much one item holds when it is full, such as three uses.</summary>
    public double CapacityOf(EntityId item) => _schema.FindCapacity?.Invoke(View, item) ?? 1;

    public bool HasUse(EntityId item) => _schema.FindCapacity?.Invoke(View, item) is not null;

    public ItemUse? FindUse(EntityId item) => _schema.FindUse?.Invoke(View, item);

    public ItemRoom? RoomOf(EntityId holder) => _schema.ItemOptions?.RoomOf?.Invoke(View, holder);

    public int MostInPile(EntityId item) => _schema.FindMostInPile?.Invoke(View, item) ?? 1;

    /// <summary>Whether an item goes by a name: the id of its definition, or one of its marks.</summary>
    public bool GoesBy(EntityId item, DefinitionId name) => _schema.GoesBy?.Invoke(View, item, name) ?? false;

    public bool AbilityHasAnyMark(DefinitionId ability, IReadOnlyList<DefinitionId> marks) =>
        ability != default && _schema.AbilityHasAnyMark?.Invoke(ability, marks) == true;

    public bool AsksWhoTakes => _schema.ItemOptions?.CanTake is not null;

    public bool CanTake(EntityId item, EntityId by) => _schema.ItemOptions?.CanTake?.Invoke(View, item, by) ?? true;

    /// <summary>Whether an item holds others, which would end with it.</summary>
    public bool HoldsSomething(EntityId item)
    {
        foreach (EntityId held in Store.Sources(item, _schema.Holder))
        {
            if (Exists(held))
            {
                return true;
            }
        }
        return false;
    }

    public bool HasRules(EntityId item) => OwnerRules.Of(item) is { Count: > 0 };

    /// <summary>Whether two items are alike in all but where they are and how many each stands for, once both are with a holder.</summary>
    public bool AreAlike(EntityId item, EntityId other, EntityId holder)
    {
        if (item == other || MostInPile(item) <= 1 || HasRules(item) || HasRules(other) || !Store.AreAlike(item, other, KindsApartFromLikeness))
        {
            return false;
        }
        bool stays = IsHeldBy(item, holder);
        bool otherStays = IsHeldBy(other, holder);
        foreach (StateKind kind in KindsThatMayEnd)
        {
            if (!kind.EndsWith(View, holder))
            {
                continue;
            }
            if (stays && otherStays ? !Store.AreAlike(item, other, kind) : (stays && Store.Has(item, kind)) || (otherStays && Store.Has(other, kind)))
            {
                return false;
            }
        }
        return true;
    }

    private bool IsHeldBy(EntityId item, EntityId holder) => Store.TryGetTarget(item, _schema.Holder, out EntityId present) && present == holder;

    private StateKind[] KindsThatMayEnd => field ??= [.. _schema.States.Kinds.ToArray().Where(static kind => kind.EndsWithHolder || kind.IsMemory)];

    private StateKind[] KindsApartFromLikeness => field ??= [.. KindsOfPlace, _schema.Name, .. KindsThatMayEnd];

    // Of what is traded, whoever asks for the payment writes it anew.
    private bool IsWritten(StateKind kind, EntityId from, EntityId to, EntityId paymentBy) =>
        paymentBy != default && (from == paymentBy || to == paymentBy) && kind.IsWrittenBy(View, paymentBy);

    private bool EndsWithMove(StateKind kind, in ItemMove move, EntityId paymentBy) =>
        move.From != move.To && kind.EndsWith(View, move.From) && !IsWritten(kind, move.From, move.To, paymentBy);

    /// <summary>Takes from an item what it has only as long as one holder has it.</summary>
    public void EndWithHolder(in ItemMove move, EntityId paymentBy)
    {
        foreach (StateKind kind in KindsThatMayEnd)
        {
            if (EndsWithMove(kind, move, paymentBy))
            {
                End(move.Item, kind);
            }
        }
    }

    private void End(EntityId item, StateKind kind)
    {
        if (Store.Clear(item, kind))
        {
            NoteChange(item, kind);
        }
        if (kind.IsMemory)
        {
            List<EntityId> held = ListSources(item, _schema.Holder);
            foreach (EntityId one in held)
            {
                End(one, kind);
            }
            ReturnList(held);
        }
    }

    /// <summary>Gives the piles that others go into what they remember then, and ends their names.</summary>
    public void JoinMemories(IReadOnlyList<ItemMoved> moves, PlannedMoves plan, EntityId paymentBy)
    {
        for (int index = 0; index < moves.Count; index++)
        {
            ItemMoved moved = moves[index];
            if (moved.Became != moved.Item && View.IsItem(moved.Became) && !plan.IsPurse(moved.Became))
            {
                EndName(moved.Became);
            }
        }
        foreach (StateKind kind in KindsThatMayEnd)
        {
            for (int index = 0; index < moves.Count && kind.IsMemory; index++)
            {
                ItemMoved moved = moves[index];
                if (moved.Became == moved.Item || moved.Became == plan.IdOf(moved.Item, isPart: true) || !View.IsItem(moved.Became)
                    || kind.EndsWith(View, moved.To) || IsWritten(kind, moved.From, moved.To, paymentBy))
                {
                    continue;
                }
                EntityId other = kind.EndsWith(View, moved.From) ? default : moved.Item;
                if (Store.Has(moved.Became, kind) || (other != default && Store.Has(other, kind)))
                {
                    kind.Join(Store, moved.Became, other);
                    NoteChange(moved.Became, kind);
                }
            }
        }
    }

    private StateKind[] KindsOfPlace => field ??= [_schema.Holder, _schema.Slots, _schema.Ground, _schema.Facing, _schema.Cell, _schema.Pile, _schema.Away, _schema.Idle];

    /// <summary>Makes the part of a pile that moves an item of its own, where it is to be.</summary>
    public void TakeFromPile(in ItemMove move, EntityId paymentBy)
    {
        EntityId part = move.Part;
        List<StateKind> apart = [.. KindsOfPlace, _schema.Name];
        foreach (StateKind kind in KindsThatMayEnd)
        {
            if (EndsWithMove(kind, move, paymentBy))
            {
                apart.Add(kind);
            }
        }
        Store.Repeat(move.Item, part, apart);
        foreach (StateValue state in StatesOf(move.Place is { } place ? new NewItem(place) { Facing = move.Facing } : new NewItem(move.To, move.Slots)))
        {
            state.GiveTo(Store, part);
        }
        _pending.Remove(part);
        if (_schema.ItemNeeds?.HasNeeds(View, part) == true)
        {
            Store.Set(part, _schema.Idle);
        }
        if (IsHeldAway(part))
        {
            Store.Set(part, _schema.Away);
        }
        OnGround.UpdateIndex(part);
    }

    public void TakeFromItem(EntityId item, double amount, bool removesWhenEmpty)
    {
        double left = View.GetLeft(item) - amount;
        if (left <= 0 && removesWhenEmpty)
        {
            RemoveOwner(item, with: default);
            return;
        }
        Store.Set(item, _schema.Pile, Math.Max(0, left));
        NoteChangeOfHolder(item, cameOrWent: true);
    }

    /// <summary>Gives piles their new numbers. One that is used up is gone.</summary>
    public void SetCounts(PlannedMoves plan)
    {
        for (int index = 0; index < plan.Left.Count; index++)
        {
            (EntityId item, bool isPart, double left) = plan.Left[index];
            if (left > 0)
            {
                EntityId pile = plan.IdOf(item, isPart);
                Store.Set(pile, _schema.Pile, left);
                NoteChangeOfHolder(pile, cameOrWent: true);
            }
        }
        // Last, so that whoever hears of it finds the others as they are now.
        for (int index = 0; index < plan.Left.Count; index++)
        {
            if (plan.Left[index].Left == 0)
            {
                RemoveOwner(plan.Left[index].Item, with: default);
            }
        }
    }

    // A check is over before the caller can change its lists, so it needs no copies.
    public Refusal? CheckMoveItems(in MoveItems request) =>
        Check(_schema.MoveItems, request.Moves is null ? request with { Moves = [] } : FindWear(request));

    public Request<ItemCharged> AskToChargeItem(in ChargeItem request, EntityId asker) => AskFor(_schema.ChargeItem, request, asker);

    public Refusal? CheckChargeItem(in ChargeItem request) => Check(_schema.ChargeItem, request);

    public Request<ItemPoured> AskToPourItem(in PourItem request, EntityId asker) => AskFor(_schema.PourItem, request, asker);

    public Refusal? CheckPourItem(in PourItem request) => Check(_schema.PourItem, request);

    public Request<SetChosen> AskToChooseSet(ChooseSet request, EntityId asker) => AskFor(_schema.ChooseSet, request, asker);

    public Refusal? CheckChooseSet(ChooseSet request) => Check(_schema.ChooseSet, request);

    public float GetSwitchSeconds(EntityId wearer) => Math.Max(0, _schema.ItemOptions?.SwitchSeconds?.Invoke(View, wearer) ?? 0);

    /// <summary>Checks what <see cref="World.ChooseSet"/> asks for, which is a switch when it takes time.</summary>
    public Refusal? CheckChoosingSet(ChooseSet request)
    {
        float seconds = GetSwitchSeconds(request.Wearer);
        return seconds > 0
            ? CheckOnly(new Attach(request.Wearer, new SwitchingSet(request.Number, seconds)))
            : CheckChooseSet(request);
    }

    public StateKind<int> ChosenSetKind => _schema.ChosenSet;

    public StateKind<DefinitionId> GivenByKind => _schema.GivenBy;

    // The caller may change its lists before this lands.
    // A move that finds no way to wear the item stays as it is, and is refused for that.
    private MoveItems FindWear(in MoveItems request)
    {
        if (request.Moves is not { } moves || !moves.Any(static move => move.Wear) || _schema.Equipment is not { } equipment)
        {
            return request;
        }
        List<ItemMove> all = [];
        List<ItemMove> planned = [];
        foreach (ItemMove move in moves)
        {
            if (move.Wear && View.IsItem(move.Item) && PlanAfter(all, equipment, move, planned) is null && planned.Count > 0)
            {
                all.AddRange(planned.Select(one => one.Item == move.Item ? one with { From = move.From, Count = move.Count } : one));
            }
            else
            {
                all.Add(move);
            }
        }
        return request with { Moves = all };
    }

    // Two rings of one request go on two fingers. What cannot move as it is asked for is refused anyway.
    private Refusal? PlanAfter(List<ItemMove> earlier, Equipment equipment, ItemMove move, List<ItemMove> planned)
    {
        ItemMove[] whole = [.. earlier.Where(static one => !one.Wear && !one.Joins && one.Into == default).Select(static one => one with { Count = null })];
        return whole.Length == 0 || MoveItemsOperation.CheckPlaces(whole, View) is not null
            ? equipment.Plan(View, move.To, move.Item, planned)
            : View.AsIf(new AsIf { Moves = whole }, (equipment, move, planned), static (world, asked) => asked.equipment.Plan(world, asked.move.To, asked.move.Item, asked.planned));
    }

    public Refusal? CheckWear(EntityId wearer, EntityId item, SlotSet slots) => _schema.ItemOptions?.CanWear?.Invoke(View, wearer, item, slots);

    public SlotNames SlotNames => _schema.SlotNames;

    public bool TryFindSlots(EntityId wearer, IReadOnlyList<string> names, out SlotSet slots)
    {
        SlotLayout? layout = FindLayout(wearer);
        slots = default;
        foreach (string name in names)
        {
            int? number = layout is not null ? SlotNames.Find(name) : !_schema.HasLayouts && int.TryParse(name, out int plain) ? plain : null;
            if (number is not (>= 0 and < SlotNames.Most) || layout?.All.Contains(number.Value) == false)
            {
                slots = default;
                return false;
            }
            slots = new(slots.Bits | SlotSet.Of(number.Value).Bits);
        }
        return true;
    }

    public SlotLayout? FindLayout(EntityId wearer) => _schema.FindLayout(View, wearer);

    /// <summary>Why an item cannot be worn in these slots, by the layout of the wearer and what the item takes.</summary>
    public Refusal? CheckFit(EntityId wearer, EntityId item, SlotSet slots)
    {
        if (!_schema.HasLayouts || slots.IsEmpty || !IsHeldToALayout(wearer))
        {
            return null;
        }
        bool fits = FindLayout(wearer) is { } layout && (slots.Bits & ~layout.All.Bits) == 0 && layout.IsInOneSet(slots)
            && (_schema.Equipment is not { } equipment || !equipment.IsOfContent(View, item) || equipment.FindWays(View, wearer, item).Contains(slots));
        return fits ? null : Refusal.With("it cannot be worn there", kind: ItemRefusals.DoesNotFit, about: item);
    }

    private bool IsHeldToALayout(EntityId wearer) => _schema.Equipment?.IsOfContent(View, wearer) != false;

    /// <summary>After a load, takes off what is worn in a slot that its wearer no longer has. It is carried then, or lies beside them if there is no room.</summary>
    /// <returns>The names of the slots that are gone.</returns>
    public IReadOnlyList<string> TakeOffWhatHasNoSlot(List<EntityId> taken)
    {
        foreach (EntityId wearer in ListOf(Store.With(_schema.ChosenSet)))
        {
            if (Store.Get(wearer, _schema.ChosenSet) is var chosen && (chosen < 0 || chosen >= (FindLayout(wearer)?.Sets?.Sets.Length ?? 0)))
            {
                Store.Clear(wearer, _schema.ChosenSet);
            }
        }
        ulong gone = 0;
        foreach (EntityId item in _schema.HasLayouts ? ListOf(Store.With(_schema.Slots)) : [])
        {
            ulong lost = Store.TryGetTarget(item, _schema.Holder, out EntityId holder) && IsHeldToALayout(holder) ? Store.Get(item, _schema.Slots) & ~(FindLayout(holder)?.All.Bits ?? 0) : 0;
            if (lost != 0)
            {
                gone |= lost;
                Store.Set(item, _schema.Slots, 0UL);
                taken.Add(item);
            }
        }
        return _schema.SlotNames.NamesOf(new SlotSet(gone));

        static List<EntityId> ListOf(EntityStore.EntitiesWith all)
        {
            List<EntityId> found = [];
            foreach (EntityId entity in all)
            {
                found.Add(entity);
            }
            return found;
        }
    }

    /// <summary>Gives what was taken off its place among what is carried, or has it laid beside whoever has no room.</summary>
    public void MakeRoomFor(List<EntityId> taken)
    {
        foreach (EntityId item in taken)
        {
            Store.TryGetTarget(item, _schema.Holder, out EntityId holder);
            ItemMove move = new(item, holder, holder);
            ItemPlacing placing = new(PlannedMoves.Of(move, View.GetLeft(item)));
            if (ItemsAfter.FindRoom([holder], _schema.ItemOptions!.RoomOf, View, placing, [move]) is null)
            {
                foreach ((EntityId placed, _, GridCell? cell) in placing.Cells)
                {
                    SetCell(placed, cell);
                }
            }
            else if (Equipment.TryFindPlaceBeside(View, holder, out NavigationPlace place))
            {
                AskToMoveItems(new MoveItems([new ItemMove(item, holder, default) { Place = place }]), default);
            }
        }
    }

    private static MoveItems WithCopies(in MoveItems request) =>
        request with
        {
            Moves = request.Moves ?? [],
            Payments = request.Payments is null ? null : [.. request.Payments],
            Agreed = request.Agreed is null ? null : [.. request.Agreed],
            Takes = request.Takes is null ? null : [.. request.Takes],
        };

    /// <exception cref="InvalidOperationException">The call that is being made has asked for something that changes who wears what.</exception>
    public void ThrowIfWearingWasAsked()
    {
        OnGround.ThrowIfAsked(_schema.Holder);
        OnGround.ThrowIfAsked(_schema.ChosenSet);
    }

    /// <summary>Finds the items that somebody holds, the one that was created first before the others.</summary>
    public void FindHeld(EntityId holder, List<EntityId> found, bool onlyWorn)
    {
        OnGround.ThrowIfAsked(_schema.Holder);
        found.Clear();
        foreach (EntityId item in Store.Sources(holder, _schema.Holder))
        {
            AddIfHeld(item);
        }
        foreach (ItemMove move in _asIf ?? [])
        {
            if (!found.Contains(move.Item))
            {
                AddIfHeld(move.Item);
            }
        }
        SortBySerial(found);

        void AddIfHeld(EntityId item)
        {
            if (Exists(item) && WhereIs(item) is var (now, slots) && now == holder && !(onlyWorn && slots.IsEmpty))
            {
                found.Add(item);
            }
        }
    }

    public void FindItemsNear(Vector3 point, float radius, List<EntityId> found)
    {
        OnGround.ThrowIfAsked(_schema.Ground);
        OnGround.Near.Clear();
        foreach (BroadPhaseHit hit in OnGround.Bodies.OverlapSphere(point, radius, 1u << GroundRunner.ItemLayer, BroadPhaseOrder.None).Timed(OnGround.Queries.FindItemsNear))
        {
            EntityId item = new(hit.Key);
            float distance = Vector3.Distance(Store.Get(item, _schema.Ground).Position, point);
            if (distance <= radius)
            {
                OnGround.Near.Add((distance, item));
            }
        }
        OnGround.ListNearest(found);
    }

    /// <summary>Notes that what somebody holds has changed, which counts for the values of whoever holds them too.</summary>
    /// <param name="holder">Who holds something else now, or an entity that came or went.</param>
    /// <param name="cameOrWent">Whether it is the entity that came or went, so that only its holder holds something else.</param>
    public void NoteChangeOfHolder(EntityId holder, bool cameOrWent = false)
    {
        if (!cameOrWent && holder != default)
        {
            Raise(holder, _schema.ChangeAspects.Items);
        }
        else if (Store.TryGetTarget(holder, _schema.Holder, out EntityId direct))
        {
            Raise(direct, _schema.ChangeAspects.Items);
        }
        while (holder != default)
        {
            NoteChange(holder);
            holder = Store.TryGetTarget(holder, _schema.Holder, out EntityId next) ? next : default;
        }
    }

    internal void UpdateItemIndex(EntityId item)
    {
        if (Store.Has(item, _schema.Slots))
        {
            _groundNews.TryAdd(item, default);
            OnGround.Bodies.Remove(item.Value);
            bool isAsleep = IsAway(item);
            if (Exists(item) && (!isAsleep || StaysInVolumes(item)) && Store.TryGet(item, _schema.Ground, out NavigationPlace place))
            {
                OnGround.Bodies.Add(item.Value, new(place.Position, place.Position), isAsleep ? GroundRunner.SleepingThingLayer : GroundRunner.ItemLayer);
            }
        }
    }

    internal StateValue[] StatesOf(in NewItem item) =>
    [
        _schema.Slots.WithValue(item.Slots.Bits),
        item.Holder == default ? _schema.Ground.WithValue(item.Place) : _schema.Holder.WithTarget(item.Holder),
        .. (ReadOnlySpan<StateValue>)(item.Facing != 0 && item.Holder == default ? [_schema.Facing.WithValue(Turning.Normalize(item.Facing))] : []),
        .. (ReadOnlySpan<StateValue>)(item.Count > 1 ? [_schema.Pile.WithValue(item.Count)] : []),
    ];

    private Refusal? CheckNewItemOrReport(in RuleRequest request, in NewItem item, out ItemPlacing? placing)
    {
        placing = null;
        try
        {
            bool isRecorded = request.Record is not null;
            bool hasCount = isRecorded && Store.Has(request.Entity, _schema.Pile);
            // How much each holds is known only now that it has the state of its definition.
            if (item.Count > 1 && !hasCount)
            {
                Store.Set(request.Entity, _schema.Pile, item.Count * CapacityOf(request.Entity));
            }
            // A pile that lasted is as large as it was, also if the content of the day allows fewer.
            return CheckNewItem(request.Entity, hasCount ? item with { Count = View.GetCount(request.Entity) } : item with { Joins = item.Joins && request.Rules!.Length == 0 }, isRecorded, out placing);
        }
        catch (Exception error)
        {
            Report("ore:items", request.Asker, error);
            return new Refusal("the game failed to say whether there is room for it");
        }
    }

    // Why a new item cannot be where it is to be, or null. It has its states already, and does not exist yet.
    private Refusal? CheckNewItem(EntityId id, in NewItem item, bool isRecorded, out ItemPlacing? placing)
    {
        placing = null;
        if (item.Count < 1 || (item.Count > 1 && !isRecorded && item.Count > MostInPile(id)))
        {
            return Refusal.Mistake("{Number} cannot be one pile", number: item.Count);
        }
        if (item.Holder == default)
        {
            return null;
        }
        if (!View.CanHold(item.Holder, item.Slots))
        {
            return new Refusal("{About} cannot hold it") { Kind = new("ore:cannot-hold"), About = item.Holder };
        }
        foreach (EntityId other in Store.Sources(item.Holder, _schema.Holder))
        {
            if (Exists(other) && new SlotSet(Store.Get(other, _schema.Slots)).Overlaps(item.Slots))
            {
                return new Refusal("{About} is worn there") { Kind = ItemRefusals.SlotTaken, About = other };
            }
        }
        if (CheckFit(item.Holder, id, item.Slots) is { } misfit)
        {
            return misfit;
        }
        if (item.Joins && (!item.Slots.IsEmpty || item.Cell is not null))
        {
            return Refusal.Mistake("what is to have a slot or a cell goes into no pile");
        }
        if (item.MayWait && (!item.Slots.IsEmpty || item.Cell is not null))
        {
            return Refusal.Mistake("what is to have a slot or a cell waits for none");
        }
        bool joins = item.Joins && FindPurse(id, item.Holder) is null;
        if (_schema.ItemOptions!.RoomOf is null && !joins)
        {
            return null;
        }
        ItemMove move = new(id, default, item.Holder) { Slots = item.Slots, Cell = item.Cell, Joins = joins, MayWait = item.MayWait };
        placing = new(joins ? PlannedMoves.Plan(new MoveItems([move]), View, tells: true) : PlannedMoves.Of(move, View.GetLeft(id)));
        return ItemsAfter.FindRoom([item.Holder], _schema.ItemOptions!.RoomOf, View, placing, [move]);
    }

    /// <summary>Pours a new item into the piles that it fills.</summary>
    /// <returns>Whether nothing of it is left, so that it is gone.</returns>
    private bool PourNewItem(EntityId holder, ItemPlacing? placing)
    {
        if (placing?.Plan is not { Told: { } told } plan)
        {
            return false;
        }
        JoinMemories(told, plan, paymentBy: default);
        SetCounts(plan);
        if (plan.Places.Count > 0)
        {
            return false;
        }
        TellNewItem(holder, placing);
        return true;
    }

    // Tells whoever got a new item, and whoever carries them if what they carry has other cells. Who came in the same step tells so by that.
    private void TellNewItem(EntityId holder, ItemPlacing? placing)
    {
        Landing.Begin("ore:items");
        using RentedList<EntityId> told = new();
        if (!_cameInStep.Contains(holder))
        {
            told.List.Add(holder);
        }
        for (int index = 0; index < placing?.Cells.Count; index++)
        {
            EntityId other = placing.Cells[index].Holder;
            if (!_cameInStep.Contains(other) && !told.List.Contains(other))
            {
                told.List.Add(other);
            }
        }
        foreach (EntityId one in told.List)
        {
            TellWhoeverTakesPart(one, new ItemsChanged(one, default, default));
        }
    }
}
