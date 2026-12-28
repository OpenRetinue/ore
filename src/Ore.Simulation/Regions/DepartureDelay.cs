// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Regions;

/// <summary>How long something waits before it is removed, by its kind. A spread keeps a crowd from going in the same step.</summary>
/// <param name="Seconds">The mean wait.</param>
/// <param name="Spread">How far the wait varies, half of it either way.</param>
public readonly record struct DepartureDelay(double Seconds, double Spread = 0)
{
    /// <summary>Never removed this way.</summary>
    public static DepartureDelay Never { get; } = new(double.PositiveInfinity);

    /// <summary>Whether nothing is removed this way.</summary>
    internal bool IsNever => double.IsPositiveInfinity(Seconds);

    /// <summary>The wait for a roll from 0 to 1.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The roll is outside 0 to 1, or the delay could be negative.</exception>
    public double GetSeconds(double roll)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(roll, 0);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(roll, 1);
        if (!(Spread >= 0 && Spread / 2 <= Seconds) || !double.IsFinite(Spread))
        {
            throw new ArgumentOutOfRangeException(nameof(roll), this, "A delay needs a spread from 0 to twice its seconds.");
        }
        return Seconds + (Spread * (roll - 0.5));
    }
}
