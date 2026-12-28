// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Collections.Immutable;
using Ore.Content;

namespace Ore.Simulation.Statuses;

/// <summary>What the values of a status were worked out as.</summary>
internal sealed record StatusNumbers(StatusDefinition Status, ImmutableArray<double> Values)
{
    public float Read(DefinitionId name) => Find(Status, Values, name);

    /// <summary>A value that the content added after the status was given counts as 0.</summary>
    public static float Find(StatusDefinition status, ImmutableArray<double> values, DefinitionId name) =>
        status.Values.IndexOf(name.Value) is >= 0 and int index && index < values.Length ? (float)values[index] : 0;
}
