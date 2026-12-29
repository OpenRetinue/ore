// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using System;
using System.IO;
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
    private static readonly StringName AddMethod = "add", StepMethod = "step", RemoveAllMethod = "remove_all";

    // In GDScript, which makes no object for the garbage collector of each node that it looks at.
    private readonly GodotObject _walk;
    private readonly Variant[] _budget;

    /// <param name="budget">The time to spend in each <see cref="Step"/>. At least one node goes in each.</param>
    /// <param name="mostNodes">A child with more nodes than this below it has them disabled and freed first, so that no single change is a
    /// large one.</param>
    public SubtreeFreeing(TimeSpan budget, int mostNodes = 64)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(budget, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfNegative(mostNodes);
        _budget = [(long)budget.TotalMicroseconds];
        using StreamReader source = new(typeof(SubtreeFreeing).Assembly.GetManifestResourceStream("Ore.Godot.subtree_freeing.gd")!);
        using GDScript script = new() { SourceCode = source.ReadToEnd() };
        if (script.Reload() is not Error.Ok and var error)
        {
            throw new InvalidOperationException($"subtree_freeing.gd does not compile ({error}). The log of Godot names the line.");
        }
        _walk = script.New(mostNodes).AsGodotObject();
    }

    /// <summary>Whether anything is still being freed.</summary>
    public bool IsPending { get; private set; }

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
        _walk.Call(AddMethod, root);
        IsPending = true;
    }

    /// <summary>Takes all that is still being freed out of the tree at once, however long that takes, so that no script of it goes on and no ray finds
    /// it. <see cref="Step"/> frees it as before.</summary>
    public void RemoveAll() => _walk.Call(RemoveAllMethod);

    /// <summary>Disables what is not disabled yet, and then frees nodes, until the budget of this frame is spent. At least one node is freed.</summary>
    public void Step()
    {
        if (!IsPending)
        {
            return;
        }
        Variant isLeft = _walk.Call(StepMethod, _budget);
        // An error in GDScript ends the call without a result and does not throw. What is left can still be freed by the next call.
        if (isLeft.VariantType == Variant.Type.Nil)
        {
            throw new InvalidOperationException("A node could not be freed. The log of Godot names the error.");
        }
        IsPending = isLeft.AsBool();
    }
}
