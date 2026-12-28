// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Regions;

/// <summary>Somebody whom <see cref="WorldRegions"/> follows is in another region now. It is told in <see cref="World.Events"/>, and not after a load, where
/// <see cref="WorldRegions.TryGetRegion"/> knows the region from the save.</summary>
/// <param name="Who">Who.</param>
/// <param name="From">The region they were in, or null for the first one.</param>
/// <param name="To">The region they are in.</param>
public readonly record struct RegionEntered(EntityId Who, string? From, string To);
