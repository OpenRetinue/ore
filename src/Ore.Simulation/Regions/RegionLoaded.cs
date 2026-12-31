// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Regions;

/// <summary>The ground of a region is there, as <see cref="WorldRegions.MarkLoaded"/> told. The world entity is told in the step after that, when what the levels place there may not be made
/// yet.</summary>
/// <param name="World">The world entity.</param>
/// <param name="Region">The region.</param>
public readonly record struct RegionLoaded(EntityId World, string Region);
