// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Runtime;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Ore.Presentation.Loading;

namespace Ore.Presentation.Tests.Loading;

[TestClass]
public sealed class WithoutCollectionsTests
{
    [TestMethod]
    [DoNotParallelize]
    public void CollectorIsFreeAgainAfterALoadThatThrows()
    {
        GCLatencyMode during = default;

        Assert.ThrowsExactly<InvalidDataException>(() => WithoutCollections.Run<int>(50_000_000, () =>
        {
            during = GCSettings.LatencyMode;
            throw new InvalidDataException();
        }));

        Assert.AreEqual(GCLatencyMode.NoGCRegion, during);
        Assert.AreNotEqual(GCLatencyMode.NoGCRegion, GCSettings.LatencyMode);
    }

    [TestMethod]
    [DoNotParallelize]
    public void LoadThatNeedsMoreThanTheSizeGoesOn()
    {
        int made = WithoutCollections.Run(1_000_000, static () => Enumerable.Range(0, 3000).Sum(static _ => new byte[100_000].Length));

        Assert.AreEqual(300_000_000, made);
    }
}
