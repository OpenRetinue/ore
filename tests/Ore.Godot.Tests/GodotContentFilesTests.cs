// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Ore.Content;
using Ore.Simulation.Facts;
using Ore.Simulation.Setup;

namespace Ore.Godot.Tests;

[TestClass]
public sealed class GodotContentFilesTests
{
    [GodotTestMethod]
    public void FilesOfTheProjectAreFoundReadAndListedAtAnyDepth()
    {
        GodotContentFiles files = new();

        Assert.IsTrue(files.Exists("TestHost.tscn"));
        Assert.IsFalse(files.Exists("Nothing.tscn"));
        StringAssert.StartsWith(files.ReadText("TestHost.tscn"), "[gd_scene");
        CollectionAssert.Contains(files.List("addons").ToList(), "addons/ore/Picking/GroundPicker.cs");
        Assert.IsEmpty(files.List("nothing"));
        Assert.Throws<IOException>(() => files.ReadText("Nothing.tscn"));
    }

    [GodotTestMethod]
    [DataRow(new byte[] { 0xEF, 0xBB, 0xBF, 0xC3, 0xA4 }, "ä")]
    [DataRow(new byte[] { }, "")]
    [DataRow(new byte[] { 0x61, 0xE4 }, null)]
    public void TextIsStrictlyUtf8WithoutAByteOrderMark(byte[] bytes, string? text)
    {
        string name = Path.GetRandomFileName(), full = ProjectSettings.GlobalizePath("res://" + name);
        File.WriteAllBytes(full, bytes);
        try
        {
            if (text is null)
            {
                Assert.Contains(name, Assert.ThrowsExactly<IOException>(() => new GodotContentFiles().ReadText(name)).Message);
            }
            else
            {
                Assert.AreEqual(text, new GodotContentFiles().ReadText(name));
            }
        }
        finally
        {
            File.Delete(full);
        }
    }

    [GodotTestMethod]
    public async Task GameIsBuiltOnAWorkerWhileTheMainThreadLearnsHowFarItIs()
    {
        int main = System.Environment.CurrentManagedThreadId;
        int builder = main;
        List<LoadProgress> told = [];
        Progress<LoadProgress> progress = new(one =>
        {
            Assert.AreEqual(main, System.Environment.CurrentManagedThreadId);
            told.Add(one);
        });
        GameSetup setup = new(new GodotContentFiles(), "TestContent/facts");
        setup.AddLastStep(() =>
        {
            builder = System.Environment.CurrentManagedThreadId;
            return [];
        });

        Assert.IsTrue(await Task.Run(() => setup.TryBuild(out _, out _, progress)));
        SceneTree tree = (SceneTree)Engine.GetMainLoop();
        await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);

        Assert.AreNotEqual(main, builder);
        Assert.AreEqual(FactType.Number, setup.Facts["gold"].Type);
        Assert.AreEqual(new LoadProgress(LoadStage.Finish, 2, 2) { Part = "commands" }, told[^1] with { PartTook = default, Took = default, InGame = default });
    }
}
