// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Combat;
using Ore.Simulation.State;

namespace Ore.Simulation.Abilities;

/// <summary>What one <c>strike</c> or <c>harms</c> of an ability would do, from <see cref="Abilities.FindBlows"/>.</summary>
/// <param name="Weapon">The weapon whose numbers it has, or the default for harm of its own and for whoever strikes without one, such as a wolf.</param>
/// <param name="Numbers">What it does before it meets anybody, or null if that reads what only a use knows, such as the target or the harm that is answered. Of harm over time it is the
/// sum in one part.</param>
public readonly record struct AbilityBlow(EntityId Weapon, BlowNumbers? Numbers)
{
    /// <summary>By what it comes.</summary>
    public BlowPath By { get; init; }

    /// <summary>How often it comes to the same target at most, by one shot if it is that of a shot, or null if that is not known.</summary>
    public int? Times { get; init; } = 1;

    /// <summary>How likely it comes at all each time, by <c>when</c> and <c>chance</c> of it and of what it is in, or null if that is not known. The chance to hit is in
    /// <see cref="Numbers"/>.</summary>
    public double? Chance { get; init; } = 1;

    /// <summary>How many such blows one use makes in the mean, by the <see cref="WeaponSwing.Blows"/> of all swings and the weights of those. Without such blows it is 1.</summary>
    public double PerUse { get; init; } = 1;

    /// <summary>Which turn of a chain or which time of a delay it is, if something there reads <c>turn</c>, and otherwise 0.</summary>
    public int Turn { get; init; }

    /// <summary>The share of <see cref="Numbers"/> that is left at the edge of its area.</summary>
    public double AtEdge { get; init; } = 1;

    /// <summary>Whether it is harm over time, which cannot miss and is never critical.</summary>
    public bool IsOverTime { get; init; }

    /// <summary>For harm over time: in how many seconds all of it comes, or null if that is not known.</summary>
    public float? Seconds { get; init; }

    /// <summary>Whether it harms the user and not the target.</summary>
    public bool IsToUser { get; init; }
}

/// <summary>By what a blow of an ability comes. One of an area where a shot ends has both.</summary>
[Flags]
public enum BlowPath
{
    /// <summary>With the effect, at the target.</summary>
    None = 0,

    /// <summary>By a shot, once for each that strikes.</summary>
    Shot = 1,

    /// <summary>In an area, to each whom it reaches.</summary>
    Area = 2,

    /// <summary>In a chain, to whoever has a turn.</summary>
    Chain = 4,

    /// <summary>Later, by a <c>delayed</c>.</summary>
    Delay = 8,
}
