// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;

namespace Ore.Presentation.Bodies;

/// <summary>The arms with which a body reaches for something. In the rest pose of the model they hang or are spread, with the palms to the body or to the ground.</summary>
public sealed record ArmsDefinition
{
    /// <summary>The left arm, or null if it does not reach.</summary>
    public ArmBones? Left { get; init; }

    /// <summary>The right arm, or null if it does not reach.</summary>
    public ArmBones? Right { get; init; }

    /// <summary>Finds the arm of a side, or null.</summary>
    public ArmBones? Of(BodySide side) => side == BodySide.Left ? Left : Right;

    internal IEnumerable<DefinitionFault> FindFaults()
    {
        if (Left is null && Right is null)
        {
            yield return new DefinitionFault("$.arms", "It has 'left', 'right' or both.");
        }
        foreach ((string side, ArmBones? arm) in new[] { ("left", Left), ("right", Right) })
        {
            if (arm is not null && (arm.Upper == arm.Lower || arm.Lower == arm.Hand || arm.Upper == arm.Hand))
            {
                yield return new DefinitionFault($"$.arms.{side}", "'upper', 'lower' and 'hand' are three bones, each below the one before it.");
            }
        }
    }
}

/// <summary>The bones of an arm, each below the one before it, also over some between them.</summary>
public sealed record ArmBones
{
    /// <summary>The bone from the shoulder to the elbow.</summary>
    public required string Upper { get; init; }

    /// <summary>The bone from the elbow to the wrist.</summary>
    public required string Lower { get; init; }

    /// <summary>The bone of the hand, which begins at the wrist.</summary>
    public required string Hand { get; init; }
}
