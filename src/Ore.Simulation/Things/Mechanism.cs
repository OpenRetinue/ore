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
    /// <param name="seconds">How long it takes from one to another, for a move that none of <paramref name="moves"/> fits.</param>
    /// <param name="startsAt">Where it is at the beginning, or null for the first.</param>
    /// <param name="returnsAfter">How many seconds after arriving it goes back to where it was at the beginning, or null if it stays.</param>
    /// <param name="moves">The moves that take another time. The first that fits counts.</param>
    /// <exception cref="ArgumentException">There are fewer positions, one is there twice or is missing, a time is below 0, or an entry of <paramref name="moves"/> fits no move.</exception>
    public Mechanism(IReadOnlyList<string> positions, float seconds = 0, string? startsAt = null, float? returnsAfter = null, IReadOnlyList<MechanismMove>? moves = null)
    {
        (Positions, Seconds, StartsAt, ReturnsAfter, Moves) = (positions ?? [], seconds, startsAt, returnsAfter, moves ?? []);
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
        if (PositionMove.FindFault(Moves) is { } fault)
        {
            throw new ArgumentException($"It cannot move like that: {fault}.", nameof(moves));
        }
        foreach (MechanismMove move in Moves)
        {
            if (move.Positions.FirstOrDefault(position => !Positions.Contains(position)) is { } position)
            {
                throw new ArgumentException($"It has no position '{position}', which 'moves' names.", nameof(moves));
            }
            if (!(move.Seconds >= 0 && float.IsFinite(move.Seconds)))
            {
                throw new ArgumentException("The 'seconds' in 'moves' are not below 0.", nameof(moves));
            }
        }
    }

    /// <summary>The names of its positions, at least 2, in their order.</summary>
    public IReadOnlyList<string> Positions { get; }

    /// <summary>How many seconds it takes from one position to another, for a move that none of <see cref="Moves"/> fits.</summary>
    public float Seconds { get; }

    /// <summary>Where it is at the beginning, or null for the first position.</summary>
    public string? StartsAt { get; }

    /// <summary>How many seconds after arriving it goes back to where it was at the beginning, or null if it stays.</summary>
    public float? ReturnsAfter { get; }

    /// <summary>The moves that take another time. The first that fits counts.</summary>
    public IReadOnlyList<MechanismMove> Moves { get; }

    /// <summary>How many seconds it takes from one of its <see cref="Positions"/> to another: those of the first of <see cref="Moves"/> that fits, else <see cref="Seconds"/>.</summary>
    /// <exception cref="ArgumentException">It has no position of one of the names.</exception>
    public float GetSeconds(string from, string to)
    {
        if (IndexOf(from) < 0)
        {
            throw new ArgumentException($"It has no position '{from}'.", nameof(from));
        }
        if (IndexOf(to) < 0)
        {
            throw new ArgumentException($"It has no position '{to}'.", nameof(to));
        }
        return SecondsOf(from, to);
    }

    internal int Start => StartsAt is null ? 0 : IndexOf(StartsAt);

    internal float SecondsOf(string from, string to)
    {
        for (int index = 0; index < Moves.Count; index++)
        {
            if (Moves[index].Fits(from, to))
            {
                return Moves[index].Seconds;
            }
        }
        return Seconds;
    }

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

/// <summary>How long a <see cref="Mechanism"/> takes for some of its moves.</summary>
/// <param name="Seconds">How many seconds each of them takes.</param>
/// <param name="From">The position that it leaves, or null for any.</param>
/// <param name="To">The position to which it goes, or null for any.</param>
public sealed record MechanismMove(float Seconds, string? From = null, string? To = null) : PositionMove(From, To);
