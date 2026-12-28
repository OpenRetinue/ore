// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Content.Formulas;
using Ore.Simulation.Amounts;
using Ore.Simulation.Definitions;
using Ore.Simulation.Facts;
using Ore.Simulation.Items;
using Ore.Simulation.Items.Modifiers;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Trade;

/// <summary>What items are worth, and what they cost in a store. Nothing is kept, so a price is as good as the moment in which it is asked.</summary>
public sealed partial class Stores
{
    private static readonly ItemPriceValue Price = new();
    private static readonly Dictionary<string, Amount> NoAmounts = [];

    private readonly FactNames _names;
    private readonly EntityDefinitions _entities;
    private readonly Func<GameAmounts?> _getAmounts;
    private readonly DrawnItems _items;
    private readonly ListKind<DefinitionId> _drawn;
    private readonly StateKind<DrawnFor> _group;
    private readonly ListKind<TradedPart> _traded;

    internal Stores(FactNames names, EntityDefinitions entities, Func<GameAmounts?> getAmounts, ListKind<DefinitionId> drawn, StateKind<DrawnFor> group, ListKind<TradedPart> traded) =>
        (_names, _entities, _getAmounts, _items, _drawn, _group, _traded) = (names, entities, getAmounts, new(entities), drawn, group, traded);

    private IReadOnlyDictionary<string, Amount> Amounts => _getAmounts()?.ByName ?? NoAmounts;

    /// <summary>What one of an item is worth, by <see cref="EntityDefinition.Value"/>, or 0 for one without a value. What it holds does not count. A formula
    /// that gives no number, such as after a division by 0, gives <see cref="double.NaN"/>.</summary>
    /// <param name="world">Reads the state.</param>
    /// <param name="item">The item.</param>
    /// <param name="amount">The id of an amount in a game whose items have a value for each, or null in one whose items have a single one.</param>
    public double GetValue(WorldView world, EntityId item, string? amount = null)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (!_entities.TryGet(world, item, out EntityDefinition? definition) || definition.Value is not { } value
            || (amount is null ? value.Number : value.In.GetValueOrDefault(amount)) is not { } formula)
        {
            return 0;
        }
        FactScope scope = FactScope.Rent(_names, world, (FactNames.Owner, item));
        try
        {
            float number = formula.Evaluate(scope);
            return float.IsFinite(number) ? Math.Max(0, number) : double.NaN;
        }
        finally
        {
            scope.Return();
        }
    }

    /// <summary>Finds what so many of an item cost together. Each part is a whole number, rounded once, in favour of the store. So nobody gains by buying in one piece and
    /// selling in many.</summary>
    /// <param name="world">Reads the state.</param>
    /// <param name="store">Who trades.</param>
    /// <param name="visitor">Who comes to them.</param>
    /// <param name="item">The item, wherever it is.</param>
    /// <param name="side">Who sells.</param>
    /// <param name="price">Gets the parts in place of what it has, in the order of the content. A part of 0 is left out, so a gift has none.</param>
    /// <param name="count">How many of a pile.</param>
    /// <returns>Whether there is a price: false if this is no store, or none that trades now or sells or buys anything, or if a formula gives no number, such as after a division by
    /// 0.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The count is below 1.</exception>
    public bool TryGetPrice(WorldView world, EntityId store, EntityId visitor, EntityId item, TradeSide side, List<PricePart> price, int count = 1)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(price);
        ArgumentOutOfRangeException.ThrowIfLessThan(count, 1);
        price.Clear();
        if (world.FindParameters<Store>(store, alsoIdle: false) is not { } trades || (side == TradeSide.StoreSells ? trades.Price : trades.Pays) is not { Count: > 0 } formulas)
        {
            return false;
        }
        if (!TryAddPrice(world, formulas, new(item, count, store, visitor, side, default!, 0), price))
        {
            price.Clear();
            return false;
        }
        Round(price, side);
        return true;
    }

    /// <summary>Finds what so many of an item cost together, or why they are not traded, such as for a tooltip. Whether the visitor can pay is not asked.</summary>
    /// <param name="world">Reads the state.</param>
    /// <param name="store">Who trades.</param>
    /// <param name="visitor">Who comes to them.</param>
    /// <param name="item">The item. Only what the store has is for sale.</param>
    /// <param name="side">Who sells.</param>
    /// <param name="price">Gets the parts as in <see cref="TryGetPrice"/>, and none if it is not traded.</param>
    /// <param name="count">How many of a pile.</param>
    /// <returns>Null, or the refusal that a trade of it would get, such as <see cref="ItemRefusals.NotWanted"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The count is below 1.</exception>
    public Refusal? AskPrice(WorldView world, EntityId store, EntityId visitor, EntityId item, TradeSide side, List<PricePart> price, int count = 1)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(price);
        ArgumentOutOfRangeException.ThrowIfLessThan(count, 1);
        price.Clear();
        EntityId from = world.TryGetHolder(item, out EntityId holder) ? holder : default;
        if (world.FindParameters<Store>(store, alsoIdle: false) is not { } trades)
        {
            return NotTraded(item, side);
        }
        if (AddTraded(world, trades, from, new(item, count, store, visitor, side, default!, 0), price) is { } refusal)
        {
            price.Clear();
            return refusal;
        }
        Round(price, side);
        return null;
    }

    private static Refusal NotTraded(EntityId item, TradeSide side) => side == TradeSide.StoreSells
        ? Refusal.With("it is not for sale", kind: ItemRefusals.NotForSale, about: item)
        : Refusal.With("the store does not want it", kind: ItemRefusals.NotWanted, about: item);

    private Refusal? AddTraded(WorldView world, Store trades, EntityId from, in ItemPrice asked, List<PricePart> price)
    {
        if (HoldsLoose(world, asked.Item))
        {
            return Refusal.With("it is not empty", kind: ItemRefusals.HoldsOthers, about: asked.Item);
        }
        bool isTraded = asked.Side == TradeSide.StoreSells
            ? IsForSale(world, trades, asked.Store, from, asked.Item) && TryAddPrice(world, trades.Price, asked, price)
            : IsWanted(world, trades, asked.Store, asked.Item) && TryAddPrice(world, trades.Pays, asked, price);
        return isTraded ? null : NotTraded(asked.Item, asked.Side);
    }

    /// <summary>Says what is paid for the items that a move brings to a store or takes from it, all of them together.</summary>
    internal Refusal? AskPayment(WorldView world, EntityId store, Store trades, in MoveItems request, List<Payment> payments)
    {
        using RentedList<PricePart> bought = new();
        using RentedList<PricePart> sold = new();
        EntityId visitor = request.By;
        for (int index = 0; index < request.Moves.Count; index++)
        {
            ItemMove move = request.Moves[index];
            (EntityId from, EntityId to) = (FindOuter(world, move.From), FindOuter(world, move.To));
            if ((from == store) == (to == store))
            {
                continue;
            }
            TradeSide side = from == store ? TradeSide.StoreSells : TradeSide.VisitorSells;
            EntityId other = from == store ? to : from;
            visitor = visitor == default ? other : visitor;
            if (visitor == default || visitor == store)
            {
                return Refusal.Mistake("nobody trades with the store");
            }
            ItemPrice asked = new(move.Item, move.Count ?? world.GetCount(move.Item), store, visitor, side, default!, 0);
            if (AddTraded(world, trades, move.From, asked, side == TradeSide.StoreSells ? bought.List : sold.List) is { } refusal)
            {
                return refusal;
            }
        }
        return Pay(world, visitor, TradeSide.StoreSells, bought.List, payments) ?? Pay(world, visitor, TradeSide.VisitorSells, sold.List, payments);
    }

    private static Refusal? Pay(WorldView world, EntityId visitor, TradeSide side, List<PricePart> price, List<Payment> payments)
    {
        Round(price, side);
        for (int index = 0; index < price.Count; index++)
        {
            (Amount amount, double by) = price[index];
            EntityId purse = world.FindWhoHas(visitor, amount);
            if (purse == default)
            {
                return Refusal.Mistake("they have no '{Subject}'", visitor, amount);
            }
            payments.Add(side == TradeSide.StoreSells ? new(purse, default, amount, by) : new(default, purse, amount, by) { PaysWhatFits = true });
        }
        return null;
    }

    // Nothing that lies in a bag of the store, and nothing that is its own.
    private bool IsForSale(WorldView world, Store trades, EntityId store, EntityId from, EntityId item) =>
        from == store && world.GetSlots(item).IsEmpty && (trades.Stock.Count == 0 || FindGroup(world, store, item) is not null);

    private bool IsWanted(WorldView world, Store trades, EntityId store, EntityId item) => trades.Stock.Count == 0 || FindGroup(world, store, item) is not null;

    // What is set into it goes with it, and has a price.
    private static bool HoldsLoose(WorldView world, EntityId item)
    {
        using RentedList<EntityId> held = new();
        world.FindHeld(item, held.List);
        foreach (EntityId one in held.List)
        {
            if (world.GetSlots(one).IsEmpty || HoldsLoose(world, one))
            {
                return true;
            }
        }
        return false;
    }

    private static EntityId FindOuter(WorldView world, EntityId holder)
    {
        while (world.IsItem(holder) && world.TryGetHolder(holder, out EntityId outer))
        {
            holder = outer;
        }
        return holder;
    }

    /// <summary>Adds what an item costs, not rounded and with all that is set into it, to what is there of each amount.</summary>
    /// <returns>False if the item has no price, whatever is set into it, or if one of them has none that is a number.</returns>
    private bool TryAddPrice(WorldView world, OrderedDictionary<string, Formula> formulas, in ItemPrice asked, List<PricePart> price) =>
        AddPrice(world, formulas, asked, price) > 0 && TryAddPiecesIn(world, formulas, asked, price);

    private bool TryAddPiecesIn(WorldView world, OrderedDictionary<string, Formula> formulas, in ItemPrice asked, List<PricePart> price)
    {
        using RentedList<EntityId> held = new();
        world.FindHeld(asked.Item, held.List);
        foreach (EntityId piece in held.List)
        {
            if (world.GetSlots(piece).IsEmpty)
            {
                continue;
            }
            ItemPrice ofPiece = asked with { Item = piece, Count = world.GetCount(piece) };
            if (!double.IsFinite(AddPrice(world, formulas, ofPiece, price)) || !TryAddPiecesIn(world, formulas, ofPiece, price))
            {
                return false;
            }
        }
        return true;
    }

    /// <returns>What the formulas come to by themselves. At 0 there is no price and nothing is added, and without a number it is not a number.</returns>
    private double AddPrice(WorldView world, OrderedDictionary<string, Formula> formulas, in ItemPrice asked, List<PricePart> price)
    {
        using RentedList<double> own = new();
        double sum = 0;
        FactScope scope = FactScope.Rent(_names, world, (StoreRule.Item, asked.Item), (StoreRule.OfStore, asked.Store), (StoreRule.Visitor, asked.Visitor));
        try
        {
            for (int index = 0; index < formulas.Count; index++)
            {
                double one = formulas.GetAt(index).Value.Evaluate(scope);
                own.List.Add(double.IsFinite(one) ? Math.Max(0, one) : double.NaN);
                sum += own.List[index];
            }
        }
        finally
        {
            scope.Return();
        }
        for (int index = 0; index < formulas.Count && sum > 0; index++)
        {
            Amount amount = Amounts[formulas.GetAt(index).Key];
            double one = world.Get(Price, asked with { Amount = amount, Base = own.List[index] });
            if (!double.IsFinite(one))
            {
                return double.NaN;
            }
            Add(price, amount, Math.Max(0, one) * asked.Count);
        }
        return sum;
    }

    private static void Add(List<PricePart> price, Amount amount, double by)
    {
        for (int index = 0; index < price.Count; index++)
        {
            if (price[index].Amount == amount)
            {
                price[index] = new(amount, price[index].By + by);
                return;
            }
        }
        price.Add(new(amount, by));
    }

    private static void Round(List<PricePart> price, TradeSide side)
    {
        int kept = 0;
        for (int index = 0; index < price.Count; index++)
        {
            (Amount amount, double by) = price[index];
            double whole = side == TradeSide.StoreSells ? WholeNumber.Ceiling(by) : WholeNumber.Floor(by);
            if (whole > 0)
            {
                price[kept++] = new(amount, whole);
            }
        }
        price.RemoveRange(kept, price.Count - kept);
    }

    /// <summary>What was paid for one of an item in its last trade, by whoever has bought it, or 0. A formula reads it as <c>item.traded_for</c>, or for one of several amounts as
    /// <c>item.traded_for_in(gold)</c>.</summary>
    /// <param name="world">Reads the state.</param>
    /// <param name="item">The item, or what is set into it.</param>
    /// <param name="amount">The id of an amount, or null for the first that was paid.</param>
    public double GetTradedFor(WorldView world, EntityId item, string? amount = null)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (!world.IsItem(item))
        {
            return 0;
        }
        using RentedList<TradedPart> paid = new();
        world.GetList(item, _traded, paid.List);
        foreach (TradedPart part in paid.List)
        {
            if (amount is null || part.Amount == amount)
            {
                return part.By;
            }
        }
        return 0;
    }

    /// <summary>Shares out what was paid in one trade among all that a store has bought in it, and among all that it has sold, each with what is set into it.</summary>
    internal List<RememberTrade> ShareOut(WorldView world, Store trades, in ItemsTraded traded)
    {
        List<RememberTrade> remembered = [];
        foreach (TradeSide side in (ReadOnlySpan<TradeSide>)[TradeSide.VisitorSells, TradeSide.StoreSells])
        {
            bool sells = side == TradeSide.StoreSells;
            // Several can have gone into one pile.
            OrderedDictionary<EntityId, (int Count, List<PricePart> Own)> each = [];
            foreach (ItemMoved moved in traded.Moved)
            {
                if ((sells ? moved.From : moved.To) == traded.With && moved.From != moved.To && world.IsItem(moved.Became))
                {
                    EntityId visitor = traded.By != default ? traded.By : FindOuter(world, sells ? moved.To : moved.From);
                    AddOwn(moved.Became, new(moved.Item, moved.Count, traded.With, visitor, side, default!, 0));
                }
            }
            Dictionary<Amount, double> shares = [];
            foreach (Amount amount in each.Values.SelectMany(static one => one.Own).Select(static part => part.Amount).Distinct())
            {
                double paid = traded.Paid.Where(one => (sells ? one.To : one.From) == default && one.Amount == amount).Sum(static one => one.By + one.Left);
                shares[amount] = paid / each.Values.SelectMany(static one => one.Own).Where(part => part.Amount == amount).Sum(static part => part.By);
            }
            remembered.AddRange(each.Select(one => new RememberTrade(one.Key, one.Value.Count,
                [.. one.Value.Own.Select(part => new TradedPart(NameOf(part.Amount), part.By * shares[part.Amount] / one.Value.Count)).Where(static part => part.By > 0 && double.IsFinite(part.By))])));

            // The price is that of the item as it was, also if it is in another pile now.
            void AddOwn(EntityId became, in ItemPrice asked)
            {
                (int count, List<PricePart> own) = each.TryGetValue(became, out (int, List<PricePart>) present) ? present : (0, []);
                AddPrice(world, sells ? trades.Price : trades.Pays, asked, own);
                each[became] = (count + asked.Count, own);
                List<EntityId> held = [];
                world.FindHeld(asked.Item, held);
                foreach (EntityId piece in held)
                {
                    if (!world.GetSlots(piece).IsEmpty)
                    {
                        AddOwn(piece, asked with { Item = piece, Count = world.GetCount(piece) });
                    }
                }
            }
        }
        return remembered;
    }

    private string NameOf(Amount amount) => Amounts.First(one => one.Value == amount).Key;

    internal static int GetLevel(WorldView world, EntityId item) => ItemModifiers.TryGetMade(world, item, out MadeItem? made) ? made.Level : 0;

    internal int GetRank(WorldView world, EntityId item) =>
        ItemModifiers.TryGetMade(world, item, out MadeItem? made) && _entities.Modifiers?.FindRarity(made.Rarity) is { } rarity ? rarity.Rank : 0;
}
