// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using Ore.Content;
using Ore.Simulation.Attributes;
using Ore.Simulation.Rules;

namespace Ore.Simulation.Growth;

/// <summary>Attaches rules to its owner each time that they reach a higher level, such as <c>amounts:fill</c>. The engine restores nothing by
/// itself.</summary>
/// <param name="Attach">The rules.</param>
public sealed record OnLevel(IReadOnlyList<RuleParameters> Attach) : RuleParameters
{
    /// <summary>The attribute whose level counts, or null for any.</summary>
    public DefinitionReference<AttributeDefinition>? Of { get; init; }
}
