// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Ore.Content;
using Ore.Presentation.Bodies;

namespace Ore.Godot;

/// <summary>Puts what a body holds in the bones of its model.</summary>
/// <param name="skeleton">The skeleton of the model.</param>
/// <param name="make">Makes the node of an item by its id, or null if it is not to be seen.</param>
internal sealed class HeldThings(Skeleton3D skeleton, Func<DefinitionId, Node3D?> make)
{
    private readonly List<BoneAttachment3D> _attachments = [];

    /// <summary>Shows these in place of those before, each in the bone that the stance names for a mark of it.</summary>
    public void Hold(IReadOnlyList<HeldThing> held, BodyStance stance)
    {
        foreach (BoneAttachment3D old in _attachments.Where(GodotObject.IsInstanceValid))
        {
            old.QueueFree();
        }
        _attachments.Clear();
        HashSet<string> taken = [];
        foreach (HeldThing thing in held)
        {
            string? bone = stance.FindHold(thing.Marks);
            if (bone is null || skeleton.FindBone(bone) < 0 || taken.Contains(bone) || Make(thing.Item) is not { } node)
            {
                continue;
            }
            taken.Add(bone);
            BoneAttachment3D attachment = new() { Name = "Holds " + bone, BoneName = bone };
            skeleton.AddChild(attachment);
            attachment.AddChild(node);
            _attachments.Add(attachment);
        }
    }

    private Node3D? Make(DefinitionId item)
    {
        try
        {
            return make(item);
        }
        catch (Exception error)
        {
            GD.PushError(error.ToString());
            return null;
        }
    }
}
