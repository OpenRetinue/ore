// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Commands;

/// <summary>That a command moves somebody, see <see cref="GameCommands.AddMovement"/>.</summary>
/// <param name="Who">The parameter for whom it moves.</param>
/// <param name="To">The parameter for where they are in the end.</param>
/// <param name="Kind">How they get there.</param>
public sealed record CommandMovement(string Who, string To, MovementKind Kind);

/// <summary>How a command moves somebody.</summary>
public enum MovementKind
{
    /// <summary>They are there at once, as with <c>put</c>.</summary>
    AtOnce,

    /// <summary>They are on their way for as long as <see cref="GameCommands.AddEffectTime"/> says, as with <c>jump</c>.</summary>
    InItsOwnTime,

    /// <summary>They walk by a <see cref="Orders.MoveTo"/>, as with <c>walk</c>, so there may be no way. The command has a parameter <c>seconds</c> for how long they take, with which a timeline has them arrive in time.</summary>
    Walk,
}
