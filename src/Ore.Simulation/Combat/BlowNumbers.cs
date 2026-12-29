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

    /// <summary>The same with a share of the harm, where 1 is all of it.</summary>
    public BlowNumbers Scale(double share)
    {
        if (share == 1)
        {
            return this;
        }
        HarmList<HarmRange> parts = default;
        foreach (HarmRange part in Parts)
        {
            parts.Add(part with { Least = part.Least * share, Most = part.Most * share });
        }
        return this with { Parts = parts };
    }

    /// <summary>What such a blow does in the mean, by the kinds of harm: each part by its chance, the chance to hit and that of a critical blow with its factor. Nothing of a target
    /// counts, such as what it resists or avoids, nor a step that a game has changed in <see cref="BlowSteps"/>.</summary>
    public HarmList<DrawnHarm> GetMeanByKind()
    {
        double critical = CanBeCritical ? Math.Clamp(CriticalChance, 0, 1) : 0;
        double factor = Math.Clamp(HitChance, 0, 1) * (1 + (critical * (CriticalFactor - 1)));
        HarmList<DrawnHarm> means = default;
        foreach (HarmRange one in Parts)
        {
            HarmRange part = one.Raised();
            double mean = Math.Clamp(part.Chance, 0, 1) * (part.Least + part.Most) / 2 * factor;
            HarmList<DrawnHarm> added = default;
            bool isIn = false;
            foreach (DrawnHarm other in means)
            {
                bool isSame = other.Kind == part.Kind;
                isIn |= isSame;
                added.Add(isSame ? other with { Amount = other.Amount + mean } : other);
            }
            means = isIn ? added : added.With(new DrawnHarm(part.Kind, mean));
        }
        return means;
    }

    /// <summary>The sum of <see cref="GetMeanByKind"/>.</summary>
    public double GetMean()
    {
        double sum = 0;
        foreach (DrawnHarm part in GetMeanByKind())
        {
            sum += part.Amount;
        }
        return sum;
    }
}
