// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;

namespace Ore.Simulation.Things;

/// <summary>Lets its owner go from one position to another, such as a door that opens or a lever. Content calls it
/// <c>things:mechanism</c>, and <see cref="MoveMechanism"/> moves it.</summary>
/// <remarks>Where it is follows from its state and the time, also after a load, as <see cref="Mechanisms.TryGet(WorldView, State.EntityId, out MechanismStatus)"/> says.</remarks>
public sealed record Mechanism : RuleParameters
{
    /// <param name="positions">The names of its positions, at least 2.</param>
    /// <param name="seconds">How long it takes from one to another.</param>
    /// <param name="startsAt">Where it is at the beginning, or null for the first.</param>
    /// <param name="returnsAfter">How many seconds after arriving it goes back to where it was at the beginning, or null if it stays.</param>
    /// <exception cref="ArgumentException">There are fewer positions, one is there twice or is missing, or a time is below 0.</exception>
    public Mechanism(IReadOnlyList<string> positions, float seconds = 0, string? startsAt = null, float? returnsAfter = null)
    {
        (Positions, Seconds, StartsAt, ReturnsAfter) = (positions ?? [], seconds, startsAt, returnsAfter);
        if (Positions.Count < 2 || Positions.Any(string.IsNullOrWhiteSpace) || Positions.Distinct().Count() != Positions.Count)
        {
            throw new ArgumentException("It needs at least 2 'positions', each with another name.", nameof(positions));
        }
        if (startsAt is not null && !Positions.Contains(startsAt))
        {
            throw new ArgumentException($"It has no position '{startsAt}'.", nameof(startsAt));
        }
        if (!(seconds >= 0 && float.IsFinite(seconds)) || !(returnsAfter is null or (>= 0 and < float.PositiveInfinity)))
        {
            throw new ArgumentException("'seconds' and 'returnsAfter' are not below 0.", nameof(seconds));
        }
    }

    /// <summary>The names of its positions, at least 2, in their order.</summary>
    public IReadOnlyList<string> Positions { get; }

    /// <summary>How many seconds it takes from one position to another.</summary>
    public float Seconds { get; }

    /// <summary>Where it is at the beginning, or null for the first position.</summary>
    public string? StartsAt { get; }

    /// <summary>How many seconds after arriving it goes back to where it was at the beginning, or null if it stays.</summary>
    public float? ReturnsAfter { get; }

    internal int Start => StartsAt is null ? 0 : IndexOf(StartsAt);

    internal int IndexOf(string position)
    {
        for (int index = 0; index < Positions.Count; index++)
        {
            if (Positions[index] == position)
            {
                return index;
            }
        }
        return -1;
    }
}
