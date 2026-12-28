// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;

namespace Ore.Simulation.Items.Modifiers;

/// <summary>Item levels from <see cref="Least"/> to <see cref="Most"/>, both included.</summary>
[JsonConverter(typeof(LevelRangeJsonConverter))]
public readonly record struct LevelRange
{
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="least"/> is negative or above <paramref name="most"/>.</exception>
    public LevelRange(int least, int most)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(least);
        ArgumentOutOfRangeException.ThrowIfLessThan(most, least);
        (Least, Most) = (least, most);
    }

    /// <summary>Every level.</summary>
    public static LevelRange Any => new(0, int.MaxValue);

    /// <summary>The lowest level in it.</summary>
    public int Least { get; }

    /// <summary>The highest level in it.</summary>
    public int Most { get; }

    /// <summary>Whether a level is in it, both ends included.</summary>
    public bool Contains(int level) => level >= Least && level <= Most;

    /// <summary>A level of the range, each as likely.</summary>
    /// <exception cref="InvalidOperationException">The range has more levels than a draw can choose from.</exception>
    public int Draw(RandomNumbers random)
    {
        ArgumentNullException.ThrowIfNull(random);
        long count = (long)Most - Least + 1;
        return count <= int.MaxValue ? Least + random.Next((int)count)
            : throw new InvalidOperationException($"The levels {Least} to {Most} are too many to draw from.");
    }
}
