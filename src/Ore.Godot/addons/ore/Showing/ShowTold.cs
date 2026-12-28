// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


#nullable enable

using System;
using Godot;
using Ore.Simulation.State;

namespace Ore.Godot;

/// <summary>Tells the handlers of the host that a node appeared or went, and knows that it is doing so, for the host does not show another world
/// meanwhile. It also takes away the nodes that went.</summary>
internal sealed class ShowTold
{
    public bool IsTelling { get; private set; }

    // A handler that throws does not stop the others, or the show.
    public void Tell(Action<EntityId, Node3D>? happened, EntityId id, Node3D node)
    {
        if (happened is null)
        {
            return;
        }
        bool was = IsTelling;
        IsTelling = true;
        foreach (Action<EntityId, Node3D> handler in Delegate.EnumerateInvocationList(happened))
        {
            try
            {
                handler(id, node);
            }
            catch (Exception error)
            {
                GD.PushError(error.ToString());
            }
        }
        IsTelling = was;
    }

    /// <summary>Whether a node is still where the host put it. A game that keeps one gives it another parent.</summary>
    public static bool IsHeld(Node root, Node3D node) => GodotObject.IsInstanceValid(node) && node.GetParent() == root;

    /// <summary>Tells that a node goes and frees it, unless a game keeps it.</summary>
    public void Remove(Node root, EntityId id, Node3D node, Action<EntityId, Node3D>? went)
    {
        if (IsHeld(root, node))
        {
            Tell(went, id, node);
            // A handler may have given the node another parent or freed it.
            FreeUnlessTaken(root, node);
        }
    }

    public static void FreeUnlessTaken(Node root, Node3D node)
    {
        if (IsHeld(root, node))
        {
            node.QueueFree();
        }
    }
}
