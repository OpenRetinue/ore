// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Items;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Abilities;

/// <summary>Works out one plan of <see cref="Abilities.PlanGiving"/>.</summary>
internal sealed class GivingPlanner(Abilities abilities, WorldView world, Amount amount)
{
    // A share of the maximum that is no lack, since numbers of formulas have single precision.
    private const double LeastMissing = 1e-6;

    private readonly List<(EntityId Item, EntityId Owner, ItemUse Use)> _items = [];

    // What the plan and the uses under way take of each item, so that no two count on the same.
    private readonly Dictionary<EntityId, double> _taken = [];
    private readonly List<ItemGift> _gifts = [];

    public void Plan(EntityId group, List<PlannedGift> plan)
    {
        List<EntityId> members = [];
        world.FindMembers(group, members);
        List<(EntityId Who, double Lacks, double Most)> lacking = [];
        foreach (EntityId member in members)
        {
            if (world.IsAway(member))
            {
                continue;
            }
            FindItems(member);
            if (world.IsUp(member) && world.Has(member, amount))
            {
                double most = world.GetMaximum(member, amount);
                lacking.Add((member, most - world.Get(member, amount) - world.GetComing(member, amount), most));
            }
        }
        HashSet<EntityId> busy = [];
        for (int index = lacking.Count - 1; index >= 0; index--)
        {
            if (ReadUsesUnderWay(index, lacking))
            {
                busy.Add(lacking[index].Who);
            }
        }
        lacking.RemoveAll(one => busy.Contains(one.Who) || one.Lacks <= one.Most * LeastMissing);
        // The sort keeps the order in which they joined among those who lack the same.
        foreach ((EntityId who, double lacks, double most) in lacking.OrderByDescending(static one => one.Lacks / one.Most))
        {
            double left = lacks;
            while (left > most * LeastMissing && FindBest(who) is { } best)
            {
                double given = Take(who, best.Item, best.Use, left);
                plan.Add(new(who, best.Item, Math.Min(given, left)));
                left -= given;
                AbilityDefinition ability = best.Use.Ability.Definition;
                if (ability.Cooldown?.Of == AbilityHolder.Group)
                {
                    return;
                }
                // Another order would take the place of this one, or be refused until it is paid for.
                if (ability is not { IsImmediate: true, Cooldown: null, Costs.Count: 0, Spends.Count: 0, Takes.Count: 0 })
                {
                    break;
                }
            }
        }
    }

    private void FindItems(EntityId owner)
    {
        List<EntityId> all = [];
        List<EntityId> inside = [];
        world.FindHeld(owner, all);
        for (int index = 0; index < all.Count; index++)
        {
            if (abilities.FindUse(world, all[index]) is { } use)
            {
                _items.Add((all[index], owner, use));
            }
            world.FindHeld(all[index], inside);
            all.AddRange(inside);
        }
    }

    // Whether they are at an order that gives the amount, whose place another would take. What it gives is taken off what each of them lacks.
    private bool ReadUsesUnderWay(int user, List<(EntityId Who, double Lacks, double Most)> lacking)
    {
        EntityId who = lacking[user].Who;
        List<EntityId> rules = [];
        world.FindRules(who, rules);
        bool isBusy = false;
        foreach (EntityId rule in rules)
        {
            if (world.GetParameters(rule) is not UseAbility order || order.Item == default || !world.TryGetState(rule, out AbilityOrderState state) || state.HadEffect)
            {
                continue;
            }
            AbilityDefinition ability = order.Ability.Definition;
            EntityId? target = order.Target.Who != default ? order.Target.Who : null;
            if (state.HasPaid)
            {
                // Its item has lost this use already, and may be gone.
                _gifts.Clear();
                abilities.FindGifts(world, who, abilities.PlanOf(ability), offer: null, _gifts, target);
            }
            else if (Abilities.ItemNow(world, order.Item, state.Item) is var item && world.Exists(item) && abilities.FindUse(world, item) is { } use)
            {
                ability = use.Ability.Definition;
                Take(who, item, use, lacking[user].Lacks, target);
            }
            else
            {
                continue;
            }
            for (int index = 0; index < lacking.Count; index++)
            {
                (EntityId to, double lacks, double most) = lacking[index];
                lacking[index] = (to, lacks - GivenIn(_gifts, to), most);
            }
            isBusy |= !ability.IsImmediate && _gifts.Any(gift => gift.What == amount && gift.Arrives > 0);
        }
        return isBusy;
    }

    private (EntityId Item, ItemUse Use)? FindBest(EntityId who)
    {
        (EntityId Item, ItemUse Use)? best = null;
        ItemChoice least = default;
        foreach ((EntityId item, EntityId owner, ItemUse use) in _items)
        {
            double taken = _taken.GetValueOrDefault(item);
            if (abilities.CheckItem(world, who, item, new AbilityTarget(who)) is not null || abilities.FindGifts(world, who, item, use, taken, _gifts) <= 0 || GivenIn(_gifts, who) <= 0)
            {
                continue;
            }
            double left = world.GetLeft(item) - taken;
            ItemChoice choice = Abilities.ChoiceOf(who, item, isOfUse: true, _gifts, left, ItemInUse.CountOf(left, use.Capacity), use.Capacity, isOwn: owner == who);
            if (best is null || abilities.IsBefore(world, choice, least))
            {
                (best, least) = ((item, use), choice);
            }
        }
        return best;
    }

    // What is of no use goes back into the item before the next one takes from it.
    private double Take(EntityId who, EntityId item, ItemUse use, double lacks, EntityId? target = null)
    {
        double taken = _taken.GetValueOrDefault(item);
        double offered = abilities.FindGifts(world, who, item, use, taken, _gifts, target);
        double given = GivenIn(_gifts, who);
        double share = 1;
        if (use.Holds is not null && abilities.PlanOf(use.Ability.Definition).OnlyGives)
        {
            share = given > 0 ? Math.Clamp(lacks / given, 0, 1) : 0;
            foreach (ItemGift gift in _gifts)
            {
                if (gift.Arrives > 0 && !(gift.To == who && gift.What == amount))
                {
                    share = Math.Max(share, gift.OfUse / gift.Arrives);
                }
            }
        }
        _taken[item] = taken + (offered * share);
        return given;
    }

    private double GivenIn(List<ItemGift> gifts, EntityId who) =>
        gifts.Where(gift => gift.To == who && gift.What == amount && gift.Arrives > 0).Sum(static gift => gift.Arrives);
}
