// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Characters.Equipment;
using Ore.Content.Formulas;
using Ore.Navigation;
using Ore.Simulation.Facts;
using Ore.Simulation.Items;
using Ore.Simulation.Items.Modifiers;
using Ore.Simulation.Loot;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Definitions;

/// <summary>An item to make, or a pile of so many.</summary>
internal readonly record struct DrawnItem(EntityDefinition What, int Amount, SlotSet Slots, MadeItem? Made)
{
    /// <summary>As <see cref="LootDrop{TItem}.IsEndless"/>.</summary>
    public bool IsEndless { get; init; }
}

/// <summary>Draws from tables what an entity gets or leaves, and makes the items.</summary>
internal sealed class DrawnItems(EntityDefinitions definitions)
{
    private readonly EntityDefinitions _definitions = definitions;

    /// <summary>Adds what is drawn from a table.</summary>
    public void Draw(LootTable<EntityDefinition> table, IFormulaScope scope, RuleContext rule, List<DrawnItem> items)
    {
        FoundOnce.Limit limit = _definitions.Found.Begin(rule.World);
        Draw(table, scope, rule.Random, limit, items);
        _definitions.Found.Keep(rule, limit);
    }

    /// <summary>Adds what is drawn from a table, without a world.</summary>
    public void Draw(LootTable<EntityDefinition> table, IFormulaScope scope, RandomNumbers random, FoundOnce.Limit limit, List<DrawnItem> items)
    {
        List<LootDrop<EntityDefinition>> drops = [];
        table.Draw(scope, random, drops, limit);
        double? luck = null;
        foreach (LootDrop<EntityDefinition> drop in drops)
        {
            int first = items.Count;
            AddDrop(drop);
            for (int index = first; index < items.Count && drop.IsEndless; index++)
            {
                items[index] = items[index] with { IsEndless = !limit.IsOnce(drop.Item, _definitions.Modifiers?.FindRarity(items[index].Made?.Rarity ?? default)) };
            }
        }

        void AddDrop(in LootDrop<EntityDefinition> drop)
        {
            if ((drop.Level is not null || drop.Item.Made is not null) && _definitions.Modifiers is { } modifiers)
            {
                // Each was rolled for itself, so none is like another.
                luck ??= modifiers.GetLuck(scope);
                for (int one = 0; one < drop.Amount && modifiers.Roll(drop, random, luck.Value, drop.IsNoted ? null : limit.IsGone) is { } made; one++)
                {
                    limit.Note(drop.Item, modifiers.FindRarity(made.Rarity));
                    items.Add(new(drop.Item, 1, default, made));
                }
                return;
            }
            if (limit.IsOnce(drop.Item, null))
            {
                if (drop.IsNoted || !limit.IsGone(drop.Item, null))
                {
                    limit.Note(drop.Item, null);
                    items.Add(new(drop.Item, 1, default, null));
                }
                return;
            }
            if (drop.Piles is { } piles)
            {
                AddPiles(items, drop.Item, drop.Amount, piles);
                return;
            }
            Add(items, drop.Item, drop.Amount, default);
        }
    }

    // As even as whole numbers allow, and more piles than were drawn if they would be too large.
    private static void AddPiles(List<DrawnItem> items, EntityDefinition what, int amount, int piles)
    {
        int count = Math.Clamp(piles, ((amount - 1) / what.Stack) + 1, amount);
        (int each, int over) = Math.DivRem(amount, count);
        for (int index = 0; index < count; index++)
        {
            items.Add(new(what, index < over ? each + 1 : each, default, null));
        }
    }

    /// <summary>Adds so many of an item, in piles no larger than its <see cref="EntityDefinition.Stack"/>.</summary>
    public static void Add(List<DrawnItem> items, EntityDefinition what, int amount, SlotSet slots)
    {
        for (int left = amount; left > 0; left -= what.Stack)
        {
            items.Add(new(what, Math.Min(left, what.Stack), slots, null));
        }
    }

    /// <summary>What the tables read that somebody drops: whoever drops it without a role, and whoever it is for as the <see cref="Drop.Killer"/>.</summary>
    /// <param name="world">Reads the state.</param>
    /// <param name="owner">Who or what drops it.</param>
    /// <param name="by">Who it is for, or the default for nobody.</param>
    public FactScope ScopeOf(WorldView world, EntityId owner, EntityId by) =>
        new(_definitions.Names, world, (FactNames.Owner, owner), (Drop.Killer, by)) { MayLack = Drop.Killer };

    public static bool CanLieAt(WorldView world, EntityId owner) => world.TryGetPlace(owner, out _) || world.IsVolume(owner);

    /// <summary>Lays items around the owner of a rule, where whoever they are for can get to, and tells of them.</summary>
    public void Lay(RuleContext rule, List<DrawnItem> items, EntityId by, TellLootOperation tell)
    {
        if (items.Count == 0)
        {
            return;
        }
        (NavigationPlace Place, float Facing)[] places = LootScatter.FindFreePlaces(rule, by, items.Count);
        EntityId[] laid = new EntityId[items.Count];
        for (int index = 0; index < items.Count; index++)
        {
            laid[index] = rule.Create(Transience.Pass(rule.World, rule.Owner, Make(items[index].What, items[index].Made)) with { Item = new NewItem(places[index].Place) { Facing = places[index].Facing, Count = items[index].Amount } }, Lasts.ByItself);
        }
        rule.Request(tell, new LootDropped(rule.Owner, by, laid));
    }

    public NewEntity Make(EntityDefinition what, MadeItem? made) =>
        made is null ? _definitions.Make(what) : _definitions.Modifiers!.Make(_definitions, what, made);
}
