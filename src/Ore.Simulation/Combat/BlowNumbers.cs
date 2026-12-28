// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;
using Ore.Content;

using Ore.Simulation.Actors;

namespace Ore.Simulation.Combat;

/// <summary>The numbers of a blow. They can be state of a projectile, with what <see cref="Life.Release(WorldView, State.EntityId, State.EntityId, in BlowNumbers)"/> made of them.
/// </summary>
/// <param name="Parts">How much harm it does. Parts of one kind that are always there count as one.</param>
/// <param name="HitChance">The chance to hit, where 1 is always.</param>
/// <param name="CriticalChance">The chance to be critical when it hits.</param>
/// <param name="CriticalFactor">What a critical blow does, as a factor of what was drawn.</param>
/// <param name="CanBeCritical">Whether it can be critical at all, whatever rules contribute to its chance.</param>
[method: JsonConstructor]
public readonly record struct BlowNumbers(
    [property: JsonConverter(typeof(HarmRangesJsonConverter))] HarmList<HarmRange> Parts,
    double HitChance = 1,
    double CriticalChance = 0,
    double CriticalFactor = 2,
    bool CanBeCritical = true) : INamesHarmKind
{
    IEnumerable<(string Member, DefinitionId Kind)> INamesHarmKind.Named
    {
        get
        {
            List<(string, DefinitionId)> named = [];
            foreach (HarmRange part in Parts)
            {
                named.Add(($".parts[{named.Count}].kind", part.Kind));
            }
            return named;
        }
    }
}
