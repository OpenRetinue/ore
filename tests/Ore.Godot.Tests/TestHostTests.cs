// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ore.Godot.Tests;

[TestClass]
public sealed class TestHostTests
{
    [TestInitialize]
    public async Task InitializeRunsOnTheMainThread() => await AssertMainThreadAcrossProcessFramesAsync();

    [TestCleanup]
    public async Task CleanupRunsOnTheMainThread() => await AssertMainThreadAcrossProcessFramesAsync();

    [GodotTestMethod]
    public async Task TestRunsOnTheMainThread() => await AssertMainThreadAcrossProcessFramesAsync();

    [GodotTestMethod]
    public void AnExceptionThatGodotLogsIsFoundWhileTheWatchIsInTheTree()
    {
        Assert.IsEmpty(TestHost.Exceptions.Found);
        var tree = (SceneTree)Engine.GetMainLoop();
        LoggedExceptions watch = new();
        tree.Root.AddChild(watch);

        GD.PushError("System.InvalidOperationException: logged on purpose by a test");
        tree.Root.RemoveChild(watch);
        GD.PushError("System.InvalidOperationException: logged on purpose by a test");
        GD.PushError("not an exception");

        Assert.HasCount(1, watch.Found);
        watch.Free();
        Assert.HasCount(2, TestHost.Exceptions.TakeAll());
    }

    private static async Task AssertMainThreadAcrossProcessFramesAsync()
    {
        Assert.AreEqual(OS.GetMainThreadId(), OS.GetThreadCallerId());

        var tree = (SceneTree)Engine.GetMainLoop();
        var firstProcessFrame = Engine.GetProcessFrames();
        await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);

        Assert.IsGreaterThan(firstProcessFrame, Engine.GetProcessFrames());
        Assert.AreEqual(OS.GetMainThreadId(), OS.GetThreadCallerId());
    }
}
