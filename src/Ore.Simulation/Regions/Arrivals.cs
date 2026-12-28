// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using Ore.Content;
using Ore.Simulation.Facts;
using Ore.Simulation.Setup;

namespace Ore.Simulation.Regions;

/// <summary>The arrivals of a game, from <see cref="RegionRules.AddArrivals"/>.</summary>
public sealed class Arrivals
{
    private readonly DefinitionCatalog<Arrival> _catalog;
    private readonly string _folder;

    internal Arrivals(DefinitionCatalog<Arrival> catalog, string folder, FactNames names) => (_catalog, _folder, Names) = (catalog, folder, names);

    internal FactNames Names { get; }

    /// <summary>The arrival with an id, or null if there is none.</summary>
    /// <exception cref="InvalidOperationException">The game is not built yet.</exception>
    public Arrival? Find(DefinitionId id) => _catalog.TryGet(id, out Arrival? arrival) ? arrival : null;

    /// <summary>The region that an arrival lies in.</summary>
    public string RegionOf(Arrival arrival)
    {
        ArgumentNullException.ThrowIfNull(arrival);
        return ContentGroups.Of(_catalog.PathOf(arrival.Id), _folder);
    }
}
