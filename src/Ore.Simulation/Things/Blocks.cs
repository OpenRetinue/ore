// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Simulation.Rules;

namespace Ore.Simulation.Things;

/// <summary>Lets a volume close the way, such as a wall that can be broken, or a door in some positions of its <see cref="Mechanism"/>, or a body the ground
/// below it, such as a crate, so that paths lead around it, and sight past it. Content calls it <c>things:blocks</c>.</summary>
/// <remarks>The way is free as soon as it begins to open, and closed once it has finished closing. It does not begin to close while somebody
/// stands in it, and waits for them. If somebody is there when it arrives, it goes back. Whoever is <see cref="Movement.BodyBlocking.NotInTheWay"/>
/// does not count, and can walk out of it once it is closed. Nor does a body count that closes the ground where it stands by a rule such as this one.
/// While its owner is dead the way is free. Whoever stands in it when the owner comes back to life is closed in. A
/// body closes the ground and sight while it stands and is in the way of others. It waits for nobody.</remarks>
/// <param name="In">The positions in which the way is closed, or null for all of them, also without a mechanism.</param>
public sealed record Blocks(IReadOnlyList<string>? In = null) : RuleParameters
{
    /// <summary>Whether it stops those who walk.</summary>
    public bool Ground { get; init; } = true;

    /// <summary>Whether it hides what is behind it, or null for a volume that does and a body that does not. Whoever looks from inside a volume sees nothing either, and from inside the box of a body they see out.</summary>
    public bool? Sight { get; init; }

    /// <summary>Whether it stops shots, or null for a volume that does if it hides. A body cannot say it, and is struck itself.</summary>
    public bool? Shots { get; init; }

    /// <summary>For a body, the box in which it closes the ground and sight, in metres, or null for the one around the body. It stands where the body does and turns with it.</summary>
    public Vector3? Size { get; init; }
}
