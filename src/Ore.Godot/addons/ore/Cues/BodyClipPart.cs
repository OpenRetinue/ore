// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


#nullable enable

using System.Collections.Generic;
using Godot;
using Ore.Content;
using Ore.Presentation.Cues;
using Ore.Simulation.State;

namespace Ore.Godot;

/// <summary>Shows the clip of a cue on the <see cref="BodyModel"/> that is a child of the node of the body, such as for being struck, and repeats that of a
/// cue that lasts while the body stands, such as for a talk. A body that is busy or has no such clip shows nothing.</summary>
public sealed class BodyClipPart : ICuePart
{
    private readonly Dictionary<(EntityId Who, DefinitionId Cue), BodyModel> _lasting = [];

    public void Play(in CueTarget target, CueChannel channel)
    {
        if (channel.Name is { } clip)
        {
            FindModel(target.Node)?.React(clip);
        }
    }

    public void Begin(in CueTarget target, DefinitionId cue, CueChannel channel)
    {
        if (channel.Name is { } clip && FindModel(target.Node) is { } model)
        {
            model.Begin(cue, clip);
            _lasting[(target.Who, cue)] = model;
        }
    }

    public void Finish(EntityId who, DefinitionId cue, CueChannel channel)
    {
        if (_lasting.Remove((who, cue), out BodyModel? model) && GodotObject.IsInstanceValid(model))
        {
            model.Finish(cue);
        }
    }

    private static BodyModel? FindModel(Node? body)
    {
        if (body is null)
        {
            return null;
        }
        // GetChildren would make an array for each cue.
        int count = body.GetChildCount();
        for (int index = 0; index < count; index++)
        {
            if (body.GetChild(index) is BodyModel model)
            {
                return model;
            }
        }
        return null;
    }
}
