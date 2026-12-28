// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Definitions;
using Ore.Simulation.Rules;

namespace Ore.Simulation.Groups;

/// <summary>Makes its owner a member of the group with a name as soon as they are there. The first who comes makes the group. Content calls it <c>groups:belongs</c>.</summary>
/// <remarks>It ends when its owner leaves that group, such as for another one, so nobody is brought back against what was done with them.</remarks>
/// <param name="To">The name of the group in the world.</param>
/// <param name="What">The definition that the group is made from if it is not there.</param>
public sealed record BelongsTo(DefinitionId To, DefinitionReference<EntityDefinition> What) : RuleParameters;
