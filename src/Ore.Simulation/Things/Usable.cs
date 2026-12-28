// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Simulation.Items;
using Ore.Simulation.Rules;

namespace Ore.Simulation.Things;

/// <summary>Lets somebody use its owner by hand, with the order <see cref="Use"/>. Content calls it <c>things:usable</c>.</summary>
/// <remarks>The owner is a body or a volume. A <see cref="Mechanism"/> that it has goes where the user wants it, and without one the use is
/// only told with <see cref="Used"/>, such as for a fountain.</remarks>
public sealed record Usable : RuleParameters
{
    /// <summary>How far somebody can stand from its edge, in metres and without the half width of their body.</summary>
    public float Reach { get; init; } = 1;

    /// <summary>Where somebody has to stand, from the middle of the thing on the ground and before it is turned. Without any they stand
    /// where they are in <see cref="Reach"/>.</summary>
    public IReadOnlyList<Vector3> Stands { get; init; } = [];

    /// <summary>Where the user and their party gather before it is used, from the middle of the thing on the ground and before it is turned, or none if they do not. It is used when nobody is
    /// on the way any more, and what it needs is asked then.</summary>
    public IReadOnlyList<Vector3> GathersAt { get; init; } = [];

    /// <summary>How long it takes to use it.</summary>
    public float Seconds { get; init; }

    /// <summary>What has to hold. The reason of the first that does not is told.</summary>
    public IReadOnlyList<UseNeed> Needs { get; init; } = [];

    /// <summary>The items that a use takes from the user or their group, such as an offering or a key that breaks.</summary>
    public IReadOnlyList<ItemCost> Takes { get; init; } = [];

    /// <summary>Whether it is locked at first. Whoever meets the needs and gives what it takes then unlocks it for good. Without either only
    /// <see cref="SetLock"/> does. One that does not start locked asks for both each time.</summary>
    public bool StartsLocked { get; init; }

    /// <summary>Whether the user stays at it after that, such as to choose from a chest. Their order goes on until another one, until they go
    /// down, or until they are out of reach. Its <see cref="Mechanism"/> then goes back to where it was at the beginning. Nobody else can use it
    /// meanwhile.</summary>
    public bool StaysWithUser { get; init; }

    /// <summary>How many seconds after a use somebody can use it again, or null for at once. It needs <see cref="ClockRules.AddClocks"/>.</summary>
    public float? Cooldown { get; init; }

    /// <summary>The platform on which it takes the party of its user along, or null for none. They board first, and it is used when nobody is on the way any more.</summary>
    public Boarding? Boards { get; init; }

    /// <summary>How often it can be used, or null for no limit.</summary>
    public int? Times { get; init; }
}
