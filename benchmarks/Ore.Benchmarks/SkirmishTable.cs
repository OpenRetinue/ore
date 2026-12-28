// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Globalization;
using Ore.Benchmarks.Scenes;

namespace Ore.Benchmarks;

/// <summary>Prints what the threat of the guard does in a <see cref="Skirmish"/>: the same party with it and without it, over several seeds.</summary>
internal static class SkirmishTable
{
    private const int People = 60;
    private const int Seeds = 10;
    private const int Steps = 2000;

    public static void Print()
    {
        Dictionary<string, int[]> with = Play(guardDrawsThreat: true);
        Dictionary<string, int[]> without = Play(guardDrawsThreat: false);
        Console.WriteLine($"{People} people, {Steps} steps, the mean of {Seeds} seeds and the least and the most");
        Console.WriteLine($"{"",-16} {"guard draws threat",28} {"guard does not",28}");
        foreach (string outcome in with.Keys)
        {
            Console.WriteLine($"{outcome,-16} {Describe(with[outcome]),28} {Describe(without[outcome]),28}");
        }
    }

    private static string Describe(int[] counts) =>
        string.Create(CultureInfo.InvariantCulture, $"{counts.Average():0} ({counts.Min()} to {counts.Max()})");

    private static Dictionary<string, int[]> Play(bool guardDrawsThreat)
    {
        Dictionary<string, int[]> counts = [];
        for (int seed = 1; seed <= Seeds; seed++)
        {
            using Skirmish skirmish = Skirmish.Create(People, seed, guardDrawsThreat);
            for (int step = 0; step < Steps; step++)
            {
                skirmish.World.Step();
                if (skirmish.World.Errors.Count > 0)
                {
                    throw new InvalidOperationException($"Seed {seed}, step {step}: {skirmish.World.Errors[0]}");
                }
                skirmish.Replenish();
            }
            foreach ((string outcome, int count) in skirmish.Outcomes)
            {
                if (!counts.TryGetValue(outcome, out int[]? all))
                {
                    counts[outcome] = all = new int[Seeds];
                }
                all[seed - 1] = count;
            }
        }
        return counts;
    }
}
