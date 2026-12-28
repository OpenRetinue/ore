// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;
using Ore.Simulation.Rules;
using Ore.Simulation.Things.Timing;

namespace Ore.Simulation.Things;

/// <summary>Tells its owner <see cref="CycleCame"/> again and again, such as for spikes that rise and sink. A <see cref="Mechanism"/> goes to its
/// next position then. Content calls it <c>things:cycle</c>.</summary>
public sealed record Cycle : RuleParameters, IRunsByItself
{
    /// <param name="every">The seconds before each turn. Several are used one after the other, such as 3 below and 1 above.</param>
    /// <param name="startsAfter">How many seconds later it begins, such as for a wave through a row of spikes.</param>
    /// <param name="spread">By how many seconds each turn comes earlier or later at most. The ones after it do not move with it.</param>
    /// <param name="startsOff">Whether it stands still until something starts it.</param>
    /// <exception cref="ArgumentException">A time is below 0, there is none in <paramref name="every"/>, or the spread is more than half of
    /// one of them.</exception>
    public Cycle(IReadOnlyList<float> every, float startsAfter = 0, float spread = 0, bool startsOff = false)
    {
        (Every, StartsAfter, Spread, StartsOff) = (every ?? [], startsAfter, spread, startsOff);
        if (Every.Count == 0 || !Every.All(static seconds => seconds > 0 && float.IsFinite(seconds)))
        {
            throw new ArgumentException("'every' needs one or more times above 0.", nameof(every));
        }
        if (!(startsAfter >= 0 && float.IsFinite(startsAfter)) || !(spread >= 0 && spread <= Every.Min() / 2))
        {
            throw new ArgumentException("'startsAfter' and 'spread' are not below 0, and 'spread' is at most half of the shortest time.", nameof(spread));
        }
    }

    /// <summary>The seconds before each turn, used one after the other and then from the first again.</summary>
    [JsonConverter(typeof(OneOrMoreSecondsJsonConverter))]
    public IReadOnlyList<float> Every { get; }

    /// <summary>How many seconds later it begins.</summary>
    public float StartsAfter { get; }

    /// <summary>By how many seconds each turn comes earlier or later at most.</summary>
    public float Spread { get; }

    /// <summary>Whether it stands still until something starts it.</summary>
    public bool StartsOff { get; }

    /// <summary>When a turn comes, in seconds from the start and without the spread.</summary>
    /// <param name="turn">The turn, from 1 on.</param>
    internal double TimeOf(int turn)
    {
        double round = Every.Sum(static seconds => (double)seconds);
        return StartsAfter + (turn / Every.Count * round) + Every.Take(turn % Every.Count).Sum(static seconds => (double)seconds);
    }

    /// <summary>How many turns have come so many seconds after the start.</summary>
    internal int CountTurns(double seconds)
    {
        double round = Every.Sum(static each => (double)each);
        int turns = (int)Math.Max(0, Math.Floor((seconds - StartsAfter) / round)) * Every.Count;
        while (TimeOf(turns + 1) <= seconds)
        {
            turns++;
        }
        return turns;
    }
}
