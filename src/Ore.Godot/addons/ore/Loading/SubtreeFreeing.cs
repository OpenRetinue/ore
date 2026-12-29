// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics;
using Godot;

namespace Ore.Godot;

/// <summary>
/// Frees large subtrees, such as a region that was let go, a little in each frame. Taking a tree of many thousand nodes out at
/// once runs the exit of every node in one frame, and freeing them doubles that. Godot frees a tree only whole, so the subtree
/// stays where it is and its children leave one by one: a child whole, unless it has many children of its own, which then go
/// first. The root goes last. To disable a large tree at once costs as much, so that is spread too, and comes before the freeing.
/// </summary>
/// <remarks>A subtree handed over must be one that nothing reads any more. It keeps its name until the root goes, so a new one
/// that is to have the same name needs another, or Godot gives it one.</remarks>
public sealed class SubtreeFreeing
{
    private readonly Stack<Node> _freeing = new();

    // Roots that are not disabled yet, and the way down to where the first of them is, with the child that is next in each.
    private readonly Queue<Node> _active = new();
    private readonly Stack<(Node Node, int Next)> _path = new();
    private readonly TimeSpan _budget;
    private readonly int _mostNodes;

    /// <param name="budget">The time to spend in each <see cref="Step"/>. At least one node goes in each.</param>
    /// <param name="mostNodes">A child with more nodes than this below it has them disabled and freed first, so that no single change is a
    /// large one.</param>
    public SubtreeFreeing(TimeSpan budget, int mostNodes = 64)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(budget, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfNegative(mostNodes);
        _budget = budget;
        _mostNodes = mostNodes;
    }

    /// <summary>Whether anything is still being freed.</summary>
    public bool IsPending => _freeing.Count > 0;

    /// <summary>
    /// Starts to free <paramref name="root"/> and all under it. It is hidden at once, so that it does not go piece by piece in view, and Godot no longer
    /// tells its bodies of the mouse. Below a node that cannot be hidden, the first ones that can are.
    /// </summary>
    /// <remarks>
    /// One with at most <c>mostNodes</c> below it is also disabled at once. In a larger one that is in the tree, scripts go on and rays find bodies until
    /// <see cref="Step"/> has disabled them, a piece at a time, or until <see cref="RemoveAll"/>. A node below a disabled one that has a <see cref="Node.ProcessMode"/> of its own goes on until it is
    /// freed, and so does a body whose <see cref="CollisionObject3D.DisableMode"/> keeps it in physics.
    /// </remarks>
    public void Add(Node root)
    {
        ArgumentNullException.ThrowIfNull(root);
        Hide(root);
        if (root.IsInsideTree() && CountBelow(root, _mostNodes + 1) > _mostNodes)
        {
            _active.Enqueue(root);
        }
        else
        {
            Disable(root);
        }
        _freeing.Push(root);
    }

    /// <summary>Takes all that is still being freed out of the tree at once, however long that takes, so that no script of it goes on and no ray finds
    /// it. <see cref="Step"/> frees it as before.</summary>
    public void RemoveAll()
    {
        _active.Clear();
        _path.Clear();
        foreach (Node node in _freeing)
        {
            if (GodotObject.IsInstanceValid(node) && node.IsInsideTree())
            {
                node.GetParent().RemoveChild(node);
            }
        }
    }

    private static void Hide(Node node)
    {
        switch (node)
        {
            case Node3D spatial:
                spatial.Visible = false;
                break;
            case CanvasItem item:
                item.Visible = false;
                break;
            default:
                int children = node.GetChildCount();
                for (int index = 0; index < children; index++)
                {
                    Hide(node.GetChild(index));
                }
                break;
        }
    }

    /// <summary>Disables what is not disabled yet, and then frees nodes, until the budget of this frame is spent. At least one node is freed.</summary>
    public void Step()
    {
        long start = Stopwatch.GetTimestamp();
        while (TryDisableNext() && Stopwatch.GetElapsedTime(start) < _budget)
        {
        }
        FreeSome(start);
    }

    // From the first child on, since the freeing begins with the last. A node comes after all below it, and Godot does not go into those that are disabled already.
    private bool TryDisableNext()
    {
        while (true)
        {
            if (!_path.TryPop(out (Node Node, int Next) at))
            {
                if (!_active.TryDequeue(out Node? root))
                {
                    return false;
                }
                at = (root, 0);
            }
            if (!GodotObject.IsInstanceValid(at.Node))
            {
                continue;
            }
            if (at.Next >= at.Node.GetChildCount())
            {
                Disable(at.Node);
                return true;
            }
            _path.Push((at.Node, at.Next + 1));
            Node child = at.Node.GetChild(at.Next);
            if (CountBelow(child, _mostNodes + 1) > _mostNodes)
            {
                _path.Push((child, 0));
                continue;
            }
            Disable(child);
            return true;
        }
    }

    // Each node that Godot pauses resets the interpolation of all below it, also of what is disabled already, unless that is off.
    private static void Disable(Node node)
    {
        node.PhysicsInterpolationMode = Node.PhysicsInterpolationModeEnum.Off;
        node.ProcessMode = Node.ProcessModeEnum.Disabled;
    }

    private void FreeSome(long start)
    {
        bool freed = false;
        do
        {
            if (!_freeing.TryPeek(out Node? top))
            {
                return;
            }
            // Whoever holds the parent may have freed it, such as with the scene of the game.
            if (!GodotObject.IsInstanceValid(top))
            {
                _freeing.Pop();
                continue;
            }
            int count = top.GetChildCount();
            if (count == 0)
            {
                _freeing.Pop();
                top.GetParent()?.RemoveChild(top);
                top.Free();
                freed = true;
                continue;
            }
            Node child = top.GetChild(count - 1);
            if (CountBelow(child, _mostNodes + 1) > _mostNodes)
            {
                _freeing.Push(child);
                continue;
            }
            top.RemoveChild(child);
            child.Free();
            freed = true;
        }
        while (!freed || Stopwatch.GetElapsedTime(start) < _budget);
    }

    // No further than to the limit, since a scene can have thousands.
    private static int CountBelow(Node node, int limit)
    {
        int children = node.GetChildCount();
        int count = children;
        for (int index = 0; index < children && count < limit; index++)
        {
            count += CountBelow(node.GetChild(index), limit - count);
        }
        return count;
    }
}
