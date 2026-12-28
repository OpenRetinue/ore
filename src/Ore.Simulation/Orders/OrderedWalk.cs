// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Orders;

/// <param name="Walk">The present walk, or the default while the order waits for the body.</param>
/// <param name="EndsNearby">Whether no way led to the goal, so that the walk is to within <see cref="MoveTo.NearEnough"/>.</param>
/// <param name="MostSpeed">How fast it goes at most to arrive in time since something else took the body, or 0 before that.</param>
internal readonly record struct OrderedWalk(WeakId Walk, bool EndsNearby = false, float MostSpeed = 0);
