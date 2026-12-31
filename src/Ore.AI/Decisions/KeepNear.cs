// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation;
using Ore.Simulation.Movement;
using Ore.Simulation.State;

namespace Ore.AI.Decisions;

/// <summary>Goes back to where the actor belongs, see <see cref="DecisionContext.TryGetAnchor"/>: to their place in the formation if they
/// follow a leader who has one, else near whom they guard, or home. Content calls it <c>ai:keep-near</c>.</summary>
/// <remarks>A list can have it twice: near the top for breaking off, with a large distance, and at the end for following, with a small
/// one. Whoever lets go of a target goes back at any distance, and does not attack on the way if this is further up than the attack.
/// </remarks>
/// <param name="Distance">How far away they may be, in metres.</param>
/// <param name="Speed">In metres per second.</param>
public sealed record KeepNear(float Distance, float Speed) : ChoiceSettings
{
    /// <summary>How near they go to whom they guard, or to their home, in metres.</summary>
    public float Within { get; init; } = 1.5f;

    /// <summary>The <see cref="Walk.Precedence"/> of the way back. Above 0, it pushes aside whoever stands and may be moved.</summary>
    public int Precedence { get; init; }

    /// <summary>The seconds after which they decide again once the one whom they follow sets out or stops, for each member of their group before
    /// them, and up to as many more, drawn each time. While that one walks, the end of their walk counts in place of where they are. Null
    /// lets everybody wait for the next decision.</summary>
    public float? SecondsPerRank { get; init; }

    /// <summary>How near a place they stay where they are once they stand. The walk ends a little before its goal.</summary>
    internal float ContentWithin => Math.Max(LeastWithin, Distance);

    internal float LeastWithin => Within + 0.1f;

    /// <inheritdoc/>
    protected internal override string? FindFault() =>
        !(Distance >= 0 && float.IsFinite(Distance)) ? "'distance' is 0 or more, and finite"
        : !(Speed > 0 && float.IsFinite(Speed)) ? "'speed' is above 0, and finite"
        : !(Within >= 0 && float.IsFinite(Within)) ? "'within' is 0 or more, and finite"
        : SecondsPerRank is { } seconds && !(seconds >= 0 && float.IsFinite(seconds)) ? "'secondsPerRank' is 0 or more, and finite"
        : null;
}
