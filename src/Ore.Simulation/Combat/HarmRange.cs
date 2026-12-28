// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;
using Ore.Content;

using Ore.Simulation.Actors;

namespace Ore.Simulation.Combat;

/// <summary>A part of some harm before it is drawn.</summary>
/// <param name="Kind">The game's kind of harm, such as fire.</param>
/// <param name="Least">The least that is drawn.</param>
/// <param name="Most">The most that is drawn. Below the least, it counts as that.</param>
/// <param name="Chance">The chance that the part is there at all, where 1 is always. It is drawn before the amount.</param>
[method: JsonConstructor]
public readonly record struct HarmRange(DefinitionId Kind, double Least, double Most, double Chance = 1) : INamesHarmKind
{
    IEnumerable<(string Member, DefinitionId Kind)> INamesHarmKind.Named => [(".kind", Kind)];

    internal bool IsAlwaysThere => Chance >= 1;

    /// <summary>Neither bound is below 0, nor the most below the least.</summary>
    internal HarmRange Raised()
    {
        double least = Math.Max(0, Least);
        return this with { Least = least, Most = Math.Max(least, Most) };
    }

    /// <summary>Draws whether the part is there, and then an amount between both bounds, each as likely as the other.</summary>
    /// <returns>Whether it is there.</returns>
    public bool TryDraw(RandomNumbers random, out double amount)
    {
        ArgumentNullException.ThrowIfNull(random);
        if (!IsAlwaysThere && !random.Chance(Chance))
        {
            amount = 0;
            return false;
        }
        amount = Least < Most ? Least + (random.NextDouble() * (Most - Least)) : Least;
        return true;
    }
}
