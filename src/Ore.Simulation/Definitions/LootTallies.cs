// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;

namespace Ore.Simulation.Definitions;

/// <summary>Counts in how many rolls each of several things came, and how many of it.</summary>
internal sealed class AmountTally
{
    private readonly Dictionary<DefinitionId, long> _ofRoll = [];
    private readonly Dictionary<DefinitionId, (long Rolls, long Sum, long Least, long Most)> _all = [];

    public void Add(DefinitionId what, int amount) => _ofRoll[what] = _ofRoll.GetValueOrDefault(what) + amount;

    public void EndRoll()
    {
        foreach ((DefinitionId what, long amount) in _ofRoll)
        {
            (long rolls, long sum, long least, long most) = _all.GetValueOrDefault(what, (0, 0, long.MaxValue, 0));
            _all[what] = (rolls + 1, sum + amount, Math.Min(least, amount), Math.Max(most, amount));
        }
        _ofRoll.Clear();
    }

    /// <summary>What came, the most frequent first.</summary>
    public OrderedDictionary<DefinitionId, LootFound> Find(int rolls) =>
        new(_all.OrderByDescending(static one => one.Value.Rolls).ThenBy(static one => one.Key.Value, StringComparer.OrdinalIgnoreCase).Select(one => KeyValuePair.Create(
            one.Key, new LootFound(ShareOf(one.Value.Rolls, rolls), one.Value.Sum / (double)one.Value.Rolls, one.Value.Least, one.Value.Most))));

    public static LootShare ShareOf(long count, int rolls)
    {
        double share = count / (double)rolls;
        return new(count, rolls, Math.Sqrt(share * (1 - share) / rolls));
    }
}

/// <summary>Counts how the items are divided into kinds, such as rarities.</summary>
internal sealed class ShareTally<TKind>
    where TKind : struct
{
    private readonly Dictionary<TKind, long> _ofRoll = [];
    private readonly Dictionary<TKind, (long Count, double Squares, double Products)> _all = [];
    private long _itemsOfRoll;
    private long _items;
    private double _squares;

    public void Add(TKind kind)
    {
        _ofRoll[kind] = _ofRoll.GetValueOrDefault(kind) + 1;
        _itemsOfRoll++;
    }

    public void EndRoll()
    {
        foreach ((TKind kind, long count) in _ofRoll)
        {
            (long all, double squares, double products) = _all.GetValueOrDefault(kind);
            _all[kind] = (all + count, squares + ((double)count * count), products + ((double)count * _itemsOfRoll));
        }
        _items += _itemsOfRoll;
        _squares += (double)_itemsOfRoll * _itemsOfRoll;
        _itemsOfRoll = 0;
        _ofRoll.Clear();
    }

    public OrderedDictionary<TKind, LootShare> Find(IComparer<TKind> order) =>
        new(_all.OrderBy(static one => one.Key, order).Select(one => KeyValuePair.Create(one.Key, ShareOf(one.Value.Count, one.Value.Squares, one.Value.Products))));

    // The items of one roll can be alike, so the error is that of a ratio of two sums over the rolls and not that of single items.
    private LootShare ShareOf(long count, double squares, double products)
    {
        double share = count / (double)_items;
        return new(count, _items, Math.Sqrt(Math.Max(squares - (2 * share * products) + (share * share * _squares), 0)) / _items);
    }
}
