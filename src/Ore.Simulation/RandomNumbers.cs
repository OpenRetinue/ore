// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;

namespace Ore.Simulation;

/// <summary>
/// The random numbers of a simulation, which go on after a load where they stopped. .NET's own generator cannot be saved.
/// </summary>
/// <remarks>The generator is <see href="https://prng.di.unimi.it/xoshiro256starstar.c">xoshiro256**</see>, and
/// <see href="https://prng.di.unimi.it/splitmix64.c">SplitMix64</see> makes its state from a seed, as its authors
/// recommend.</remarks>
public sealed class RandomNumbers
{
    private ulong _a;
    private ulong _b;
    private ulong _c;
    private ulong _d;

    /// <summary>Random numbers beside those of a world, such as for a tool. The same seed gives the same ones.</summary>
    public RandomNumbers(ulong seed) =>
        (_a, _b, _c, _d) = (Mix(ref seed), Mix(ref seed), Mix(ref seed), Mix(ref seed));

    internal RandomNumbers(RandomState state) => (_a, _b, _c, _d) = state;

    internal RandomState State => new(_a, _b, _c, _d);

    /// <summary>A whole number from 0 up to, but not including, <paramref name="end"/>, each as likely.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="end"/> is not above 0.</exception>
    public int Next(int end)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(end);
        // The product spreads the numbers over the range. The few that would make some results likelier are drawn again.
        ulong tooLow = unchecked(0 - (ulong)end) % (ulong)end;
        ulong low;
        ulong high;
        do
        {
            high = Math.BigMul(NextBits(), (ulong)end, out low);
        }
        while (low < tooLow);
        return (int)high;
    }

    /// <summary>A number from 0 up to, but not including, 1.</summary>
    public double NextDouble() => ToDouble(NextBits());

    /// <summary>True with a probability from 0, never, to 1, always.</summary>
    public bool Chance(double probability) => NextDouble() < probability;

    /// <summary>The index of one of several weights, each as likely as its share of their sum, or -1 if none is above 0. It always takes one number.</summary>
    /// <param name="weights">The weights, each finite and not below 0.</param>
    public int ChooseByWeight(IReadOnlyList<double> weights)
    {
        ArgumentNullException.ThrowIfNull(weights);
        double all = 0;
        for (int index = 0; index < weights.Count; index++)
        {
            all += weights[index];
        }
        double left = NextDouble() * all;
        int last = -1;
        for (int index = 0; index < weights.Count; index++)
        {
            if (weights[index] <= 0)
            {
                continue;
            }
            last = index;
            left -= weights[index];
            if (left < 0)
            {
                break;
            }
        }
        // Rounding can leave a little after the last one.
        return last;
    }

    /// <summary>One of many numbers from 0 up to, but not including, 1 that follow from one that was drawn, for what must not change the world, such as a decision that is only
    /// looked at. The same two always give the same number.</summary>
    /// <param name="drawn">A number of <see cref="NextDouble"/>.</param>
    /// <param name="index">Which of them, from 0 on.</param>
    public static double Derive(double drawn, int index)
    {
        ulong seed = BitConverter.DoubleToUInt64Bits(drawn) + ((ulong)index * 0x9e3779b97f4a7c15);
        return ToDouble(Mix(ref seed));
    }

    private static double ToDouble(ulong bits) => (bits >> 11) * (1.0 / (1ul << 53));

    internal ulong NextBits()
    {
        ulong result = BitOperations.RotateLeft(_b * 5, 7) * 9;
        ulong shifted = _b << 17;
        _c ^= _a;
        _d ^= _b;
        _b ^= _c;
        _a ^= _d;
        _c ^= shifted;
        _d = BitOperations.RotateLeft(_d, 45);
        return result;
    }

    internal static ulong Mix(ref ulong seed)
    {
        ulong mixed = seed += 0x9e3779b97f4a7c15;
        mixed = (mixed ^ (mixed >> 30)) * 0xbf58476d1ce4e5b9;
        mixed = (mixed ^ (mixed >> 27)) * 0x94d049bb133111eb;
        return mixed ^ (mixed >> 31);
    }
}
