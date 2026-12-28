// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Orders;

/// <param name="Walk">The walk, or the default while the order waits for the body or they stand there.</param>
/// <param name="IsThere">Whether they have come to the place.</param>
internal readonly record struct GatherState(WeakId Walk, bool IsThere);
