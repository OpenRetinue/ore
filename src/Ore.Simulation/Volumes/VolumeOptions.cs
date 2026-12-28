// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Volumes;

/// <summary>How the volumes of a game work.</summary>
public sealed record VolumeOptions
{
    /// <summary>Whether a volume, which comes first, counts a body. It is asked in every step for each body whose place is in the shape,
    /// so whoever changes sides inside enters or leaves by itself. Of somebody who sleeps outside of a volume it is asked only when one of the two has changed. It may only read. It is not asked about somebody who hovers over a volume on the ground, who is never inside. Without it, a volume counts everybody who is not
    /// dead, and in a game with life nothing that has none.</summary>
    public Func<WorldView, EntityId, EntityId, bool>? Counts { get; init; }
}
