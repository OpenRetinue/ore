// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


namespace Ore.Simulation.Regions;

/// <summary>Why a region is or is not let go, for debugging.</summary>
/// <param name="IsLoaded">Whether its ground is there.</param>
/// <param name="IsWanted">Whether a source has it in reach to be loaded, and no region that is apart from it is there.</param>
/// <param name="IsKept">Whether a source has it in reach to be kept.</param>
/// <param name="BeyondSeconds">For how long it has been beyond the reach of every source, or null while it is kept or not loaded.</param>
/// <param name="AreSourcesKnown">Whether every source stands on a known region. While one does not, nothing is let go.</param>
/// <param name="WaitsFor">The region that has to go before this one can come, since the two are never there at once, or null. It stays while somebody stands in it, whom
/// <see cref="WorldRegions.FindSourcesKeeping"/> names, or while the host needs it, such as for a scene.</param>
public readonly record struct RegionStatus(bool IsLoaded, bool IsWanted, bool IsKept, double? BeyondSeconds, bool AreSourcesKnown, string? WaitsFor = null);
