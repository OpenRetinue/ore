// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Tests;

[TestClass]
public sealed class RandomNumbersTests
{
    // What the reference implementation in C gives for the state 1, 2, 3, 4.
    [TestMethod]
    public void SequenceIsThatOfXoshiro256()
    {
        RandomNumbers numbers = new(new RandomState(1, 2, 3, 4));
        ulong[] expected =
        [
            11520, 0, 1509978240, 1215971899390074240, 1216172134540287360, 607988272756665600,
            16172922978634559625, 8476171486693032832, 10595114339597558777, 2904607092377533576,
        ];

        Assert.AreSequenceEqual(expected, expected.Select(_ => numbers.NextBits()));
    }

    // What the reference implementation in C gives for the seed 1234567.
    [TestMethod]
    public void StateIsMadeFromTheSeedBySplitMix64() =>
        Assert.AreEqual(
            new RandomState(6457827717110365317, 3203168211198807973, 9817491932198370423, 4593380528125082431),
            new RandomNumbers(1234567).State);

    [TestMethod]
    public void EveryNumberOfTheRangeIsAboutAsLikely()
    {
        RandomNumbers numbers = new(1);
        int[] counts = new int[7];
        for (int i = 0; i < 70_000; i++)
        {
            counts[numbers.Next(7)]++;
        }

        Assert.IsTrue(counts.All(count => count is > 9_600 and < 10_400), string.Join(", ", counts));
        Assert.IsTrue(Enumerable.Range(0, 1000).All(_ => numbers.NextDouble() is >= 0 and < 1));
        Assert.AreEqual(0, numbers.Next(1));
    }

    [TestMethod]
    public void AChoiceByWeightTakesOneNumberAlsoWithoutAnyWeight()
    {
        RandomNumbers numbers = new(1);
        RandomNumbers others = new(1);

        Assert.AreEqual(1, numbers.ChooseByWeight([0, 2, 0]));
        Assert.AreEqual(-1, numbers.ChooseByWeight([0, 0]));
        Assert.AreEqual(-1, numbers.ChooseByWeight([]));
        others.NextDouble();
        others.NextDouble();
        others.NextDouble();
        Assert.AreEqual(others.State, numbers.State);
    }
}
