// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;

namespace Ore.Simulation.Definitions;

/// <summary>Reads the keys of a table in content that formulas or other content name as ids.</summary>
internal static class IdKeys
{
    /// <summary>Gives those that can be ids. <see cref="FindFaults"/> tells of the others.</summary>
    public static IEnumerable<DefinitionId> Read(IEnumerable<string> keys)
    {
        foreach (string key in keys)
        {
            if (DefinitionId.TryCreate(key, out DefinitionId id))
            {
                yield return id;
            }
        }
    }

    /// <summary>Tells of those that cannot be ids.</summary>
    /// <param name="keys">The keys.</param>
    /// <param name="path">The table, such as <c>$.rolls</c>.</param>
    public static IEnumerable<DefinitionFault> FindFaults(IEnumerable<string> keys, string path) =>
        keys.Where(static key => !DefinitionId.TryCreate(key, out _)).Select(key => new DefinitionFault($"{path}.{key}", $"'{key}' cannot be an id."));
}
