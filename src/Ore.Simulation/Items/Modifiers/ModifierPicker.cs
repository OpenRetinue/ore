// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Items.Modifiers;

/// <summary>Picks the modifiers of an item one at a time, by their weights, among those that fit it, its level and rarity, that
/// have room in their slot, and whose family neither meets nor is kept away by those it has.
/// If the request fills a slot first, the other slot counts only when nothing fits the first.</summary>
internal sealed class ModifierPicker<TGift>(ModifierCatalog<TGift> catalog)
{
    private readonly ModifierCatalog<TGift> _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
    private readonly List<ItemModifier<TGift>> _candidates = [];

    /// <summary>Adds up to the count of <paramref name="request"/> to <paramref name="picked"/>, which may already hold fixed
    /// ones that count for slots and families. Returns how many it added: fewer when nothing else fits.</summary>
    public int Pick(in ModifierRequest request, RandomNumbers random, List<PickedModifier> picked)
    {
        ArgumentNullException.ThrowIfNull(random);
        ArgumentNullException.ThrowIfNull(picked);
        ArgumentNullException.ThrowIfNull(request.Marks);
        int added = 0;
        while (added < request.Count && Choose(request, picked, random) is { } chosen)
        {
            picked.Add(new PickedModifier(chosen.Id, chosen.Roll(random)));
            added++;
        }
        return added;
    }

    private ItemModifier<TGift>? Choose(in ModifierRequest request, List<PickedModifier> picked, RandomNumbers random)
    {
        _candidates.Clear();
        using RentedList<double> weights = new();
        bool onlyFirst = false;
        foreach (ItemModifier<TGift> modifier in _catalog.All)
        {
            bool isFirst = modifier.Slot == request.FillsFirst;
            if (modifier.Weight > 0 && (isFirst || !onlyFirst) && Fits(modifier, request, picked))
            {
                if (isFirst && !onlyFirst)
                {
                    onlyFirst = true;
                    _candidates.Clear();
                    weights.List.Clear();
                }
                _candidates.Add(modifier);
                weights.List.Add(modifier.Weight);
            }
        }
        return random.ChooseByWeight(weights.List) is >= 0 and int chosen ? _candidates[chosen] : null;
    }

    private bool Fits(ItemModifier<TGift> modifier, in ModifierRequest request, List<PickedModifier> picked)
    {
        if (!modifier.Levels.Contains(request.ItemLevel) || !modifier.FitsMarks(request.Marks)
            || (modifier.Rarities.Count > 0 && !modifier.Rarities.Contains(request.Rarity)))
        {
            return false;
        }
        int inSlot = 0;
        foreach (PickedModifier one in picked)
        {
            if (one.Modifier == modifier.Id)
            {
                return false;
            }
            if (!_catalog.TryGet(one.Modifier, out ItemModifier<TGift>? held))
            {
                continue;
            }
            if (held.Slot == modifier.Slot)
            {
                inSlot++;
            }
            if (held.IsKeptFrom(modifier))
            {
                return false;
            }
        }
        return inSlot < (modifier.Slot == ModifierSlot.Prefix ? request.MostPrefixes : request.MostSuffixes);
    }
}
