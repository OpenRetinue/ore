// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Items;
using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <content>Turns items into an amount of whoever gets them, or of their group.</content>
internal sealed partial class RuleRunner
{
    private readonly List<EntityId> _toEmpty = [];

    /// <summary>Who would have more of which amount if somebody got an item, or null if it stays an item.</summary>
    /// <param name="item">The item, which need not exist yet.</param>
    /// <param name="holder">Who gets it, or a bag that somebody carries.</param>
    public Purse? FindPurse(EntityId item, EntityId holder)
    {
        if (holder == default || _schema.FindAmountOfItem?.Invoke(View, item) is not { } amount)
        {
            return null;
        }
        return FindWhoHas(holder, amount) is var who && who != default ? new(who, amount) : null;
    }

    /// <summary>Who has an amount for somebody: themselves, their group, or whoever carries them. The default if nobody does.</summary>
    public EntityId FindWhoHas(EntityId somebody, Amount amount)
    {
        for (EntityId who = somebody; who != default && Exists(who); who = Store.TryGetTarget(who, _schema.Holder, out EntityId next) ? next : default)
        {
            if (Store.Has(who, amount.State))
            {
                return who;
            }
            if (TryGetGroup(who, out EntityId group) && Store.Has(group, amount.State))
            {
                return group;
            }
        }
        return default;
    }

    public bool AsksForPayment(EntityId who) => Exists(who) && OwnerRules.Of(who, typeof(IAskPayment)) is { Count: > 0 };

    public Refusal? AskPayment(in MoveItems request, List<Payment> payments) => Questions.AskPayment(request, payments);

    /// <summary>Has what somebody or a bag holds become an amount, once what is under way has landed.</summary>
    public void EmptyLater(EntityId holder)
    {
        if (_schema.FindAmountOfItem is not null)
        {
            _toEmpty.Add(holder);
        }
    }

    private void EmptyThoseWhoJoined()
    {
        foreach (EntityId holder in _toEmpty)
        {
            Empty(holder);
        }
        _toEmpty.Clear();
    }

    private void Empty(EntityId holder)
    {
        List<EntityId> held = ListSources(holder, _schema.Holder);
        foreach (EntityId item in held)
        {
            if (!Exists(item))
            {
                continue;
            }
            if (FindPurse(item, holder) is { } purse && purse.GetRoom(View) > 0)
            {
                AskToMoveItems(new MoveItems([new ItemMove(item, holder, holder)]), default);
            }
            Empty(item);
        }
        ReturnList(held);
    }

    /// <summary>Lands a new item that becomes an amount at once. It is gone before anybody could see it with its holder.</summary>
    /// <returns>Whether it did, or was refused since nothing more fits. Otherwise it is an item as any other.</returns>
    private bool LandAsAmount(in RuleRequest request, in NewItem item)
    {
        if (FindPurse(request.Entity, item.Holder) is not { } purse || !View.CanHold(item.Holder, item.Slots))
        {
            return false;
        }
        bool isRecorded = request.Record is not null && Store.Has(request.Entity, _schema.Pile);
        int count = isRecorded ? View.GetCount(request.Entity) : item.Count;
        if (count < 1 || (!isRecorded && count > MostInPile(request.Entity)))
        {
            return false;
        }
        int fits = Math.Min(count, purse.GetRoom(View));
        if (item.KeepsRest && fits < count)
        {
            EmptyLater(item.Holder);
            return false;
        }
        if (fits == 0)
        {
            Refuse(request, purse.Full);
        }
        else if (TryAccept(request))
        {
            ChangeAmount(purse.Of, purse.Amount, fits);
            RemoveOwner(request.Entity, with: default);
            Landing.Begin("ore:items");
            TellWhoeverTakesPart(purse.Of, new ItemBecameAmount(purse.Of, purse.Amount, fits, count - fits, request.Entity, item.Holder, default, default));
        }
        return true;
    }
}
