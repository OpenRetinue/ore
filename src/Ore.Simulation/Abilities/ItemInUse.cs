// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Facts;
using Ore.Simulation.Items;
using Ore.Simulation.State;

namespace Ore.Simulation.Abilities;

/// <summary>The item with which an ability is used, as it is before that is paid for, and how much of what it offers was of use. Formulas read it by the role
/// <see cref="RoleName"/>. All that a use does lands in one go, so this is never saved.</summary>
internal sealed class ItemInUse : ILentRole
{
    public const string RoleName = "item";

    // Formulas have single precision, so whoever lacks all that is on offer may get a little less than all of it.
    private const double AlmostAll = 1 - 1e-6;

    private double _share;
    private int _open;

    public EntityId Item { get; private set; }

    string ILentRole.Role => RoleName;

    EntityId ILentRole.Who => Item;

    /// <summary>Who holds it, which is the bag for one in a bag.</summary>
    public EntityId Holder { get; private set; }

    /// <summary>What is left in it or in all of its pile.</summary>
    public double Left { get; private set; }

    public int Count { get; private set; }

    /// <summary>What is on offer for this use.</summary>
    public double Offered { get; private set; }

    /// <summary>Whether what was of no use goes back, as with <see cref="ItemUse.Holds"/>.</summary>
    public bool IsByAmount { get; private set; }

    /// <summary>The largest share of the offer that any effect had a use for. An effect of which nobody has heard had a use for all.</summary>
    public double Share => _open > 0 || _share > AlmostAll ? 1 : _share;

    /// <summary>What an amount was just before something is given to it.</summary>
    public double Before { get; set; }

    /// <param name="world">The state.</param>
    /// <param name="item">The item.</param>
    /// <param name="use">What it does.</param>
    /// <param name="taken">What others will have taken of it by then.</param>
    public void Read(WorldView world, EntityId item, ItemUse use, double taken = 0)
    {
        (_share, _open) = (0, 0);
        Item = item;
        Holder = world.TryGetHolder(item, out EntityId holder) ? holder : default;
        Left = world.GetLeft(item) - taken;
        (Count, IsByAmount) = (taken > 0 ? CountOf(Left, use.Capacity) : world.GetCount(item), use.Holds is not null);
        if (Count == 0)
        {
            Left = 0;
        }
        double opened = Left - ((Count - 1) * use.Capacity);
        Offered = IsByAmount ? Math.Min(Left, opened + ((use.Most - 1) * use.Capacity)) : 1;
    }

    /// <summary>How many are left in a pile, the opened one too. What is less than a millionth of one is none.</summary>
    public static int CountOf(double left, double capacity) => (int)Math.Ceiling((left / capacity) - (1 - AlmostAll));

    public void UseAll() => _share = 1;

    /// <summary>Something was asked for that will say how much of it arrived.</summary>
    public void Await() => _open++;

    public void Hear(double arrived, double given)
    {
        _open--;
        _share = Math.Max(_share, given != 0 ? Math.Clamp(arrived / given, 0, 1) : 0);
    }
}
