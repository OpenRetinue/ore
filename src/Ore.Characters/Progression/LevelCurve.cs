// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Collections.Immutable;

namespace Ore.Characters.Progression;

/// <summary>
/// How much experience each level takes. Between two levels both values grow evenly, so half of the experience for the
/// next level is half a level.
/// </summary>
public sealed class LevelCurve
{
    /// <param name="firstLevel">The level that everybody starts from.</param>
    /// <param name="experienceAtLevel">The whole experience that each level takes, from 0 for the first one, each more
    /// than the one before.</param>
    /// <exception cref="ArgumentException">The table does not start at 0, or does not always rise.</exception>
    public LevelCurve(int firstLevel, ImmutableArray<double> experienceAtLevel)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(firstLevel);
        if (experienceAtLevel.IsDefaultOrEmpty || experienceAtLevel[0] != 0)
        {
            throw new ArgumentException("The experience of the first level has to be 0.", nameof(experienceAtLevel));
        }
        for (int index = 1; index < experienceAtLevel.Length; index++)
        {
            if (!(experienceAtLevel[index] > experienceAtLevel[index - 1]) || !double.IsFinite(experienceAtLevel[index]))
            {
                throw new ArgumentException(
                    $"Level {firstLevel + index} has to take more experience than the one before it.",
                    nameof(experienceAtLevel));
            }
        }
        FirstLevel = firstLevel;
        ExperienceAtLevel = experienceAtLevel;
    }

    /// <summary>The level that everybody starts from.</summary>
    public int FirstLevel { get; }

    /// <summary>The whole experience that each level takes, from 0 for the first level.</summary>
    public ImmutableArray<double> ExperienceAtLevel { get; }

    /// <summary>The highest level, which more experience does not go past.</summary>
    public int MaxLevel => FirstLevel + ExperienceAtLevel.Length - 1;

    /// <summary>
    /// The level of an amount of experience, with the part of the next one. It is a whole number only once all the
    /// experience is there, so rounding it down gives the level reached. More experience than the last level takes
    /// gives the last level.
    /// </summary>
    public double GetLevel(double experience)
    {
        if (!(experience >= 0))
        {
            throw new ArgumentOutOfRangeException(nameof(experience), experience, "Experience is a number and not negative.");
        }
        ReadOnlySpan<double> table = ExperienceAtLevel.AsSpan();
        int found = table.BinarySearch(experience);
        // Where the value is not in the table, the search gives the complement of the next index.
        int index = found >= 0 ? found : ~found - 1;
        int level = FirstLevel + index;
        if (found >= 0 || level == MaxLevel)
        {
            return level;
        }
        double part = (experience - table[index]) / (table[index + 1] - table[index]);
        return Math.Min(level + part, Math.BitDecrement(level + 1.0));
    }

    /// <summary>The experience that a level takes, also between two whole levels.</summary>
    /// <param name="level">From <see cref="FirstLevel"/> to <see cref="MaxLevel"/>.</param>
    public double GetExperience(double level)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(level, FirstLevel);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(level, MaxLevel);
        double reached = Math.Floor(level);
        int index = (int)reached - FirstLevel;
        return level == reached
            ? ExperienceAtLevel[index]
            : double.Lerp(ExperienceAtLevel[index], ExperienceAtLevel[index + 1], level - reached);
    }
}
