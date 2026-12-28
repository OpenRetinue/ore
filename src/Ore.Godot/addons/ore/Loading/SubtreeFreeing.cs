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
/// first. The root goes last.
/// </summary>
/// <remarks>A subtree handed over must be one that nothing reads any more. It keeps its name until the root goes, so a new one
/// that is to have the same name needs another, or Godot gives it one.</remarks>
public sealed class SubtreeFreeing
{
    private readonly Stack<Node> _freeing = new();
    private readonly TimeSpan _budget;
    private readonly int _mostNodes;

    /// <param name="budget">The time to spend in each <see cref="Step"/>. At least one node goes in each.</param>
    /// <param name="mostNodes">A child with more nodes than this below it has them freed first, so that no single removal is a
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
    /// Starts to free <paramref name="root"/> and all under it. It stops processing at once, which also takes its bodies out of
    /// physics, so that no ray finds them any more, and it is hidden, so that it does not go piece by piece in view. Below a node that cannot be
    /// hidden, the first ones that can are.
    /// </summary>
    public void Add(Node root)
    {
        ArgumentNullException.ThrowIfNull(root);
        root.ProcessMode = Node.ProcessModeEnum.Disabled;
        Hide(root);
        _freeing.Push(root);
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

    /// <summary>Frees nodes until the budget of this frame is spent.</summary>
    public void Step()
    {
        long start = Stopwatch.GetTimestamp();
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
