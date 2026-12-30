// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;
using Ore.Simulation.Combat;

namespace Ore.Simulation.Abilities;

/// <summary>A blow of the swing that was drawn for a use, with its moment worked out.</summary>
/// <param name="Number">Which blow of the swing it is, from 1 on.</param>
/// <param name="After">How many seconds after the effect it comes.</param>
/// <param name="Weapon">With which weapon, or null for what the strike of the ability says.</param>
/// <param name="Share">The share of the harm that it does.</param>
[method: JsonConstructor]
public readonly record struct SwungBlow(int Number, float After, BlowWeapon? Weapon, double Share)
{
    /// <summary>How many steps after the effect it comes.</summary>
    internal long GetStep(int ticksPerSecond) => (long)Math.Round((double)After * ticksPerSecond, MidpointRounding.AwayFromZero);
}
