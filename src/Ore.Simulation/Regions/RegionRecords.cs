// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using Ore.Content;

namespace Ore.Simulation.Regions;

/// <summary>What a save keeps of the things of a world of regions, in the order of the lists that a world has of it. It shares with the world only what never changes, since another thread may write it.</summary>
/// <param name="Gone">The names of what is gone for good.</param>
/// <param name="Changed">What changed of the things that levels place.</param>
/// <param name="Left">What no level places.</param>
/// <param name="Freed">The names of those who belong to no level any more.</param>
/// <param name="Lost">Of those that are gone, the names of what could have come again and was not drawn.</param>
/// <param name="Asked">The regions for which the game was asked what it adds, in this order.</param>
internal sealed record RegionRecords(
    IEnumerable<DefinitionId> Gone, IEnumerable<SavedChange> Changed, IEnumerable<SavedLeft> Left, IEnumerable<DefinitionId> Freed,
    IEnumerable<DefinitionId>? Lost = null, IReadOnlyList<string>? Asked = null);
