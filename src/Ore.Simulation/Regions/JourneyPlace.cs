// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json.Serialization;
using Ore.Content;
using Ore.Simulation.State;

namespace Ore.Simulation.Regions;

/// <summary>Where a journey leads: to an <see cref="Regions.Arrival"/>, or to any place that was chosen in play, such as where somebody opened a way home. A rule can keep it among
/// its parameters.</summary>
/// <param name="At">Where the first traveller stands. The others stand around. If nobody can stand there any more, such as on a lift that has moved on, they come to the nearest ground
/// of the region.</param>
/// <param name="Region">The name of the region that it lies in.</param>
/// <param name="Facing">How they face there, as in <see cref="Movement.Turning"/>.</param>
public sealed record JourneyPlace([property: JsonConverter(typeof(Vector3JsonConverter))] Vector3 At, string Region, float Facing = 0)
{
    /// <summary>The id of the arrival, or null for a place that was chosen in play.</summary>
    public DefinitionId? Arrival { get; init; }
}
