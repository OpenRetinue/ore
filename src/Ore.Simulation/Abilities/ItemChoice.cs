// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Abilities;

/// <summary>One of the items among which <see cref="Abilities.FindSupply"/> chooses the one that is used next.</summary>
/// <param name="Item">The item, or a pile.</param>
/// <param name="User">Who would use it.</param>
/// <param name="IsOfUse">Whether it would do anything now, and not only give what nobody lacks.</param>
/// <param name="Gives">How much it gives one time, of all its amounts together, also beyond the maximum.</param>
/// <param name="Amounts">How many amounts it gives.</param>
/// <param name="Opened">What is left in the opened one.</param>
/// <param name="Capacity">What is in a full one, such as to use a small one before an opened large one.</param>
/// <param name="Count">How many the pile has.</param>
/// <param name="IsOwn">Whether the user has it, and not another of their group.</param>
public readonly record struct ItemChoice(EntityId Item, EntityId User, bool IsOfUse, double Gives, int Amounts, double Opened, double Capacity, int Count, bool IsOwn)
{
    /// <summary>The order without <see cref="AbilityOptions.CompareItems"/>: what is of use now, what gives one amount before what gives several, the one that gives the least,
    /// their own, the one with the least left in it, the smallest pile. What gives no amount comes last.</summary>
    /// <returns>Below 0 if the first is used before the second.</returns>
    public static int Compare(ItemChoice first, ItemChoice second)
    {
        int order = second.IsOfUse.CompareTo(first.IsOfUse);
        order = order != 0 ? order : AmountsOf(first).CompareTo(AmountsOf(second));
        order = order != 0 ? order : first.Gives.CompareTo(second.Gives);
        order = order != 0 ? order : second.IsOwn.CompareTo(first.IsOwn);
        order = order != 0 ? order : first.Opened.CompareTo(second.Opened);
        return order != 0 ? order : first.Count.CompareTo(second.Count);
    }

    private static int AmountsOf(ItemChoice choice) => choice.Amounts == 0 ? int.MaxValue : choice.Amounts;
}
