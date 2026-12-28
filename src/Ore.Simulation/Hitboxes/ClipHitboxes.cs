// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;

namespace Ore.Simulation.Hitboxes;

/// <summary>The boxes in which projectiles and areas reach a creature while it plays its clips, in place of the one <see cref="Hitbox"/> of its kind. A tool measures them from the model.</summary>
public sealed record ClipHitboxes : IDefinition
{
    /// <inheritdoc/>
    public required DefinitionId Id { get; init; }

    /// <summary>All clips of the model by name, also those without boxes, so that whoever finds which one is played knows them all.</summary>
    public required IReadOnlyDictionary<string, HitboxClip> Clips { get; init; }

    internal static IEnumerable<DefinitionFault> FindFaults(ClipHitboxes hitboxes)
    {
        foreach ((string name, HitboxClip clip) in hitboxes.Clips)
        {
            if (!(clip.Seconds > 0 && float.IsFinite(clip.Seconds)))
            {
                yield return new($"$.clips.{name}.seconds", "A clip lasts for more than 0 seconds.");
            }
            float before = float.NegativeInfinity;
            for (int index = 0; index < clip.Boxes.Count; index++)
            {
                HitboxMoment box = clip.Boxes[index];
                if (box.At is not (>= 0 and <= 1) || box.At <= before)
                {
                    yield return new($"$.clips.{name}.boxes[{index}].at", "It is a share of the clip from 0 to 1, and later than the one before.");
                }
                before = box.At;
                if (!(box.Size.X > 0 && box.Size.Y > 0 && box.Size.Z > 0))
                {
                    yield return new($"$.clips.{name}.boxes[{index}].size", "Each side of a hitbox is above 0.");
                }
            }
        }
    }
}

/// <summary>A clip and the boxes of the creature in it.</summary>
public sealed record HitboxClip
{
    /// <summary>How long the clip is.</summary>
    public required float Seconds { get; init; }

    /// <summary>The boxes in the order of their times. Between two of them the size and the offset are blended, and one alone holds for the whole clip. Without any the hitbox of the kind
    /// holds.</summary>
    public IReadOnlyList<HitboxMoment> Boxes { get; init; } = [];
}

/// <summary>Where a creature can be struck at a moment of a clip.</summary>
public sealed record HitboxMoment
{
    /// <summary>The share of the clip that has been played, from 0 to 1.</summary>
    public float At { get; init; }

    /// <inheritdoc cref="Hitbox.Size"/>
    public required Vector3 Size { get; init; }

    /// <inheritdoc cref="Hitbox.Offset"/>
    public BodyOffset? Offset { get; init; }
}

/// <summary>Which <see cref="ClipHitboxes"/> a kind of creature has, and how large it is beside the model that they were measured from.</summary>
[ShortForm("what")]
public sealed record ScaledClipHitboxes
{
    /// <summary>The boxes.</summary>
    public required DefinitionReference<ClipHitboxes> What { get; init; }

    /// <summary>What the size and the offset of each box are multiplied by, above 0. The hitbox of the kind stays as it is written.</summary>
    public float Scale { get; init; } = 1;
}
