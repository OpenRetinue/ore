// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using Ore.Content;
using Ore.Content.Formulas;
using Ore.Simulation.Commands;
using Ore.Simulation.Facts;
using Ore.Simulation.Triggers;

namespace Ore.Narrative.Triggers;

/// <summary>What happens in a level without anybody's order: "when this happens, if that holds, do these".</summary>
public sealed record TriggerDefinition : IDefinition
{
    /// <param name="id">The id. Other triggers hear of it under this name when it fires.</param>
    /// <param name="on">What has to happen or be so. All of them are needed, in any order. Without any, it fires when
    /// <paramref name="when"/> begins to hold.</param>
    /// <param name="when">What has to hold besides, both when something happens and when the trigger fires.</param>
    /// <param name="times">How often it fires at most, or null for no limit.</param>
    /// <param name="delay">How many seconds it waits between firing and doing. It cannot fire again meanwhile.</param>
    /// <param name="cooldown">How many seconds after firing it can fire again.</param>
    /// <param name="repeats">Whether it fires again after its cooldown while everything goes on to hold, such as for somebody who stays
    /// inside.</param>
    /// <param name="startsOff">Whether it is off until something turns it on.</param>
    /// <param name="resetsOnLoad">Whether it is as new after the load of a save at a waypoint.</param>
    /// <param name="sets">The facts that it changes, before it does anything else.</param>
    /// <param name="do">What it does, in this order.</param>
    /// <exception cref="ArgumentException">It waits for nothing or for too much, does nothing, or a number makes no sense.</exception>
    public TriggerDefinition(
        DefinitionId id,
        IReadOnlyList<TriggerCause>? on = null,
        Condition? when = null,
        int? times = null,
        float? delay = null,
        float? cooldown = null,
        bool repeats = false,
        bool startsOff = false,
        bool resetsOnLoad = false,
        IReadOnlyList<FactChange>? sets = null,
        IReadOnlyList<GameAction>? @do = null)
    {
        (Id, On, When, Times, Delay, Cooldown, Repeats, StartsOff, ResetsOnLoad, Sets, Do) =
            (id, on ?? [], when, times, delay, cooldown, repeats, startsOff, resetsOnLoad, sets ?? [], @do ?? []);
        if ((On.Count == 0 && when is null) || On.Count > TriggerSettings.MostConditions)
        {
            throw new ArgumentException($"A trigger needs 'when', or 1 to {TriggerSettings.MostConditions} in 'on'.", nameof(on));
        }
        if (Sets.Count == 0 && Do.Count == 0)
        {
            throw new ArgumentException("A trigger needs 'sets' or 'do', or it does nothing.", nameof(@do));
        }
        if (times <= 0 || !IsTime(delay) || !IsTime(cooldown))
        {
            throw new ArgumentException("'times', 'delay' and 'cooldown' are above 0.", nameof(times));
        }
        if (cooldown < delay)
        {
            throw new ArgumentException("The 'cooldown' is not shorter than the 'delay', since both count from the moment of firing.", nameof(cooldown));
        }
        if (repeats && cooldown is null)
        {
            throw new ArgumentException("A trigger that repeats needs a 'cooldown', or it would fire in every step.", nameof(repeats));
        }

        static bool IsTime(float? seconds) => seconds is null || (seconds > 0 && float.IsFinite(seconds.Value));
    }

    /// <summary>The name. Other triggers hear of the trigger under it when it fires.</summary>
    public DefinitionId Id { get; }

    /// <summary>What has to happen or be so, all of it in any order. It may be empty when <see cref="When"/> is given.</summary>
    public IReadOnlyList<TriggerCause> On { get; }

    /// <summary>Whether any cause can have an activator.</summary>
    internal bool CanHaveActivator => On.Any(static cause => cause.Empty is null && cause.Cleared is null && cause.Hour is null);

    /// <summary>What has to hold besides, read when something happens and again when the trigger fires. Null for nothing more.</summary>
    public Condition? When { get; }

    /// <summary>How often it fires at most, or null for no limit.</summary>
    public int? Times { get; }

    /// <summary>The seconds between firing and doing, above 0, or null for none.</summary>
    public float? Delay { get; }

    /// <summary>The seconds after firing in which it cannot fire again, above 0, or null for none.</summary>
    public float? Cooldown { get; }

    /// <summary>Whether it fires again after its cooldown while everything goes on to hold.</summary>
    public bool Repeats { get; }

    /// <summary>Whether it is off until the command <c>turn_on</c> turns it on.</summary>
    public bool StartsOff { get; }

    /// <summary>Whether a save at a waypoint forgets it, so that it is as new after the load and can happen again, such as a warning on the way. A full save keeps it.</summary>
    public bool ResetsOnLoad { get; }

    /// <summary>Facts that it changes before it does anything else.</summary>
    public IReadOnlyList<FactChange> Sets { get; }

    /// <summary>What it does, in this order.</summary>
    public IReadOnlyList<GameAction> Do { get; }
}
