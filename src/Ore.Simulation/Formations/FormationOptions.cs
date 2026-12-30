// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Formations;

/// <summary>How formations work in a game.</summary>
public sealed record FormationOptions
{
    /// <summary>How much faster somebody walks who is that many metres behind, such as 1.3 to catch up. While
    /// the leader walks, that is how much farther it is to their place than the leader has to go, both along the ground. Without it everybody walks
    /// with the speed of their order.</summary>
    public Func<WorldView, EntityId, float, float>? SpeedFactor { get; init; }
}
