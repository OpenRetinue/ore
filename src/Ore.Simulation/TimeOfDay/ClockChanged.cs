// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.TimeOfDay;

/// <summary>Something has turned the clock, started it or stopped it. The world is told. Nobody is told as it runs, see <see cref="HourStruck"/>.</summary>
/// <param name="World">The entity of the world.</param>
/// <param name="How">What was done.</param>
/// <param name="From">The time before. It is that of <paramref name="To"/> if the clock was started or stopped.</param>
/// <param name="To">The time now.</param>
/// <param name="Runs">Whether the clock runs now.</param>
public readonly record struct ClockChanged(EntityId World, ClockChange How, ClockTime From, ClockTime To, bool Runs)
{
    /// <summary>Whether the time is another one at once.</summary>
    public bool IsJump => How is ClockChange.Passed or ClockChange.Set;
}

/// <summary>What can be done to a clock.</summary>
public enum ClockChange
{
    /// <summary>Time has passed at once, by <see cref="PassTime"/>. The hours on the way strike in the next steps.</summary>
    Passed,

    /// <summary>It was set to an hour, by <see cref="SetHour"/>. Nothing strikes.</summary>
    Set,

    /// <summary>It runs from now on.</summary>
    Started,

    /// <summary>It stands still from now on.</summary>
    Stopped,
}
