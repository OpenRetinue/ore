// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.TimeOfDay;

/// <summary>How the days of a game go by.</summary>
public sealed record ClockOptions
{
    /// <summary>How many minutes of the player the 24 hours of a day take. A day is a whole number of steps, at least 24, so the length is rounded to that.</summary>
    public double MinutesPerDay { get; init; } = 48;

    /// <summary>The hour at which a new world begins, from 0 to below 24.</summary>
    public float StartsAt { get; init; } = 8;

    /// <summary>The parts of the day by the hour at which each begins, the earliest first. Before the first of them the last goes on from the day before. Without any there is no
    /// <c>day_part</c>.</summary>
    public IReadOnlyList<DayPart> Parts { get; init; } = [];

    /// <summary>Whether the clock runs in a new world. Otherwise it stands still until something starts it.</summary>
    public bool Runs { get; init; } = true;

    internal void ThrowIfInvalid()
    {
        ArgumentNullException.ThrowIfNull(Parts);
        if (!(MinutesPerDay > 0 && double.IsFinite(MinutesPerDay)))
        {
            throw new ArgumentException($"{nameof(MinutesPerDay)} is above 0.");
        }
        if (!WorldClock.IsHour(StartsAt))
        {
            throw new ArgumentException($"{nameof(StartsAt)} is from 0 to below 24.");
        }
        for (int index = 0; index < Parts.Count; index++)
        {
            if (!WorldClock.IsHour(Parts[index].From) || (index > 0 && Parts[index].From <= Parts[index - 1].From))
            {
                throw new ArgumentException($"The {nameof(Parts)} begin at hours from 0 to below 24, each later than the one before. '{Parts[index].Name}' does not.");
            }
        }
    }
}

/// <summary>A part of the day, such as the evening.</summary>
/// <param name="Name">The name by which conditions compare it, with letters, digits and underscores.</param>
/// <param name="From">The hour at which it begins.</param>
public readonly record struct DayPart(string Name, float From);
