// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Characters.Equipment;
using Ore.Content;
using Ore.Simulation.Items;
using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <content>Changes what an item that exists was made with: one rule that says it, and those that are given by it.</content>
internal sealed partial class RuleRunner
{
    public RuleParameters? FindMadeAsIf(EntityId item) => _givenMade is { } given && given.Item == item ? given.Made : null;

    /// <summary>Why an item cannot stay where it is once it is made with something else, or null. What the game would refuse today already is no reason.</summary>
    /// <param name="item">The item.</param>
    /// <param name="made">The rule that says what it is made with then.</param>
    /// <param name="cells">Gets the cells that change, if it is given. An item keeps its cell if it can, and gets another one otherwise.</param>
    public Refusal? CheckRemade(EntityId item, RuleParameters made, List<(EntityId Item, EntityId Holder, GridCell? Cell)>? cells)
    {
        (EntityId holder, SlotSet slots) = WhereIs(item);
        if (holder == default)
        {
            return null;
        }
        AsIf then = new() { Made = (item, made) };
        Refusal? notWorn = slots.IsEmpty || CheckWear(holder, item, slots) is not null ? null
            : AskAsIf(then, (Runner: this, holder, item, slots), static (_, asked) => asked.Runner.CheckWear(asked.holder, asked.item, asked.slots));
        if (notWorn is not null)
        {
            return MoveItemsOperation.NotToBeWorn(notWorn, item);
        }
        if (_schema.ItemOptions?.RoomOf is null)
        {
            return null;
        }
        GridCell? cell = Store.TryGet(item, _schema.Cell, out GridCell now) ? now : null;
        ItemMove stays = new(item, holder, holder) { Slots = slots, Cell = cell, MayWait = slots.IsEmpty && cell is null };
        if (FindRoomFor(stays, out _) is not null)
        {
            return null;
        }
        (Refusal? noRoom, ItemPlacing placing) = AskAsIf(then, (Runner: this, stays), static (_, asked) => (asked.Runner.FindRoomFor(asked.stays, out ItemPlacing placing), placing));
        if (noRoom is not null && cell is not null)
        {
            (noRoom, placing) = AskAsIf(
                then, (Runner: this, Moves: stays with { Cell = null }), static (_, asked) => (asked.Runner.FindRoomFor(asked.Moves, out ItemPlacing placing), placing));
        }
        if (noRoom is null && cells is not null)
        {
            cells.AddRange(placing.Cells.Where(one => (Store.TryGet(one.Item, _schema.Cell, out GridCell had) ? had : (GridCell?)null) != one.Cell));
        }
        return noRoom;
    }

    private Refusal? FindRoomFor(ItemMove move, out ItemPlacing placing)
    {
        placing = new(PlannedMoves.Of(move, View.GetLeft(move.Item)));
        return ItemsAfter.FindRoom([move.To], _schema.ItemOptions!.RoomOf, View, placing, [move]);
    }

    /// <summary>Puts the rule that says what an item is made with in the place of the one before, ends what it was given by all but some givers, and attaches what new ones give.</summary>
    /// <param name="item">The item.</param>
    /// <param name="made">The rule that says it. An item has one of its kind at most.</param>
    /// <param name="kept">The givers whose rules go on as they are.</param>
    /// <param name="gifts">What is attached.</param>
    /// <param name="cells">The cells that change, from <see cref="CheckRemade"/>.</param>
    /// <param name="attached">Gets the new rules, which have to be told of it.</param>
    public void Remake(
        EntityId item, RuleParameters made, IReadOnlyList<DefinitionId> kept, IReadOnlyList<(DefinitionId Giver, RuleParameters Rule)> gifts,
        IReadOnlyList<(EntityId Item, EntityId Holder, GridCell? Cell)> cells, List<EntityId> attached)
    {
        EntityId holder = WhereIs(item).Holder;
        if (holder != default)
        {
            HoldCutsOf(holder);
        }
        bool isSaid = false;
        using RentedList<EntityId> uses = new();
        uses.List.AddRange(OwnerRules.Of(item) ?? _none);
        foreach (EntityId use in uses.List)
        {
            if (!Exists(use))
            {
                continue;
            }
            if (Store.TryGet(use, _schema.GivenBy, out DefinitionId giver))
            {
                if (!kept.Contains(giver) && !IsOfStep(use))
                {
                    EndRule(use, EndReason.Replaced);
                }
            }
            else if (Store.Get(use, _schema.Rule) is var said && said.Parameters.GetType() == made.GetType())
            {
                Store.Set(use, _schema.Rule, said with { Parameters = made });
                NoteChangeOfRule(use);
                isSaid = true;
            }
        }
        if (!isSaid)
        {
            AttachGift(item, made, giver: default, attached);
        }
        foreach ((DefinitionId giver, RuleParameters gift) in gifts)
        {
            AttachGift(item, gift, giver, attached);
        }
        foreach ((EntityId placed, _, GridCell? cell) in cells)
        {
            SetCell(placed, cell);
        }
        if (holder != default)
        {
            NoteChangeOfHolder(holder);
        }
    }

    // As with something new, one that cannot be attached does not keep the others from it.
    private void AttachGift(EntityId item, RuleParameters gift, DefinitionId giver, List<EntityId> attached)
    {
        Attach attach = Complete(new Attach(item, gift) { GivenBy = giver }, asker: default) with { Use = Reserve(asker: default, Lasts.ByItself) };
        if (CheckAttach(attach, out StackPlan? plan) is { } refusal)
        {
            ReleasePlan(plan);
            DropNew(attach.Use);
            Inform(default, $"The item {item} does not get '{_schema.RuleOf(gift).Name}' of '{giver}': {refusal.Reason}.");
            return;
        }
        Attach(attach, plan);
        if (plan is null || plan.Renewed == default)
        {
            attached.Add(attach.Use);
        }
        ReleasePlan(plan);
    }
}
