// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Definitions;

namespace Ore.Presentation.Cues;

/// <summary>Takes the marks of abilities and entities and the families of kinds of harm from the content of the game. An id that names several of them has
/// the marks of all.</summary>
public sealed class ContentCueKinds(EntityDefinitions? entities = null, Abilities? abilities = null, HarmKinds? harm = null) : ICueKinds
{
    // The content does not change during play, so the chain of an id is found once.
    private readonly Dictionary<DefinitionId, DefinitionId[]> _chains = [];

    /// <inheritdoc />
    public void AddChain(DefinitionId id, List<DefinitionId> chain)
    {
        ArgumentNullException.ThrowIfNull(chain);
        if (!_chains.TryGetValue(id, out DefinitionId[]? found))
        {
            IEnumerable<DefinitionId> all =
                [id, .. abilities?.Find(id)?.Marks ?? [], .. entities?.Find(id)?.Marks ?? [], .. harm?.GetFamilies(id) ?? []];
            _chains[id] = found = [.. all.Distinct()];
        }
        chain.AddRange(found);
    }
}
