// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Content.Formulas;

namespace Ore.Simulation.Combat;

/// <summary>One of several ways to strike with a weapon, such as from above, with times of its own. One is drawn for each use of an ability that strikes with the weapon.</summary>
/// <param name="Id">Its name, by which whoever shows the use finds the clip.</param>
public sealed record WeaponSwing(DefinitionId Id)
{
    /// <summary>How likely it is beside the others.</summary>
    public double Weight { get; init; } = 1;

    /// <summary>What the times of the ability read in place of the <see cref="WeaponNumbers.Numbers"/> of the same name. All else reads those of the weapon.</summary>
    public OrderedDictionary<string, Formula> Numbers { get; init; } = [];

    /// <summary>The most blows of one swing.</summary>
    public const int MostBlows = HarmList<HarmRange>.MostParts;

    /// <summary>Its blows in their order, or none for a single one at the effect. At each, the strikes in hand of the ability happen that have no harm of their own.</summary>
    public IReadOnlyList<SwingBlow> Blows { get; init; } = [];

    /// <summary>Its formulas with the members that hold them, such as <c>.numbers.raise</c>.</summary>
    public IEnumerable<(string Member, Formula Formula)> Formulas =>
        Numbers.Select(static number => (Member: $".numbers.{number.Key}", Formula: number.Value))
            .Concat(Blows.Index().Where(static blow => blow.Item.After is not null).Select(static blow => (Member: $".blows[{blow.Index}].after", Formula: blow.Item.After!)));
}

/// <summary>One blow of a <see cref="WeaponSwing"/>.</summary>
public sealed record SwingBlow
{
    /// <summary>How many seconds after the effect it comes, or null for the first, which comes with it. It reads whoever strikes, as the numbers of the swing do, once as the use begins.</summary>
    public Formula? After { get; init; }

    /// <summary>With which weapon, or null for what the strike of the ability says. Without such a weapon the blow is left out, and takes no time if the weapon was not there as the use began.</summary>
    public BlowWeapon? Weapon { get; init; }

    /// <summary>The share of the harm that it does, where 1 is all of it.</summary>
    public double Share { get; init; } = 1;
}

/// <summary>One of the weapons that strike.</summary>
public enum BlowWeapon
{
    /// <summary>The first, such as that in the main hand.</summary>
    First,

    /// <summary>The one after it.</summary>
    Second,
}
