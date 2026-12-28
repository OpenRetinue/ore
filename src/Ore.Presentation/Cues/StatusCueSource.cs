// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Statuses;

namespace Ore.Presentation.Cues;

/// <summary>The statuses that somebody has and that are awake, and their kinds, as <c>status:venom</c> and <c>status:poison</c>.</summary>
public sealed class StatusCueSource : ICueSource
{
    internal const string Prefix = "status:";

    private readonly Dictionary<DefinitionId, string> _keys = [];
    private readonly List<PresentStatus> _found = [];

    /// <inheritdoc />
    public ChangeAspect? GetAspect(WorldView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        return view.ChangeAspects.Rules;
    }

    /// <inheritdoc />
    public void Collect(WorldView view, EntityId who, List<string> names)
    {
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(names);
        GameStatuses.Find(view, who, _found);
        foreach (PresentStatus status in _found)
        {
            if (!view.IsAwake(status.Use))
            {
                continue;
            }
            names.Add(KeyOf(status.Definition.Id));
            if (status.Definition.Kind != default && status.Definition.Kind != status.Definition.Id)
            {
                names.Add(KeyOf(status.Definition.Kind));
            }
        }
    }

    private string KeyOf(DefinitionId id)
    {
        if (!_keys.TryGetValue(id, out string? key))
        {
            _keys[id] = key = Prefix + id;
        }
        return key;
    }
}
