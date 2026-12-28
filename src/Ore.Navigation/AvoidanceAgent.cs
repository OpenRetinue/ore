// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;

namespace Ore.Navigation;

/// <summary>A walker, as the others see it.</summary>
public readonly record struct AvoidanceAgent
{
    /// <summary>Where it is, in metres.</summary>
    public required Vector3 Position { get; init; }

    /// <summary>In metres.</summary>
    public required float Radius { get; init; }

    /// <summary>
    /// How hard it is to push. Of an overlap each of the two walks off the share that the weight of the other has in
    /// both. Without it, the square of the radius counts.
    /// </summary>
    public float? Weight { get; init; }

    /// <summary>How it moved in the last step, in metres per second. Save it with the walker.</summary>
    public required Vector3 Velocity { get; init; }

    /// <summary>Where it would go if nobody were in the way, in metres per second.</summary>
    public required Vector3 WantedVelocity { get; init; }

    /// <summary>
    /// Whether the walker that is told of it makes way for it. That one walks off the whole of an overlap, whatever the two
    /// weigh, and if it stands, to the side, see <see cref="Avoidance.TryFindWaysAside"/>.
    /// </summary>
    public bool HasPrecedence { get; init; }

    /// <summary>
    /// Whether nobody may push it aside or through it, such as somebody who fights or is held. Somebody without it is
    /// pushed aside only if the game asks for its velocity too. If the game does not, others can get through it.
    /// </summary>
    public bool KeepsPlace { get; init; }
}
