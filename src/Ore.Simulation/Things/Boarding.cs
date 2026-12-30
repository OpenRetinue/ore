// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;

namespace Ore.Simulation.Things;

/// <summary>Has a lever take the party of its user along on a platform.</summary>
/// <param name="Platform">The platform, a volume of a level with a <see cref="Mechanism"/>. Its shape is the space on the deck.</param>
/// <param name="In">The position of the platform in which they board. In any other the lever is used as if it had no platform.</param>
public sealed record Boarding(DefinitionReference<PlacedThing> Platform, string In)
{
    /// <summary>Where they stand on it, from the middle of the underside of its volume and before that is turned. Whoever gets none of these places, or all if there are none, stand
    /// around the middle.</summary>
    public IReadOnlyList<Vector3> GathersAt { get; init; } = [];
}
