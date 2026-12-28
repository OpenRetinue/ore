// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Triggers;

/// <summary>When a trigger fires: as soon as all of its conditions are met, whatever their order.</summary>
public sealed record TriggerSettings
{
    /// <summary>The most conditions that one trigger can have.</summary>
    public const int MostConditions = 32;

    /// <summary>How many conditions there are, from 1 to <see cref="MostConditions"/>. All of them are needed. For one or the other,
    /// use two triggers.</summary>
    public required int Conditions
    {
        get;
        init => field = value is > 0 and <= MostConditions ? value
            : throw new ArgumentOutOfRangeException(nameof(value), value, $"A trigger has 1 to {MostConditions} conditions.");
    }

    /// <summary>How often it fires at most, or null for no limit.</summary>
    public int? MostTimes
    {
        get;
        init => field = value is null or > 0 ? value : throw new ArgumentOutOfRangeException(nameof(value), value, "It is above 0.");
    }

    /// <summary>Whether it has a cooldown after it has fired, until <see cref="TriggerState.AfterCooldown"/>.</summary>
    public bool HasCooldown { get; init; }

    /// <summary>Whether it fires again while its conditions go on to hold, such as a trap with somebody standing in it. Without it, one of
    /// them has to stop first. Only for a trigger with a cooldown, or it would fire at every look.</summary>
    public bool RepeatsWhileHolding { get; init; }
}
