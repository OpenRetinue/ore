// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;

namespace Ore.Presentation.Bodies;

/// <summary>A bone that turns when a body looks at something.</summary>
[ShortForm("bone")]
public sealed record GazeBone
{
    /// <summary>The name of the bone in the model.</summary>
    public required string Bone { get; init; }

    /// <summary>How much it turns of what is left once the bones before it have turned, from 0 to 1, or null for that of its part.</summary>
    public float? Share { get; init; }

    /// <summary>How far it turns to each side at most, in radians, or null for that of its part.</summary>
    public float? YawRadians { get; init; }

    /// <summary>How far it turns up and down at most, in radians, or null for that of its part.</summary>
    public float? PitchRadians { get; init; }

    internal GazeBone Or(float share, float yaw, float pitch) =>
        this with { Share = Share ?? share, YawRadians = YawRadians ?? yaw, PitchRadians = PitchRadians ?? pitch };
}

/// <summary>The bones with which a body looks at something, each below the one before it.</summary>
public sealed record GazeDefinition
{
    private const int MostSeconds = 2;

    // In radians. Further round the shorter way to the target changes sides.
    private const float FurthestToSide = 2.1f;

    /// <summary>The chest, which carries the arms, or null if it does not turn.</summary>
    public GazeBone? Chest { get; init; }

    /// <summary>The neck, or null if it does not turn.</summary>
    public GazeBone? Neck { get; init; }

    /// <summary>The head. In the rest pose of the model it looks to where the body faces.</summary>
    public required GazeBone Head { get; init; }

    /// <summary>The eyes, which look ahead in the rest pose as the head does.</summary>
    public IReadOnlyList<GazeBone> Eyes { get; init; } = [];

    /// <summary>How many seconds the head, the neck and the chest wait before they turn to another target. The eyes do not wait.</summary>
    public float WaitSeconds { get; init; } = 0.15f;

    /// <summary>How many seconds the head is behind a target that moves evenly. With more it sets off and arrives more softly.</summary>
    public float LagSeconds { get; init; } = 0.25f;

    /// <summary>How far the head turns in a second at most, so that a large turn takes longer than a small one.</summary>
    public float MostRadiansPerSecond { get; init; } = 3;

    /// <summary>How far to the side of the body a target is let go, in radians. It is taken up again a little before that.</summary>
    public float LetsGoRadians { get; init; } = 1.75f;

    /// <summary>Finds what is wrong with it.</summary>
    internal IEnumerable<DefinitionFault> FindFaults()
    {
        if (!(WaitSeconds is >= 0 and <= MostSeconds))
        {
            yield return new DefinitionFault("$.gaze.waitSeconds", $"A head waits from 0 to {MostSeconds} seconds.");
        }
        if (!(LagSeconds is >= 0 and <= MostSeconds))
        {
            yield return new DefinitionFault("$.gaze.lagSeconds", $"A head is from 0 to {MostSeconds} seconds behind.");
        }
        if (!(MostRadiansPerSecond > 0 && float.IsFinite(MostRadiansPerSecond)))
        {
            yield return new DefinitionFault("$.gaze.mostRadiansPerSecond", "A head turns by more than 0 radians in a second.");
        }
        if (!(LetsGoRadians is > 0 and <= FurthestToSide))
        {
            yield return new DefinitionFault("$.gaze.letsGoRadians", $"A head lets go at more than 0 radians to the side and at most at {FurthestToSide}.");
        }
        foreach ((string path, GazeBone? bone) in new[] { ("chest", Chest), ("neck", Neck), ("head", Head) }.Concat(Eyes.Select(static (eye, index) => ($"eyes[{index}]", (GazeBone?)eye))))
        {
            if (bone is null)
            {
                continue;
            }
            if (bone.Share is { } share && !(share is >= 0 and <= 1))
            {
                yield return new DefinitionFault($"$.gaze.{path}", $"The share of '{bone.Bone}' is from 0 to 1.");
            }
            if (!IsAngle(bone.YawRadians, MathF.PI) || !IsAngle(bone.PitchRadians, MathF.PI / 2))
            {
                yield return new DefinitionFault($"$.gaze.{path}", $"'{bone.Bone}' turns by 0 radians or more, to a side by at most half a turn and up and down by at most a quarter.");
            }
        }
    }

    private static bool IsAngle(float? radians, float most) => radians is not { } angle || (angle >= 0 && angle <= most);
}
