// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Regions;

/// <summary>Something that is to be removed.</summary>
/// <param name="Who">What goes, with all that it carries.</param>
/// <param name="At">When, in seconds of world time.</param>
/// <param name="Reason">Why.</param>
public readonly record struct Departure(EntityId Who, double At, DepartureReason Reason);
