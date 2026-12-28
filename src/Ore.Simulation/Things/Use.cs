// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Things;

/// <summary>An order to go to a thing with the rule <see cref="Usable"/> and use it. Content calls it <c>things:use</c>.</summary>
/// <remarks>
/// It says what is wanted, such as open. If that comes true on the way, it ends as finished. <see cref="Usables.GetNextPosition"/> finds what a
/// click wants. If the thing goes elsewhere when they arrive, they wait until it is there. It ends as failed if no way leads there, or if the
/// thing can no longer be used. If it only refuses now, such as since it is locked, <see cref="UseRefused"/> is told too.
/// </remarks>
/// <param name="Thing">What to use.</param>
/// <param name="Position">Where its <see cref="Mechanism"/> is to go, or null if it has none.</param>
/// <param name="Speed">How fast to walk there, in metres per second.</param>
public sealed record Use(EntityId Thing, string? Position, float Speed) : RuleParameters;
