// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Runtime.CompilerServices;
using Godot;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ore.Godot.Tests;

[TestClass]
public sealed class FinalizersTests
{
    [GodotTestMethod]
    public void ObjectsThatHoldEachOtherAreAllLetGoOfWhichTakesSeveralRounds()
    {
        Assert.IsTrue(Finalizers.RunBeforeQuitting());
        double before = CountObjects();
        MakeChain(5);
        Assert.AreEqual(before + 5, CountObjects());

        Assert.IsFalse(Finalizers.RunBeforeQuitting(mostRounds: 1));
        Assert.IsGreaterThan(before, CountObjects(), "one round is not enough");

        Assert.IsTrue(Finalizers.RunBeforeQuitting());
        Assert.AreEqual(before, CountObjects());
    }

    private static double CountObjects() => Performance.GetMonitor(Performance.Monitor.ObjectCount);

    // Not inlined, so that none of them is still held by the test.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void MakeChain(int length)
    {
        Resource last = new();
        for (int index = 1; index < length; index++)
        {
            Resource holder = new();
            holder.SetMeta("holds", last);
            last = holder;
        }
    }
}
