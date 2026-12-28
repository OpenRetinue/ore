// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;

namespace Ore.Simulation.Things;

/// <summary>Lets what its owner holds fall to the ground when its <see cref="Mechanism"/> arrives at a position or when it dies, such as for a
/// chest. Content calls it <c>things:spills</c>.</summary>
/// <param name="In">The position, or null if it only spills when it dies, such as a barrel.</param>
public sealed record Spills(string? In = null) : RuleParameters;
