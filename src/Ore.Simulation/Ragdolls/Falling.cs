// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;
using Ore.Physics.Ragdolls;

namespace Ore.Simulation.Ragdolls;

/// <summary>A body falls as a ragdoll. The motion is that of the last save, from which a loaded world lets it fall on.</summary>
/// <param name="SettleTick">The tick at which it is held where it is, or stands up if it lives, if it has not come to rest before. <see cref="NotYet"/> while something moves somebody
/// living.</param>
[JsonConverter(typeof(FallingJsonConverter))]
internal readonly record struct Falling(long SettleTick)
{
    public const long NotYet = long.MaxValue;

    public RagdollMotion Motion { get; init; }
}
