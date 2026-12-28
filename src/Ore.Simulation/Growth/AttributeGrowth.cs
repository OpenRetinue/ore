// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;
using Ore.Characters.Progression;
using Ore.Content.Formulas;
using Ore.Simulation.Attributes;
using Ore.Simulation.Definitions;

namespace Ore.Simulation.Growth;

/// <summary>How an attribute rises with experience. Its value is then a whole level, which begins at <see cref="AttributeDefinition.Is"/>. Only those gain
/// experience of whom <see cref="EntityDefinition.Learns"/> says so.</summary>
public record AttributeGrowth
{
    /// <param name="experience">The whole experience that each level takes, from 0 for the first one, each more than the one before.</param>
    /// <param name="first">The level that takes none.</param>
    /// <exception cref="ArgumentException">The table does not start at 0, or does not always rise.</exception>
    [JsonConstructor]
    public AttributeGrowth(IReadOnlyList<double> experience, int first = 1)
    {
        ArgumentNullException.ThrowIfNull(experience);
        (Experience, First) = (experience, first);
        Curve = new LevelCurve(first, [.. experience]);
    }

    /// <summary>The whole experience that each level takes, from 0 for <see cref="First"/>.</summary>
    public IReadOnlyList<double> Experience { get; }

    /// <summary>The level that takes no experience.</summary>
    public int First { get; }

    /// <summary>By what all experience is multiplied, from whoever gains it, or null for 1.</summary>
    public Formula? Rate { get; init; }

    /// <summary>The same table for looking up levels and experience.</summary>
    [JsonIgnore]
    public LevelCurve Curve { get; }

    /// <summary>The experience of somebody who began at a level, which may be between two, and has gained some since. It ends with the last level.</summary>
    internal double GetWhole(double start, double gained) =>
        Math.Min(Curve.GetExperience(Math.Clamp(start, Curve.FirstLevel, Curve.MaxLevel)) + gained, Curve.ExperienceAtLevel[^1]);

    internal int GetLevel(double start, double gained) => (int)Curve.GetLevel(GetWhole(start, gained));
}
