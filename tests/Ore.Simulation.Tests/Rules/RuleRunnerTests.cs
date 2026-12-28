// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Globalization;

namespace Ore.Simulation.Tests.Rules;

[TestClass]
public sealed class RuleRunnerTests
{
    // Set this to check more runs than the few that every test run makes.
    private const string RunsVariable = "ORE_RULE_CHECK_RUNS";

    // A chain of rules without end would otherwise hang. In milliseconds, and enough for many runs.
    private const int LongestTest = 300_000;

    // Two worlds do the same random things. One is saved and loaded in between, and may not tell anything else.
    [TestMethod]
    [TestCategory("Slow")]
    [Timeout(LongestTest)]
    [DynamicData(nameof(Seeds))]
    public void WorldGoesOnAfterALoadAsIfNothingHappened(int seed)
    {
        try
        {
            RunTwins(seed);
        }
        catch (Exception error)
        {
            throw new AssertFailedException($"The run with seed {seed} failed: {error}", error);
        }
    }

    private static IEnumerable<int> Seeds
    {
        get
        {
            int runs = int.Parse(
                Environment.GetEnvironmentVariable(RunsVariable) ?? "10", NumberStyles.None, CultureInfo.InvariantCulture);
            return Enumerable.Range(1, runs);
        }
    }

    private static void RunTwins(int seed)
    {
        Random random = new(seed);
        RuleModelCheck steady = new(seed);
        RuleModelCheck loaded = new(seed);
        int told = 0;
        for (int step = 0; step < 400; step++)
        {
            steady.Step();
            loaded.Step();
            Assert.AreSequenceEqual(steady.Told.Skip(told), loaded.Told.Skip(told), $"Tick {step + 1} differs.");
            told = steady.Told.Count;
            if (random.Next(5) == 0)
            {
                loaded.SaveAndLoad();
            }
        }
        Assert.IsGreaterThan(1000, told, "Too little happened for a check.");
    }
}
