// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ore.Godot.Tests;

[TestClass]
public sealed class GamePauseTests : IDisposable
{
    private readonly SceneTree _tree = (SceneTree)Engine.GetMainLoop();
    private readonly GamePause _pause;
    private int _changes;

    public GamePauseTests()
    {
        _pause = new(_tree);
        _pause.Changed += () => _changes++;
    }

    public void Dispose() => _tree.Paused = false;

    [GodotTestMethod]
    public void ItGoesOnOnlyWhenTheLastHoldIsReleasedInAnyOrder()
    {
        IDisposable first = _pause.Hold();
        IDisposable second = _pause.Hold();
        first.Dispose();
        first.Dispose();
        Assert.IsTrue(_tree.Paused);
        second.Dispose();
        Assert.IsFalse(_tree.Paused);
        Assert.AreEqual(2, _changes);
    }

    [GodotTestMethod]
    public void ThePauseOfThePlayerOutlastsAHold()
    {
        IDisposable hold = _pause.Hold();
        _pause.IsPausedByPlayer = true;
        hold.Dispose();
        Assert.IsTrue(_tree.Paused);
        Assert.AreEqual(1, _changes);
        _pause.IsPausedByPlayer = false;
        Assert.IsFalse(_tree.Paused);
    }

    [GodotTestMethod]
    public void ClearingEndsAllAndAnOldHoldDoesNothing()
    {
        IDisposable old = _pause.Hold();
        _pause.IsPausedByPlayer = true;
        _pause.Clear();
        Assert.IsFalse(_tree.Paused);
        using IDisposable hold = _pause.Hold();
        old.Dispose();
        Assert.IsTrue(_tree.Paused);
    }
}
