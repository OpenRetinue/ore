// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ore.Godot.Tests;

[TestClass]
public sealed class SubtreeFreeingTests
{
    private readonly SceneTree _tree = (SceneTree)Engine.GetMainLoop();

    [GodotTestMethod]
    public void ItFreesOneNodeAFrameWithoutBudgetAndTheRootLast()
    {
        Node3D root = Tree(children: 3, grandchildren: 2);
        SubtreeFreeing freeing = new(TimeSpan.Zero);

        freeing.Add(root);
        Assert.IsFalse(root.Visible);
        Assert.AreEqual(Node.ProcessModeEnum.Disabled, root.ProcessMode);
        int frames = 0;
        while (freeing.IsPending)
        {
            Assert.IsTrue(GodotObject.IsInstanceValid(root));
            freeing.Step();
            frames++;
        }

        Assert.AreEqual(4, frames);
        Assert.IsFalse(GodotObject.IsInstanceValid(root));
    }

    [GodotTestMethod]
    public void ALargeTreeIsHiddenAtOnceAndDisabledAPieceAFrame()
    {
        Node3D root = Tree(children: 5, grandchildren: 2);
        Node[] children = [.. root.GetChildren()];
        SubtreeFreeing freeing = new(TimeSpan.Zero, mostNodes: 2);

        freeing.Add(root);
        Assert.IsFalse(root.Visible);
        Assert.IsTrue(children[0].CanProcess());

        freeing.Step();
        Assert.IsFalse(children[0].GetChild(0).CanProcess());
        Assert.IsTrue(children[1].CanProcess());
        Assert.IsFalse(GodotObject.IsInstanceValid(children[4]));
        freeing.Step();
        Assert.IsFalse(children[1].CanProcess());
        Assert.IsTrue(root.CanProcess());
        while (freeing.IsPending)
        {
            freeing.Step();
        }
        Assert.IsFalse(GodotObject.IsInstanceValid(root));
    }

    [GodotTestMethod]
    public void ALargeChildGivesUpItsChildrenFirst()
    {
        Node3D root = Tree(children: 1, grandchildren: 5);
        Node large = root.GetChild(0);
        SubtreeFreeing freeing = new(TimeSpan.Zero, mostNodes: 3);

        freeing.Add(root);
        freeing.Step();

        Assert.IsTrue(GodotObject.IsInstanceValid(large));
        Assert.AreEqual(4, large.GetChildCount());
        while (freeing.IsPending)
        {
            freeing.Step();
        }
        Assert.IsFalse(GodotObject.IsInstanceValid(large));
    }

    [GodotTestMethod]
    public void AChildIsLargeByAllThatIsBelowIt()
    {
        Node3D root = new();
        root.AddChild(Tree(children: 3, grandchildren: 3, isInTree: false));
        _tree.Root.AddChild(root);
        SubtreeFreeing freeing = new(TimeSpan.Zero, mostNodes: 10);

        freeing.Add(root);
        freeing.Step();

        Assert.AreEqual(2, root.GetChild(0).GetChildCount());
        root.Free();
        freeing.Step();
        Assert.IsFalse(freeing.IsPending);
    }

    [GodotTestMethod]
    public void WhatLiesBelowAPlainNodeIsHiddenAtOnce()
    {
        Node root = new(), group = new();
        Node3D rock = new();
        root.AddChild(group);
        group.AddChild(rock);
        _tree.Root.AddChild(root);
        SubtreeFreeing freeing = new(TimeSpan.Zero);

        freeing.Add(root);

        Assert.IsFalse(rock.Visible);
        root.Free();
    }

    [GodotTestMethod]
    public void ALargeTreeIsFreedWithoutAnObjectForEachNode()
    {
        // The nodes of a copy have no objects in C# yet, like those of a scene that was loaded.
        Node3D original = Tree(children: 1000, grandchildren: 2, isInTree: false);
        Node root = original.Duplicate();
        original.Free();
        _tree.Root.AddChild(root);
        SubtreeFreeing freeing = new(TimeSpan.Zero);
        long before = GC.GetAllocatedBytesForCurrentThread();

        freeing.Add(root);
        while (freeing.IsPending)
        {
            freeing.Step();
        }

        Assert.IsLessThan(10_000L, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.IsFalse(GodotObject.IsInstanceValid(root));
    }

    private Node3D Tree(int children, int grandchildren, bool isInTree = true)
    {
        Node3D root = new();
        for (int child = 0; child < children; child++)
        {
            Node3D added = new();
            root.AddChild(added);
            for (int grandchild = 0; grandchild < grandchildren; grandchild++)
            {
                added.AddChild(new Node3D());
            }
        }
        if (isInTree)
        {
            _tree.Root.AddChild(root);
        }
        return root;
    }
}
