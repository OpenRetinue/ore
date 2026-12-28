// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Ore.Presentation.Selecting;

namespace Ore.Presentation.Tests.Selecting;

[TestClass]
public sealed class PressTrackerTests
{
    private static readonly Vector2 Start = new(100, 100);

    private readonly PressTracker _press = new(dragPixels: 5, holdSeconds: 0.3f);

    [TestMethod]
    public void SlowDragIsADragAndStaysOneNearItsStart()
    {
        _press.Press(Start);
        for (int x = 1; x <= 5; x++)
        {
            _press.Move(Start + new Vector2(x, 0));
            Assert.AreEqual(PressKind.Click, _press.Kind);
        }
        _press.Move(Start + new Vector2(6, 0));
        Assert.AreEqual(PressKind.Drag, _press.Kind);

        _press.Advance(1);
        Assert.IsTrue(_press.TryRelease(Start, out PressKind kind));
        Assert.AreEqual(PressKind.Drag, kind);
    }

    [TestMethod]
    public void HeldPressStaysHeldWhenThePointerMovesOn()
    {
        _press.Press(Start);
        _press.Advance(0.2f);
        Assert.AreEqual(PressKind.Click, _press.Kind);
        _press.Advance(0.2f);
        _press.Move(Start + new Vector2(50, 0));

        Assert.AreEqual(PressKind.Hold, _press.Kind);
        Assert.AreEqual(Start + new Vector2(50, 0), _press.Position);
    }

    [TestMethod]
    public void FastDragThatEndsFarAwayIsNoClickAndTheNextPressStartsAnew()
    {
        _press.Press(Start);
        Assert.IsTrue(_press.TryRelease(Start + new Vector2(0, 80), out PressKind kind));
        Assert.AreEqual(PressKind.Drag, kind);

        _press.Press(Start);
        Assert.IsTrue(_press.TryRelease(Start, out kind));
        Assert.AreEqual(PressKind.Click, kind);
    }

    [TestMethod]
    public void CancelledPressDoesNothingWhenTheButtonGoesUp()
    {
        _press.Press(Start);
        _press.Cancel();
        _press.Move(Start + new Vector2(50, 0));

        Assert.IsFalse(_press.TryRelease(Start, out _));
    }
}
