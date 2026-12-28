// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Triggers;

/// <summary>What a trigger remembers, as the state of a rule. The default is that of a new one.</summary>
/// <remarks>A condition is a number from 0 on. Some hold for a while, such as that somebody is inside, and others happen, such as that a
/// lever is pulled. What has happened counts until the trigger fires, so it can come before everything else is so.</remarks>
public readonly record struct TriggerState
{
    /// <summary>The conditions that hold, one bit each.</summary>
    public uint Holding { get; init; }

    /// <summary>The conditions that have happened since it last fired, one bit each.</summary>
    public uint Happened { get; init; }

    /// <summary>How often it has fired.</summary>
    public int TimesFired { get; init; }

    /// <summary>Whether it is switched off, so that it does not fire.</summary>
    public bool IsOff { get; init; }

    /// <summary>Whether it has fired too short a time ago to fire again.</summary>
    public bool IsCoolingDown { get; init; }

    /// <summary>Whether it has fired for what holds now, so that some of that has to stop first.</summary>
    public bool HasFiredForThis { get; init; }

    /// <summary>Says whether a condition holds now. Ask the world for it at each look, also after a load or a sleep.</summary>
    public TriggerState WithHolding(int condition, bool holds)
    {
        uint bit = GetBit(condition);
        return holds
            ? this with { Holding = Holding | bit }
            : this with { Holding = Holding & ~bit, HasFiredForThis = HasFiredForThis && (Holding & bit) == 0 };
    }

    /// <summary>Whether a condition held at the last look.</summary>
    public bool IsHolding(int condition) => (Holding & GetBit(condition)) != 0;

    /// <summary>Says that a condition has happened. It does not count while the trigger is off or in its cooldown, or the trigger would fire for it
    /// long afterwards.</summary>
    public TriggerState WithHappened(int condition)
    {
        uint bit = GetBit(condition);
        return IsOff || IsCoolingDown ? this : this with { Happened = Happened | bit };
    }

    /// <summary>Turns it off, which forgets what has happened, or on.</summary>
    public TriggerState WithOff(bool isOff) => this with { IsOff = isOff, Happened = isOff ? 0 : Happened };

    /// <summary>Ends the cooldown.</summary>
    public TriggerState AfterCooldown() => this with { IsCoolingDown = false };

    /// <summary>Whether each condition holds or has happened.</summary>
    /// <param name="settings">When it fires.</param>
    public bool HasEverything(TriggerSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        uint needed = GetNeeded(settings);
        return ((Holding | Happened) & needed) == needed;
    }

    /// <summary>Finds whether it fires now. Until it does, nothing is used up.</summary>
    /// <param name="settings">When it fires.</param>
    /// <param name="next">What it remembers from now on.</param>
    public bool TryFire(TriggerSettings settings, out TriggerState next)
    {
        ArgumentNullException.ThrowIfNull(settings);
        next = this;
        uint needed = GetNeeded(settings);
        if (IsOff || IsCoolingDown || HasFiredForThis || TimesFired >= settings.MostTimes || !HasEverything(settings))
        {
            return false;
        }
        next = this with
        {
            Happened = 0,
            TimesFired = TimesFired + 1,
            IsCoolingDown = settings.HasCooldown,
            // If something had to happen too, that has to happen again anyway.
            HasFiredForThis = (Holding & needed) == needed && !(settings.HasCooldown && settings.RepeatsWhileHolding),
        };
        return true;
    }

    private static uint GetNeeded(TriggerSettings settings) => uint.MaxValue >> (TriggerSettings.MostConditions - settings.Conditions);

    private static uint GetBit(int condition) => condition is >= 0 and < TriggerSettings.MostConditions ? 1u << condition
        : throw new ArgumentOutOfRangeException(nameof(condition), condition, $"A condition is from 0 to {TriggerSettings.MostConditions - 1}.");
}
