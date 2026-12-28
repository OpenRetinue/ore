// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Definitions;
using Ore.Simulation.Facts;
using Ore.Simulation.Items;
using Ore.Simulation.Items.Modifiers;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Trade;

/// <content>The groups of goods, and what is drawn for them.</content>
public sealed partial class Stores
{
    /// <summary>Whether a group has its goods, or has no table. Otherwise <see cref="DrawStock"/> fills it.</summary>
    public bool IsDrawn(WorldView world, EntityId store, DefinitionId group)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (world.FindParameters<Store>(store)?.Stock.GetValueOrDefault(group) is not { Table: not null })
        {
            return true;
        }
        using RentedList<DefinitionId> drawn = new();
        world.GetList(store, _drawn, drawn.List);
        return drawn.List.Contains(group);
    }

    /// <summary>The group of a store to which an item belongs, or to which it would if the store got it, or null for none. What is drawn for a group stays in it until it leaves
    /// the store. What the store wears belongs to none.</summary>
    public DefinitionId? FindGroup(WorldView world, EntityId store, EntityId item)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (world.FindParameters<Store>(store) is not { } trades)
        {
            return null;
        }
        if (world.TryGetHolder(item, out EntityId holder) && holder == store)
        {
            if (!world.GetSlots(item).IsEmpty)
            {
                return null;
            }
            if (world.TryGet(item, _group, out DrawnFor drawn) && HasGroup(trades, drawn.Group))
            {
                return drawn.Group;
            }
        }
        DefinitionId? rest = null;
        for (int index = 0; index < trades.Stock.Count; index++)
        {
            (DefinitionId id, StoreGroup group) = trades.Stock.GetAt(index);
            for (int taken = 0; taken < group.Takes.Count; taken++)
            {
                if (_entities.IsOrHasMark(world, item, group.Takes[taken].Id))
                {
                    return id;
                }
            }
            rest ??= group.TakesRest ? id : null;
        }
        return rest;
    }

    // ContainsKey boxes the key until it is optimized, which takes long for what is seldom asked.
    private static bool HasGroup(Store trades, DefinitionId group)
    {
        for (int index = 0; index < trades.Stock.Count; index++)
        {
            if (trades.Stock.GetAt(index).Key == group)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Finds what a store has in a group, the one that was made first before the others.</summary>
    /// <param name="world">Reads the state.</param>
    /// <param name="store">The store.</param>
    /// <param name="group">The group. One that is not drawn yet has only what the store got otherwise.</param>
    /// <param name="goods">Gets the items in place of what it has.</param>
    public void GetGoods(WorldView world, EntityId store, DefinitionId group, List<EntityId> goods)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(goods);
        world.FindHeld(store, goods);
        int kept = 0;
        for (int index = 0; index < goods.Count; index++)
        {
            if (FindGroup(world, store, goods[index]) == group)
            {
                goods[kept++] = goods[index];
            }
        }
        goods.RemoveRange(kept, goods.Count - kept);
    }

    /// <summary>Whether a store never runs out of an item that it has. Whoever buys it gets this one, and the store has a new one then.</summary>
    public bool IsEndless(WorldView world, EntityId item)
    {
        ArgumentNullException.ThrowIfNull(world);
        return world.TryGet(item, _group, out DrawnFor drawn) && drawn.IsEndless;
    }

    internal static StoreGroup? FindGroup(WorldView world, EntityId store, DefinitionId group) => world.FindParameters<Store>(store)?.Stock.GetValueOrDefault(group);

    /// <summary>Draws the goods of a group.</summary>
    internal List<DrawnItem> Draw(RuleContext rule, DefinitionId group, EntityId visitor)
    {
        List<DrawnItem> items = [];
        if (FindGroup(rule.World, rule.Owner, group)?.Table is { } table)
        {
            FactScope scope = new(_names, rule.World, (FactNames.Owner, rule.Owner), (StoreRule.Visitor, visitor)) { MayLack = StoreRule.Visitor };
            _items.Draw(table.Definition, scope, rule, items);
        }
        return items;
    }

    internal NewEntity MakeGood(in DrawnItem item, EntityId store, DefinitionId group)
    {
        NewEntity made = _items.Make(item.What, item.Made);
        return made with { Item = new NewItem(store) { Count = item.Amount }, States = [.. made.States, _group.WithValue(new(group, item.IsEndless))] };
    }

    /// <summary>What a store still has of what was drawn for a group.</summary>
    internal List<EntityId> FindDrawn(WorldView world, EntityId store, DefinitionId group)
    {
        List<EntityId> held = [];
        world.FindHeld(store, held);
        held.RemoveAll(item => !world.TryGet(item, _group, out DrawnFor drawn) || drawn.Group != group);
        return held;
    }

    /// <summary>What a store has to get so that it has all that never runs out. It fills the piles that are there first.</summary>
    internal List<NewEntity> FindMissing(WorldView world, EntityId store, KeptStock kept)
    {
        List<NewEntity> missing = [];
        List<EntityId> held = FindDrawn(world, store, kept.Group);
        foreach (IGrouping<(DefinitionId What, MadeItem? Made), EndlessGood> alike in kept.Endless.GroupBy(static good => (good.What, good.Made)))
        {
            if (_entities.FindFormer(alike.Key.What) is not { } what)
            {
                continue;
            }
            MadeItem? made = alike.Key.Made is { } saved && _entities.Modifiers is { } modifiers ? modifiers.WithCurrentIds(saved) : alike.Key.Made;
            int present = held.Where(item => IsEndless(world, item) && _entities.TryGet(world, item, out EntityDefinition? kind) && kind.Id == what.Id
                && Equals(world.FindParameters<MadeItem>(item), made)).Sum(world.GetCount);
            for (int left = alike.Sum(static good => good.Count) - present; left > 0; left -= what.Stack)
            {
                NewEntity good = MakeGood(new(what, Math.Min(left, what.Stack), default, made) { IsEndless = true }, store, kept.Group);
                missing.Add(good with { Item = good.Item!.Value with { Joins = true } });
            }
        }
        return missing;
    }
}
