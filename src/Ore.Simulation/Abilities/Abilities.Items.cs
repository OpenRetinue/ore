// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Facts;
using Ore.Simulation.Items;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Abilities;

public sealed partial class Abilities
{
    /// <summary>Finds what an item would give if somebody used it now, each effect for itself, such as for a tooltip.</summary>
    /// <remarks>Only what the ability itself gives is in it: not what a shot, an area, a chain or an attached rule does. An effect with a chance counts as if it happened.</remarks>
    /// <param name="world">Reads the state, also in <see cref="WorldView.AsIf{T}(AsIf, Func{WorldView, T})"/>.</param>
    /// <param name="user">Who would use it. They need not have it.</param>
    /// <param name="item">The item.</param>
    /// <param name="found">Gets them in place of what it has.</param>
    /// <param name="target">Whom it would be used on, or null for the user if it is for them.</param>
    [NoAllocation]
    public void FindGifts(WorldView world, EntityId user, EntityId item, List<ItemGift> found, EntityId? target = null)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(found);
        found.Clear();
        if (FindUse(world, item) is { } use)
        {
            FindGifts(world, user, item, use, taken: 0, found, target);
        }
    }

    // Returns how much of the item is on offer for the use, or 0 if nothing is left in it.
    internal double FindGifts(WorldView world, EntityId user, EntityId item, ItemUse use, double taken, List<ItemGift> found, EntityId? target = null)
    {
        found.Clear();
        AbilityPlan plan = PlanOf(use.Ability.Definition);
        ItemInUse offer = world.PerWorld<ItemInUse>();
        offer.Read(world, item, use, taken);
        double offered = offer.Offered;
        if (offer.Left <= 0)
        {
            return 0;
        }
        FindGifts(world, user, plan, offer, found, target);
        return offered;
    }

    /// <param name="world">Reads the state.</param>
    /// <param name="user">Who uses it.</param>
    /// <param name="plan">The ability.</param>
    /// <param name="offer">The item, or null for a use that is paid for already, which can read none.</param>
    /// <param name="found">Gets them beside what it has.</param>
    /// <param name="target">Whom it is used on, or null for the user if it is for them.</param>
    internal void FindGifts(WorldView world, EntityId user, AbilityPlan plan, ItemInUse? offer, List<ItemGift> found, EntityId? target)
    {
        FactScope scope = RentScopeOf(world, user, target ?? (plan.IsForSelf ? user : null), plan.Ability);
        scope.Lent = offer;
        try
        {
            for (int index = 0; index < plan.Do.Count; index++)
            {
                plan.Do[index].Giving?.FindGifts(scope, user, found);
            }
        }
        finally
        {
            scope.Return();
        }
    }

    /// <summary>What somebody has of a kind of item and which one is used next, such as for a place of an action bar. <see cref="UseItem"/> with
    /// <see cref="ItemSupply.Next"/> uses the one that is shown.</summary>
    /// <param name="world">Reads the state.</param>
    /// <param name="user">Who has the items: worn, carried, or in a bag that they hold.</param>
    /// <param name="kind">The id of an item, of one that others inherit from, or a mark.</param>
    [NoAllocation]
    public ItemSupply FindSupply(WorldView world, EntityId user, DefinitionId kind)
    {
        ArgumentNullException.ThrowIfNull(world);
        using RentedList<EntityId> all = new();
        using RentedList<EntityId> inside = new();
        world.FindHeld(user, all.List);
        int count = 0;
        ItemChoice best = default;
        for (int index = 0; index < all.List.Count; index++)
        {
            EntityId item = all.List[index];
            if (_options.Entities.IsOfKind(world, item, kind) && world.GetLeft(item) > 0)
            {
                count += world.GetCount(item);
                if (FindUse(world, item) is { } use && WeighItem(world, user, item, use) is var choice && (best.Item == default || IsBefore(world, choice, best)))
                {
                    best = choice;
                }
            }
            world.FindHeld(item, inside.List);
            for (int held = 0; held < inside.List.Count; held++)
            {
                all.List.Add(inside.List[held]);
            }
        }
        return new(best.Item, count, best.Opened, best.Item == default ? 0 : FindUse(world, best.Item)!.Capacity);
    }

    // By the id in the end, so that a loaded world chooses the same.
    internal bool IsBefore(WorldView world, in ItemChoice one, in ItemChoice other)
    {
        int order = _options.CompareItems?.Invoke(world, one, other) ?? ItemChoice.Compare(one, other);
        return order < 0 || (order == 0 && one.Item.Value < other.Item.Value);
    }

    private ItemChoice WeighItem(WorldView world, EntityId user, EntityId item, ItemUse use)
    {
        using RentedList<ItemGift> gifts = new();
        FindGifts(world, user, item, use, taken: 0, gifts.List);
        AbilityPlan plan = PlanOf(use.Ability.Definition);
        bool isOfUse = CheckMissing(world, user, plan.Ability, item, plan.IsForSelf ? new AbilityTarget(user) : null) is null;
        return ChoiceOf(user, item, isOfUse, gifts.List, world.GetLeft(item), world.GetCount(item), use.Capacity, isOwn: true);
    }

    internal static ItemChoice ChoiceOf(EntityId user, EntityId item, bool isOfUse, List<ItemGift> gifts, double left, int count, double capacity, bool isOwn)
    {
        double gives = 0;
        int amounts = 0;
        for (int index = 0; index < gifts.Count; index++)
        {
            ItemGift gift = gifts[index];
            if (gift.Arrives <= 0)
            {
                continue;
            }
            gives += gift.Arrives;
            bool isNew = true;
            for (int before = 0; before < index; before++)
            {
                isNew &= gifts[before].What != gift.What || gifts[before].Arrives <= 0;
            }
            amounts += isNew ? 1 : 0;
        }
        return new(item, user, isOfUse, gives, amounts, left - ((count - 1) * capacity), capacity, count, isOwn);
    }

    /// <summary>Plans which items a group uses so that everybody gets what they lack of an amount, such as for a key that heals all. Whoever lacks the largest share comes
    /// first, the items are in the order of <see cref="AbilityOptions.CompareItems"/>, and no two count on the same use. What is still coming counts, and so do uses under
    /// way. <see cref="Give"/> carries it out.</summary>
    /// <remarks>Whoever cannot use an item now, such as somebody who is down or stunned, gets nothing. Several items for one member are planned only while their abilities have
    /// <see cref="AbilityDefinition.IsImmediate"/>, and no costs or cooldown.</remarks>
    /// <param name="world">Reads the state.</param>
    /// <param name="amount">What they lack, such as life.</param>
    /// <param name="group">The group. One member uses what another has if <see cref="ItemOptions.CanTake"/> allows it.</param>
    /// <param name="plan">Gets the plan in place of what it has. It is empty if nobody lacks anything or nothing helps.</param>
    public void PlanGiving(WorldView world, Amount amount, EntityId group, List<PlannedGift> plan)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(amount);
        ArgumentNullException.ThrowIfNull(plan);
        plan.Clear();
        new GivingPlanner(this, world, amount).Plan(group, plan);
    }

    /// <summary>Gives all the orders of a plan at once, each for one use. A use that is not immediate takes the place of what its user does, as with <see cref="UseItem"/>.</summary>
    /// <param name="world">The world, between two steps.</param>
    /// <param name="plan">From <see cref="PlanGiving"/>, whole or in part.</param>
    /// <returns>How many orders were given. One that became impossible since is left out.</returns>
    public int Give(World world, IReadOnlyList<PlannedGift> plan)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(plan);
        int given = 0;
        foreach (PlannedGift gift in plan)
        {
            given += UseItem(world, gift.User, gift.Item, new AbilityTarget(gift.User), isOnce: true) is null ? 1 : 0;
        }
        return given;
    }
}
