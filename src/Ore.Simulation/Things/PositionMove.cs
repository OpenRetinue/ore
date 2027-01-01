// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Things;

/// <summary>What is said about some moves of a <see cref="Mechanism"/>. Of several in a list the first that fits a move counts.</summary>
public abstract record PositionMove
{
    private protected PositionMove(string? from, string? to) => (From, To) = (from, to);

    /// <summary>The position that it leaves, or null for any.</summary>
    public string? From { get; }

    /// <summary>The position to which it goes, or null for any.</summary>
    public string? To { get; }

    internal IEnumerable<string> Positions => new[] { From, To }.OfType<string>();

    internal bool Fits(string from, string to) => (From is null || From == from) && (To is null || To == to);

    /// <summary>What is wrong with a list of them, whatever the positions of the mechanism are, or null.</summary>
    internal static string? FindFault(IReadOnlyList<PositionMove?> moves)
    {
        for (int index = 0; index < moves.Count; index++)
        {
            PositionMove? move = moves[index];
            if (move is null or { From: null, To: null })
            {
                return $"entry {index + 1} of 'moves' has neither 'from' nor 'to'";
            }
            if (move.From == move.To)
            {
                return $"entry {index + 1} of 'moves' goes from '{move.From}' to itself";
            }
            for (int earlier = 0; earlier < index; earlier++)
            {
                if (moves[earlier]!.Covers(move))
                {
                    return $"entry {index + 1} of 'moves' never counts, since entry {earlier + 1} fits all of its moves";
                }
            }
        }
        return null;
    }

    private bool Covers(PositionMove other) => (From is null || From == other.From) && (To is null || To == other.To);
}
