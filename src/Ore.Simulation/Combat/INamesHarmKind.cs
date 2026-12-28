// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;

using Ore.Simulation.Actors;

namespace Ore.Simulation.Combat;

/// <summary>Content that names a kind of harm, which is looked up when it is loaded.</summary>
internal interface INamesHarmKind
{
    /// <summary>Each kind with the member that names it, such as <c>.kind</c>.</summary>
    IEnumerable<(string Member, DefinitionId Kind)> Named { get; }
}
